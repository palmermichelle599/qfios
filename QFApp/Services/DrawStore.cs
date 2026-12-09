using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace QFApp.Services;

public class Draw
{
	public string Date;
	public int Period;
	public int[] Balls = new int[20];      // 最多 20 个（快乐8）
	public int BallCount = 7;              // 实际个数：六合彩 7，快乐8 20
	public int Total;

	public string Label
	{
		get { return Date + "  " + Period.ToString("000") + "期"; }
	}
}

/// <summary>
/// 期号的「显示写法」：5 分钟一期的彩种（CC澳5）照网站写全 = 年(4) + 月日(4) + 场次(4)，
/// 例如 2026-12-07 第 148 场 → 202612070148。库里仍存 1207148（int），只在显示时拼年份。
/// </summary>
public static class DrawText
{
	public static string Period(Draw d)
	{
		if (d == null) return "";
		try
		{
			if (DrawRepo.Cur != null && DrawRepo.Cur.IsCcPw)
			{
				string date = d.Date ?? "";
				if (date.Length >= 10)
				{
					int sub = d.Period % 1000;
					return date.Substring(0, 4) + date.Substring(5, 2) + date.Substring(8, 2) + sub.ToString("0000");
				}
			}
		}
		catch
		{
		}
		return d.Period.ToString("000");
	}

	/// <summary>下一期（同上口径；跨天则进位到次日第 1 场）。</summary>
	public static string NextPeriod(Draw d)
	{
		if (d == null) return "";
		try
		{
			if (DrawRepo.Cur != null && DrawRepo.Cur.IsCcPw)
			{
				string date = d.Date ?? "";
				if (date.Length >= 10)
				{
					int sub = d.Period % 1000 + 1;
					string ymd = date.Substring(0, 4) + date.Substring(5, 2) + date.Substring(8, 2);
					if (sub > 999)
					{
						DateTime dt;
						if (DateTime.TryParse(date, out dt))
						{
							dt = dt.AddDays(1);
							ymd = dt.ToString("yyyyMMdd");
						}
						sub = 1;
					}
					return ymd + sub.ToString("0000");
				}
			}
		}
		catch
		{
		}
		return (d.Period + 1).ToString("000");
	}
}

/// <summary>开奖记录仓库：全 App 共用一份。</summary>
public static class DrawStore
{
	public static readonly List<Draw> Rows = new List<Draw>();
	/// <summary>当前 Rows 属于哪个彩种（下标）。换了彩种就要重载。</summary>
	public static int LoadedType = -1;

	/// <summary>装载开奖记录：本地缓存（XY\开奖数据\xxx记录.txt）优先，其次包内数据。绝不用没抓到的期次凑数。</summary>
	public static async Task<List<Draw>> LoadAsync(bool force)
	{
		if (Rows.Count > 0 && !force)
		{
			return Rows;
		}
		string text = await DrawRepo.LoadAsync();
		// 换彩种后如果拿不到数据，list 为空 → Rows 必须清空，否则会显示上一个彩种的旧记录
		List<Draw> list = string.IsNullOrWhiteSpace(text) ? new List<Draw>() : Parse(text);
		ApplyOffset(list);
		Rows.Clear();
		Rows.AddRange(list);
		LoadedType = DrawRepo.Current;
		return Rows;
	}

	/// <summary>显示期号对齐网站：源期号 + 该彩种的偏移（写入本地文件的一律是源期号，不带偏移）。</summary>
	private static void ApplyOffset(List<Draw> list)
	{
		try
		{
			int off = DrawRepo.Cur != null ? DrawRepo.Cur.PeriodOffset : 0;
			if (off == 0 || list == null) return;
			foreach (Draw d in list) d.Period += off;
		}
		catch
		{
		}
	}

	/// <summary>重新读本地开奖记录文件 + 重新解析 + 重新装进内存（历史页 ⟳ 用，绝不联网造数据）。</summary>
	public static async Task ReloadLocalAsync()
	{
		await LoadAsync(true);
	}

	/// <summary>
	/// 把「抓到的单期」并进本地开奖库并落盘（XY\开奖数据\xxx记录.txt），然后重新装进内存。
	/// 只写真实抓到的记录：同（日期, 期号）已有记录会被这条覆盖，其它期次一字不动。
	/// </summary>
	public static async Task<bool> SaveDrawAsync(Draw one)
	{
		if (one == null || string.IsNullOrEmpty(one.Date)) return false;
		try
		{
			DrawType t = DrawRepo.Cur;
			if (t == null || t.IsCustom) return false;
			string text = await DrawRepo.LoadAsync();
			List<Draw> list = string.IsNullOrWhiteSpace(text) ? new List<Draw>() : Parse(text);
			List<Draw> merged = Merge(list, new List<Draw> { one });
			WriteCache(merged);
			await LoadAsync(true);
			return true;
		}
		catch
		{
			return false;
		}
	}

	/// <summary>把合并后的记录写回本地缓存（源格式，不含期号偏移）。</summary>
	private static void WriteCache(List<Draw> rows)
	{
		try
		{
			DrawType t = DrawRepo.Cur;
			if (t == null || t.IsCustom) return;
			string path = DrawRepo.LocalPath(t);
			string dir = Path.GetDirectoryName(path);
			if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
			File.WriteAllText(path, ToText(rows));
		}
		catch
		{
		}
	}

