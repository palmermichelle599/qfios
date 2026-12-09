using System;
using System.Collections.Generic;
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

	public static async Task<List<Draw>> LoadAsync(bool force)
	{
		if (Rows.Count > 0 && !force)
		{
			return Rows;
		}
		string text = await DrawRepo.LoadAsync();
		// 换彩种后如果拿不到数据，必须清空，否则会显示上一个彩种的旧记录
		if (string.IsNullOrWhiteSpace(text))
		{
			Rows.Clear();
			LoadedType = DrawRepo.Current;
			return Rows;
		}
		List<Draw> list = Parse(text);
		// 显示期号对齐网站：源期号 + 该彩种的偏移
		try
		{
			int off = DrawRepo.Cur != null ? DrawRepo.Cur.PeriodOffset : 0;
			if (off != 0)
			{
				foreach (Draw d in list) d.Period += off;
			}
		}
		catch
		{
		}
		Rows.Clear();
		Rows.AddRange(list);
		LoadedType = DrawRepo.Current;
		return Rows;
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
