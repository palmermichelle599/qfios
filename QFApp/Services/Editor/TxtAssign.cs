using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace FanEditor
{
	internal sealed class AssignOptions
	{
		public string PlanDir = "";
		public string TxtDir = "";
		public string OutDir = "";
		public int Mode;              // 0 = 每个方案一个 txt；1 = 每个文本步一个 txt
		public bool Overwrite;
		public readonly List<string> Plans = new List<string>();
	}

	internal sealed class AssignRow
	{
		public string Plan = "";
		public int Step;
		public int Slot;
		public string Old = "";
		public string Txt = "";
	}

	internal sealed class AssignResult
	{
		public int Plans;
		public int Steps;
		public int Made;
		public int Failed;
		public readonly List<string> Errors = new List<string>();
	}

	/// <summary>
	/// 批量给多个方案分配不同 txt（不重复）：把「读文本文件」的步骤改成各自的 txt。
	/// 方式 A：第 i 个方案 → 第 i 个 txt（该方案所有文本步都用它）；
	/// 方式 B：按方案顺序展开所有文本步，全局依次分配。
	/// </summary>
	internal static class TxtAssign
	{
		private static readonly Regex PathNum = new Regex(@"(\d{3,5})(?=\.\w+$)", RegexOptions.Compiled);

		public static List<string> Scan(string dir, string pattern)
		{
			List<string> list = new List<string>();
			if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return list;
			try
			{
				foreach (string f in Directory.EnumerateFiles(dir, pattern, SearchOption.TopDirectoryOnly))
				{
					if (f.IndexOf(".bak-", StringComparison.OrdinalIgnoreCase) >= 0) continue;
					list.Add(f);
				}
			}
			catch { }
			list.Sort(NaturalCompare);
			return list;
		}

		private static int NaturalCompare(string a, string b)
		{
			int i = 0, j = 0;
			while (i < a.Length && j < b.Length)
			{
				if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
				{
					int si = i, sj = j;
					while (i < a.Length && char.IsDigit(a[i])) i++;
					while (j < b.Length && char.IsDigit(b[j])) j++;
					string na = a.Substring(si, i - si).TrimStart('0');
					string nb = b.Substring(sj, j - sj).TrimStart('0');
					if (na.Length != nb.Length) return na.Length - nb.Length;
					int c = string.CompareOrdinal(na, nb);
					if (c != 0) return c;
					continue;
				}
				int cc = char.ToLowerInvariant(a[i]).CompareTo(char.ToLowerInvariant(b[j]));
				if (cc != 0) return cc;
				i++; j++;
			}
			return (a.Length - i) - (b.Length - j);
		}

		/// <summary>方案里「读文本文件」的步骤（文本形如 ...\00001.txt）。</summary>
		public static List<int> TextSteps(FanDoc d)
		{
			List<int> list = new List<int>();
			for (int i = 0; i < d.StepCount; i++)
			{
				TextSlotInfo t = d.TextOf(i);
				if (t == null || t.IsEmpty || string.IsNullOrEmpty(t.Text)) continue;
				string name = "";
				try { name = Path.GetFileName(t.Text); } catch { continue; }
				if (!PathNum.IsMatch(name)) continue;
				list.Add(i);
			}
			return list;
		}

		/// <summary>列出分配计划（不写盘）。needTxt = 需要多少个 txt。</summary>
		public static List<AssignRow> Plan(AssignOptions o, List<string> txts, out int needTxt, out int unassigned)
		{
			needTxt = 0;
			unassigned = 0;
			List<AssignRow> rows = new List<AssignRow>();
			int k = 0;         // 方式 B 用的全局文本下标
			int planIndex = 0; // 方式 A：按方案序号取 txts[planIndex]
			foreach (string plan in o.Plans)
			{
				FanDoc d = FanDoc.Open(plan, out string err);
				if (d == null) { continue; }
				List<int> steps = TextSteps(d);
				if (steps.Count == 0) continue;
				if (o.Mode == 0)
				{
					needTxt++;
					bool have = planIndex < txts.Count;
					string want = have ? txts[planIndex] : null;
					planIndex++;
					Console.WriteLine("[TxtAssign] plan#" + (planIndex - 1) + " → " + (want == null ? "(无)" : System.IO.Path.GetFileName(want)) + "（txts=" + txts.Count + "）");
					for (int i = 0; i < steps.Count; i++)
					{
						TextSlotInfo t = d.TextOf(steps[i]);
						rows.Add(new AssignRow
						{
							Plan = plan,
							Step = steps[i],
							Slot = t.Index,
							Old = t.Text,
							Txt = want ?? "",
						});
					}
					if (!have) unassigned++;
				}
				else
				{
					foreach (int si in steps)
					{
						needTxt++;
						TextSlotInfo t = d.TextOf(si);
						bool have = k < txts.Count;
						rows.Add(new AssignRow
						{
							Plan = plan,
							Step = si,
							Slot = t.Index,
							Old = t.Text,
							Txt = have ? txts[k] : "",
						});
						if (have) k++; else unassigned++;
					}
				}
			}
			return rows;
		}

		/// <summary>执行：改内存 → 另存到输出目录（或覆盖原文件）。</summary>
		public static AssignResult Run(AssignOptions o, List<string> txts, Action<int, int, string> progress)
		{
			AssignResult res = new AssignResult();
			int need, unassigned;
			List<AssignRow> rows = Plan(o, txts, out need, out unassigned);
			try { Directory.CreateDirectory(o.OutDir); }
			catch (Exception ex) { res.Errors.Add("建输出目录失败：" + ex.Message); return res; }
			List<string> plans = new List<string>();
			foreach (AssignRow r in rows) if (!plans.Contains(r.Plan)) plans.Add(r.Plan);
			res.Plans = plans.Count;
			for (int i = 0; i < plans.Count; i++)
			{
				string plan = plans[i];
				if (progress != null) progress(i + 1, plans.Count, Path.GetFileName(plan));
				FanDoc d = FanDoc.Open(plan, out string err);
				if (d == null) { res.Failed++; res.Errors.Add(Path.GetFileName(plan) + "：" + err); continue; }
				Dictionary<int, string> map = new Dictionary<int, string>();
				foreach (AssignRow r in rows)
				{
					if (r.Plan != plan || string.IsNullOrEmpty(r.Txt)) continue;
					map[r.Slot] = r.Txt;    // 同槽最后一个生效
				}
				string mapText = "";
				foreach (KeyValuePair<int, string> kv in map) mapText += " 槽" + kv.Key + "→" + Path.GetFileName(kv.Value);
				Console.WriteLine("[TxtAssign] plan#" + i + " 槽映射 =" + mapText);
				if (map.Count == 0) continue;
				byte[] pre = (byte[])d.Bytes.Clone();
				int n = d.ApplyTexts(map, out err);
				res.Steps += n;
				string target = o.Overwrite ? plan : Path.Combine(o.OutDir, Path.GetFileName(plan));
				string bak;
				if (!d.SaveTo(target, false, out bak, out err)) { res.Failed++; res.Errors.Add(Path.GetFileName(target) + "：" + err); continue; }
				// 回读校验：重新打开 target，逐槽比对
				string e3;
				FanDoc chk = FanDoc.Open(target, out e3);
				string got = "", want = "";
				bool same = true;
				if (chk != null)
				{
					foreach (KeyValuePair<int, string> kv in map)
					{
						string vt = chk.Texts[kv.Key].Text ?? "";
						string wt = kv.Value ?? "";
						got += Path.GetFileName(vt) + " ";
						want += Path.GetFileName(wt) + " ";
						if (!string.Equals(vt, wt, StringComparison.Ordinal)) same = false;
					}
				}
				Console.WriteLine("[TxtAssign] 回读 " + Path.GetFileName(target) + "：" + (same ? "一致" : "不一致")
					+ "｜读到 " + got + "｜期望 " + want);
				if (!same)
				{
					// 打印写盘字节 vs 原字节 diff（只统计偏移与数量）
					byte[] post = File.Exists(target) ? File.ReadAllBytes(target) : new byte[0];
					int diff = 0; List<int> offs = new List<int>();
					for (int k = 0; k < Math.Min(pre.Length, post.Length); k++) if (pre[k] != post[k]) { diff++; if (offs.Count < 12) offs.Add(k); }
					Console.WriteLine("[TxtAssign] 写盘 diff：改动 " + diff + " 字节，偏移前几个=" + string.Join(",", offs.ConvertAll(x => x.ToString()).ToArray()));
				}
				res.Made++;
			}
			return res;
		}
	}
}