	/// <summary>记录格式化成「YYYY-MM-DD 期号 7 个号码」（和包内 qf/q00011.txt、桌面版记录文件一致）。</summary>
	public static string ToText(List<Draw> rows)
	{
		StringBuilder sb = new StringBuilder();
		if (rows == null) return "";
		foreach (Draw d in rows)
		{
			if (d == null || string.IsNullOrEmpty(d.Date)) continue;
			sb.Append(d.Date).Append(' ').Append(d.Period.ToString("000"));
			int n = d.BallCount > 0 && d.BallCount <= d.Balls.Length ? d.BallCount : 7;
			for (int i = 0; i < n; i++) sb.Append(' ').Append(d.Balls[i].ToString("00"));
			sb.Append('\n');
		}
		return sb.ToString();
	}

	/// <summary>最近一期（按开奖日期，其次期号）。</summary>
	public static Draw Latest(List<Draw> list)
	{
		Draw best = null;
		try
		{
			if (list == null) return null;
			foreach (Draw d in list)
			{
				if (d == null || string.IsNullOrEmpty(d.Date)) continue;
				if (best == null || CompareDraw(d, best) > 0) best = d;
			}
		}
		catch
		{
		}
		return best;
	}

	/// <summary>比较两期的先后：先比开奖日期，再比期号（期号每年从 001 重来，单比期号会乱）。</summary>
	private static int CompareDraw(Draw a, Draw b)
	{
		int c = string.CompareOrdinal(a.Date ?? "", b.Date ?? "");
		if (c != 0) return c;
		return a.Period.CompareTo(b.Period);
	}

	/// <summary>按（日期, 期号）合并两份记录：second 里同键的覆盖 first，结果按日期排序。</summary>
	private static List<Draw> Merge(List<Draw> first, List<Draw> second)
	{
		List<Draw> result = new List<Draw>(first.Count + second.Count);
		Dictionary<string, int> index = new Dictionary<string, int>(StringComparer.Ordinal);
		if (first != null)
		{
			foreach (Draw d in first)
			{
				if (d == null || string.IsNullOrEmpty(d.Date)) continue;
				index[d.Date + "|" + d.Period] = result.Count;
				result.Add(d);
			}
		}
		if (second != null)
		{
			foreach (Draw d in second)
			{
				if (d == null || string.IsNullOrEmpty(d.Date)) continue;
				string key = d.Date + "|" + d.Period;
				int at;
				if (index.TryGetValue(key, out at)) result[at] = d;
				else
				{
					index[key] = result.Count;
					result.Add(d);
				}
			}
		}
		result.Sort(CompareDraw);
		return result;
	}

	public static List<Draw> Parse(string text)
	{
		List<Draw> list = new List<Draw>();
		if (string.IsNullOrEmpty(text))
		{
			return list;
		}
		foreach (string raw in text.Split('\n'))
		{
			string line = raw.Trim();
			if (line.Length < 12) continue;
			// 兼容两种格式：逗号 CSV（网站/内置）和空格分隔（桌面版 开奖数据\新澳门记录.txt）
			string[] parts = line.Replace(',', ' ').Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
			if (parts.Length < 9) continue;
			int period;
			// 期号兼容两种写法：App/仓库的「342」和网站导出格式的「{0342期}」
			if (!int.TryParse(Digits(parts[1]), out period) || period <= 0) continue;
			Draw d = new Draw();
			d.Date = parts[0];
			d.Period = period;
			int cnt = Math.Min(20, parts.Length - 2);
			if (cnt > 7) cnt = 20;               // 快乐8
			else cnt = 7;                         // 六合彩
			d.BallCount = cnt;
			bool ok = true;
			for (int i = 0; i < cnt; i++)
			{
				int n;
				// 号码兼容「02」和网站导出的「★02」（特码前面的星号）
				if (!int.TryParse(Digits(parts[2 + i]), out n)) { ok = false; break; }
				d.Balls[i] = n;
				d.Total += n;
			}
			if (ok) list.Add(d);
		}
		return list;
	}

	/// <summary>
	/// 只取字符串里的数字：「{0342期}」→「342」、「★02」→「02」、「342」原样返回。
	/// 网站的期号/特码带括号和星号，直接 int.TryParse 会失败，整行都会被丢掉。
	/// </summary>
	private static string Digits(string s)
	{
		if (string.IsNullOrEmpty(s)) return "";
		bool pure = true;
		foreach (char c in s)
		{
			if (c < '0' || c > '9') { pure = false; break; }
		}
		if (pure) return s;
		StringBuilder sb = new StringBuilder(s.Length);
		foreach (char c in s)
		{
			if (c >= '0' && c <= '9') sb.Append(c);
		}
		return sb.ToString();
	}

	public static DrawInput InputAt(int index)
	{
		Draw cur = Rows[index];
		string[] d = cur.Date.Split('-');
		DrawInput input = new DrawInput();
		input.Date = cur.Date;
		input.Period = cur.Period;
		input.Balls = cur.Balls;
		input.PrevTotal = index > 0 ? Rows[index - 1].Total : 0;
		input.Year = int.Parse(d[0]);
		input.Month = int.Parse(d[1]);
		input.Day = int.Parse(d[2]);
		if (index + 1 < Rows.Count)
		{
			input.NextDate = Rows[index + 1].Date;
			input.NextPeriod = Rows[index + 1].Period;
			input.NextBalls = Rows[index + 1].Balls;
		}
		return input;
	}

	public static int[] AttributesAt(int index)
	{
		DrawInput input = InputAt(index);
		return MxyEngine.Attributes(input.Balls, true, input.Period, input.PrevTotal,
			input.Year, input.Month, input.Day);
	}
}
