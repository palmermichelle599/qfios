using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace QFApp.Services;

/// <summary>
/// 三肖/四肖/五肖统计结果的存档：每期一份文本，放在 XY\三肖统计\。
/// 开完奖后可以拿开奖特肖去对照，命中的肖加 ★（历史页负责渲染）。
/// </summary>
public static class Zodiac345Store
{
	/// <summary>三肖/四肖/五肖存档目录（保持原路径：XY\三肖统计\）。</summary>
	public static string Dir
	{
		get
		{
			return DirOf("");
		}
	}

	/// <summary>
	/// 按类型分目录：3-5肖 → XY\三肖统计\，一肖 → XY\一肖统计\，七尾 → XY\尾数统计\；
	/// 其它自定义类型（抓取源里填的任意 Kind）→ XY\自定义统计\{类型}\。
	/// kind 支持「三四五」「3-5」「一肖」「七尾」「尾数」。
	/// </summary>
	public static string DirOf(string kind)
	{
		XyDirs.Ensure();
		string sub = "三肖统计";
		if (kind == "一肖") sub = "一肖统计";
		else if (kind == "七尾" || kind == "尾数") sub = "尾数统计";
		else if (!string.IsNullOrEmpty(kind)
			&& kind != "三肖" && kind != "四肖" && kind != "五肖"
			&& kind != "三四五" && kind != "3-5" && kind != "3-5肖")
		{
			string custom = Path.Combine(XyDirs.Root, "自定义统计", SafeDirName(kind));
			try { Directory.CreateDirectory(custom); } catch { }
			return custom;
		}
		string d = Path.Combine(XyDirs.Root, sub);
		try { Directory.CreateDirectory(d); } catch { }
		return d;
	}

	/// <summary>自定义类型做目录名：去掉路径非法字符，空串兜底成「自定义」。</summary>
	private static string SafeDirName(string kind)
	{
		string s = (kind ?? "").Trim();
		try
		{
			foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
		}
		catch
		{
		}
		s = s.Replace('/', '_').Replace('\\', '_').Trim();
		if (s.Length == 0) s = "自定义";
		if (s.Length > 40) s = s.Substring(0, 40);
		return s;
	}

	/// <summary>存一份统计结果。文件名用「日期_期号」，同一期重复保存会覆盖。</summary>
	public static string Save(string qiText, string text)
	{
		return Save(qiText, text, "");
	}

	/// <summary>
	/// 同上，带类型前缀（例如一肖存成「20261209_一肖_343期.txt」），
	/// 和三肖/四肖/五肖的存档分开，不混在一起。
	/// </summary>
	public static string Save(string qiText, string text, string prefix)
	{
		try
		{
			string safe = (qiText ?? "").Replace("/", "-").Replace("\\", "-").Replace(":", "").Trim();
			if (safe.Length == 0) safe = DateTime.Now.ToString("yyyyMMdd-HHmm");
			string head = string.IsNullOrEmpty(prefix) ? "" : prefix.Trim() + "_";
			string name = DateTime.Now.ToString("yyyyMMdd") + "_" + head + safe + ".txt";
			string path = Path.Combine(DirOf(prefix), name);
			StringBuilder sb = new StringBuilder();
			sb.Append("期号=").Append(qiText ?? "").Append("\r\n");
			if (!string.IsNullOrEmpty(prefix)) sb.Append("类型=").Append(prefix.Trim()).Append("\r\n");
			sb.Append("保存时间=").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("\r\n");
			sb.Append("----\r\n");
			sb.Append(text ?? "");
			File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
			return path;
		}
		catch
		{
			return "";
		}
	}

	public sealed class Entry
	{
		public string Path = "";
		public string Qi = "";
		/// <summary>存档类型（「一肖」这类带前缀的存档；普通三/四/五肖为空）。</summary>
		public string Type = "";
		public string SavedAt = "";
		public string Text = "";
	}

	public static List<Entry> List()
	{
		return List("");
	}

	/// <summary>按类型列存档：kind = 「一肖」/「七尾」/ 其它（3-5肖）。</summary>
	public static List<Entry> List(string kind)
	{
		return ListIn(DirOf(kind));
	}

	private static List<Entry> ListIn(string dir)
	{
		List<Entry> list = new List<Entry>();
		try
		{
			if (!Directory.Exists(dir)) return list;
			string[] files = Directory.GetFiles(dir, "*.txt");
			Array.Sort(files, StringComparer.OrdinalIgnoreCase);
			foreach (string f in files)
			{
				Entry e = new Entry { Path = f };
				string[] lines = File.ReadAllLines(f, Encoding.UTF8);
				foreach (string line in lines)
				{
					if (line.StartsWith("期号=", StringComparison.Ordinal)) e.Qi = line.Substring(3).Trim();
					else if (line.StartsWith("类型=", StringComparison.Ordinal)) e.Type = line.Substring(3).Trim();
					else if (line.StartsWith("保存时间=", StringComparison.Ordinal)) e.SavedAt = line.Substring(5).Trim();
					else if (line == "----") continue;
					else e.Text += line + "\n";
				}
				list.Add(e);
			}
		}
		catch
		{
		}
		return list;
	}

