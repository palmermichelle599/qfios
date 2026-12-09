using System;
using System.Collections.Generic;
using System.Text;

namespace QFApp.Services;

/// <summary>
/// 窗口2 公式验证 —— 输出格式与统计口径照抄源码
/// GetXyGongshiYangzhengData（BaseData.cpp:26008）与 HeduiResult（34983）。
///
/// 输出样例（原版实测，2026 马年）：
///   [L肖位类]平五波+平三波+平五肖+00
///   总期:10 命中:3 命中率:30% 最久连中:3 最久连不中:7 当前:连中3
///   2026年第323期:33-08-02-09-15-41-T47 兔,   [01+00+03 +0]
///   2026年第330期:25-35-20-08-30-22-T26 马, √ [00+01+06 +0]
/// </summary>
public static class XyVerify
{
	/// <summary>一期开奖。</summary>
	public sealed class Row
	{
		public int Year;
		/// <summary>开奖月（1..12）。原来只有年，导致「开奖月/开奖日」类属性一律按 1/1 算。</summary>
		public int Month = 1;
		/// <summary>开奖日（1..31）。</summary>
		public int Day = 1;
		public int Period;
		/// <summary>开奖日期原文（2026-12-08），只用于错误提示/诊断，不参与计算。</summary>
		public string Date = "";
		public int[] Balls = new int[7];   // 落球序 6 平码 + 特码
	}

	public sealed class Result
	{
		public string Text = "";
		public int Total;
		public int Hits;
		public int MaxRun;       // 最久连中
		public int MaxMiss;      // 最久连不中
		public int CurRun;       // 当前连续长度
		public bool CurIsHit;    // 当前是连中还是连不中
	}

	/// <summary>计算方式（对应原版三种验证函数）。</summary>
	public enum Mode
	{
		/// <summary>逍遥方式：Σ % 模数（0 补模数）</summary>
		Xiaoyao,
		/// <summary>球模方式：先 Σ % 49 得号码，再取该号码在本类下的属性值</summary>
		Qiumo,
		/// <summary>定位（区域）方式：结果向左右扩展 左界+右界 个取值</summary>
		Dingwei,
	}

	/// <summary>
	/// 验证一条公式。
	/// </summary>
	/// <param name="formula">公式（含 Terms/Const/Mod/SizeOrder/Tag）</param>
	/// <param name="rows">按期次升序的开奖列表</param>
	/// <param name="endIndex">验证到第几期（含）；统计只算 endIndex 之前的那些行</param>
	/// <param name="totalTerms">验证期数 N</param>
	/// <param name="dirs">参与比对的方向：0..5 = 平码一~六，6 = 特码</param>
	/// <param name="mode">计算方式</param>
	/// <param name="left">区域左界（仅 Dingwei）</param>
	/// <param name="right">区域右界（仅 Dingwei）</param>
	public static Result Run(FormulaParser.Formula formula, List<Row> rows, int endIndex,
		int totalTerms, HashSet<int> dirs, Mode mode = Mode.Xiaoyao, int left = 0, int right = 0)
	{
		Result res = new Result();
		if (rows == null || formula == null || formula.Terms == null) return res;

		int mod = formula.Mod > 0 ? formula.Mod : 49;
		int cls = XyClassValue.IndexOf(formula.Tag);
		int start = Math.Max(0, endIndex - totalTerms);
		StringBuilder sb = new StringBuilder();

		// 公式头：[L肖位类]平五波+平三波+平五肖+00
		sb.Append('[').Append(formula.SizeOrder ? "D" : "L")
		  .Append(string.IsNullOrEmpty(formula.Tag) ? "单特类" : formula.Tag).Append(']');
		for (int i = 0; i < formula.Terms.Length; i++)
		{
			if (i > 0) sb.Append('+');
			sb.Append(MxyEngine.Names[formula.Terms[i]]);
		}
		sb.Append(string.Format("{0:+00;-00;+00}", formula.Const));
		sb.Append('\n');

		List<bool> hits = new List<bool>();
		StringBuilder body = new StringBuilder();

		for (int i = start; i <= endIndex && i < rows.Count; i++)
		{
			Row r = rows[i];
			// 当期各参数值（落球序 / 大小序）
			int[] attrs = MxyEngine.Attributes(r.Balls, formula.SizeOrder, r.Period, 0, r.Year, 1, 1);

			int sum = formula.Const;
			StringBuilder col = new StringBuilder("[");
			for (int t = 0; t < formula.Terms.Length; t++)
			{
				int v = attrs[formula.Terms[t]];
				bool minus = formula.Signs != null && t < formula.Signs.Length && formula.Signs[t] < 0;
				sum += minus ? -v : v;
				if (t > 0) col.Append(minus ? '-' : '+');
				else if (minus) col.Append('-');
				col.Append(v.ToString(v >= 100 ? "000" : "00"));
			}
			col.Append(string.Format(" {0:+0;-0;+0}]", formula.Const));

			// 三种收尾（原版 GetXy1GongshiNTerm / M49 / HeduiResultQy）
			int val;
			if (mode == Mode.Qiumo)
			{
				// 先对 49 取余得号码，再查该号码在本类下的属性值
				int no = sum % 49;
				if (no <= 0) no += 49;
				val = XyClassValue.Of(cls, no, r.Year);
				if (val <= 0) val = no;
			}
			else
			{
				val = sum % mod;
				while (val <= 0) val += mod;
			}

			// 该期开奖文本：2026年第323期:33-08-02-09-15-41-T47
			body.Append(string.Format("{0}年第{1}期:", r.Year, r.Period));
			for (int b = 0; b < 6; b++)
			{
				body.Append(r.Balls[b].ToString("00")).Append('-');
			}
			body.Append('T').Append(r.Balls[6].ToString("00")).Append(' ');

			// 结果名
			body.Append(ValueText(cls, val, r.Year)).Append(", ");

			// 命中判定：下期该方向号码在公式类下的属性值是否等于结果
			int state = -1;
			if (i + 1 < rows.Count && i < endIndex)
			{
				Row nxt = rows[i + 1];
				state = 0;
				foreach (int d in dirs)
				{
					int ball = nxt.Balls[d];
					int actual = XyClassValue.Of(cls, ball, nxt.Year);
					if (mode == Mode.Dingwei)
					{
						// 区域：结果 ± 左右界 覆盖实际值（按模数环绕）
						for (int k = -left; k <= right; k++)
						{
							int t = ((val - 1 + k) % mod + mod) % mod + 1;
							if (t == actual) { state = 1; break; }
						}
					}
					else if (actual == val) { state = 1; break; }
					if (state == 1) break;
				}
			}
			else if (i + 1 >= rows.Count)
			{
				state = -1;   // 没有下期，只显示不统计
			}

			body.Append(state == 1 ? "√ " : "   ");
			body.Append(col).Append('\n');

			if (state >= 0 && i < endIndex)
			{
				hits.Add(state == 1);
			}
		}

		// 统计
		res.Total = hits.Count;
		foreach (bool h in hits) if (h) res.Hits++;
		int run = 0;
		bool curHit = false;
		int maxRun = 0, maxMiss = 0;
		for (int i = 0; i < hits.Count; i++)
		{
			if (i == 0 || hits[i] != hits[i - 1]) run = 0;
			run++;
			if (hits[i]) maxRun = Math.Max(maxRun, run);
			else maxMiss = Math.Max(maxMiss, run);
			curHit = hits[i];
		}
		res.MaxRun = maxRun;
		res.MaxMiss = maxMiss;
		res.CurRun = run;
		res.CurIsHit = curHit;

		int rate = res.Total > 0 ? (int)Math.Round(res.Hits * 100.0 / res.Total) : 0;
		string cur = res.Total == 0 ? "—" : (curHit ? "连中" : "连不中") + res.CurRun;
		sb.Append(string.Format("总期:{0} 命中:{1} 命中率:{2}% 最久连中:{3} 最久连不中:{4} 当前:{5}\n",
			res.Total, res.Hits, rate, res.MaxRun, res.MaxMiss, cur));
		sb.Append(body);
		res.Text = sb.ToString();
		return res;
	}

	/// <summary>把结果值变成显示文本：肖位类显示动物名，其余按取值。</summary>
	private static string ValueText(int cls, int val, int year)
	{
		if (cls == 3 || cls == 22) return XyClassValue.AnimalName(val);
		if (cls == 9) return MxyEngine.WuXingNames[(val - 1) % 5];
		if (cls == 10) return new[] { "蓝波", "绿波", "红波" }[Math.Min(val - 1, 2)];
		return val.ToString("00");
	}
}