	/// <summary>开奖记录所属的年份（日期前 4 位；取不到就按今年，绝不写死）。</summary>
	public static int DrawYear(Draw d)
	{
		int y = 0;
		try
		{
			if (d != null && !string.IsNullOrEmpty(d.Date) && d.Date.Length >= 4)
				int.TryParse(d.Date.Substring(0, 4), out y);
		}
		catch
		{
		}
		if (y < 1900 || y > 3000) y = DateTime.Now.Year;
		return y;
	}

	/// <summary>
	/// 按（期号, 年份）在开奖库里找那一期。期号每年都从 001 重新数，
	/// 所以 preferYear &gt; 0 时只认同一年的记录——找不到就返回 null，
	/// 绝不能拿去年同号的那一期来冒充（否则会标错 ★）。
	/// preferYear &lt;= 0 时退回「最近的一条同号记录」（兼容旧调用）。
	/// </summary>
	public static Draw FindDraw(int period, int preferYear)
	{
		try
		{
			if (period <= 0) return null;
			List<Draw> rows = DrawStore.Rows;
			if (rows == null || rows.Count == 0) return null;
			for (int i = rows.Count - 1; i >= 0; i--)
			{
				Draw d = rows[i];
				if (d == null || d.Period != period) continue;
				if (preferYear <= 0) return d;
				if (DrawYear(d) == preferYear) return d;
			}
		}
		catch
		{
		}
		return null;
	}

	/// <summary>
	/// 该期「开出的生肖」集合：7 个球（6 个平码 + 特码）各自的生肖，开出几个算几个。
	/// 和 SpecialZodiac 用同一套换算：MxyEngine.ShengXiaoOf + ShengXiaoNames(开奖日期那年)。
	/// 开奖库里没有这一年这一期就返回空集合（只排版、不标 ★）。
	/// </summary>
	public static HashSet<string> DrawnZodiacs(int period, int preferYear)
	{
		HashSet<string> set = new HashSet<string>();
		try
		{
			Draw d = FindDraw(period, preferYear);
			if (d == null || d.Balls == null) return set;
			string[] sxs = MxyEngine.ShengXiaoNames(DrawYear(d));
			if (sxs == null || sxs.Length < 12) return set;
			int count = d.BallCount > 0 ? d.BallCount : 7;
			if (count > d.Balls.Length) count = d.Balls.Length;
			for (int k = 0; k < count; k++)
			{
				int idx = MxyEngine.ShengXiaoOf(d.Balls[k]);
				if (idx < 1 || idx > 12) continue;
				string z = sxs[idx - 1];
				if (!string.IsNullOrEmpty(z) && z.Length == 1) set.Add(z);
			}
		}
		catch
		{
		}
		return set;
	}

	/// <summary>按开奖库找出某一期的特肖（特别号的生肖），找不到返回空。</summary>
	public static string SpecialZodiac(int period)
	{
		return SpecialZodiac(period, 0);
	}

	/// <summary>同上；preferYear &gt; 0 时只认这一年这一期（见 FindDraw）。</summary>
	public static string SpecialZodiac(int period, int preferYear)
	{
		try
		{
			Draw d = FindDraw(period, preferYear);
			if (d == null || d.Balls == null) return "";
			int ball = d.Balls.Length > 6 ? d.Balls[6] : 0;
			if (ball <= 0) return "";
			string[] sxs = MxyEngine.ShengXiaoNames(DrawYear(d));
			int idx = MxyEngine.ShengXiaoOf(ball);
			if (sxs.Length >= 12 && idx >= 1 && idx <= 12) return sxs[idx - 1];
		}
		catch
		{
		}
		return "";
	}

	/// <summary>该期特码（特别号那个球；开奖库没有这一期返回 0）。和 SpecialZodiac 同一口径。</summary>
	public static int SpecialBall(int period, int preferYear)
	{
		try
		{
			Draw d = FindDraw(period, preferYear);
			if (d == null || d.Balls == null) return 0;
			int ball = d.Balls.Length > 6 ? d.Balls[6] : 0;
			return ball > 0 ? ball : 0;
		}
		catch
		{
			return 0;
		}
	}

	/// <summary>该期特码尾数（0-9）；拿不到该期开奖返回 -1（历史页据此不标星）。</summary>
	public static int SpecialTail(int period, int preferYear)
	{
		int ball = SpecialBall(period, preferYear);
		return ball > 0 ? ball % 10 : -1;
	}

	/// <summary>料记录：存到 XY\三肖统计\料记录\NNN期.txt（与三肖统计分开）。</summary>
	public static string SaveMaterial(int period, string text)
	{
		try
		{
			string dir = System.IO.Path.Combine(XyDirs.Root, "三肖统计", "料记录");
			System.IO.Directory.CreateDirectory(dir);
			string path = System.IO.Path.Combine(dir, period + "期.txt");
			System.IO.File.WriteAllText(path, text ?? "", System.Text.Encoding.UTF8);
			return path;
		}
		catch
		{
			return "";
		}
	}
}
