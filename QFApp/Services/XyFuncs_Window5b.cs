using System;
using System.Collections.Generic;
using System.Text;

namespace QFApp.Services;

/// <summary>
/// 窗口5 的两个文本类功能（原版 HandleFangangTiaojianIn5 的 case 2 / case 3）：
///   文本结果综合  MakeXy5DataZonghe      28718 —— 把「【N次】:…」各行按取值累加后综合输出
///   文本结果提取  MakeXy5TextResultTiqu  41315 —— 按组数提取累计最高的若干取值
///
/// 原版这两支都要走 CStdioFile 读临时文件，本版直接吃「综合输入框」里的文本。
/// </summary>
internal static class W5Text
{
	/// <summary>解析一行「【12次】:鼠,牛,虎,(3码)」→ 次数 + 取值名。</summary>
	private static bool ParseLine(string line, out int count, out List<string> names)
	{
		count = 0;
		names = new List<string>();
		string s = (line ?? "").Trim();
		int a = s.IndexOf('【');
		int b = s.IndexOf('次', a + 1);
		if (a < 0 || b < 0) return false;
		int colon = s.IndexOf(':', b);
		if (colon < 0) colon = s.IndexOf('：', b);
		if (colon < 0) return false;
		if (!int.TryParse(s.Substring(a + 1, b - a - 1).Trim(), out count)) return false;

		string rest = s.Substring(colon + 1);
		// 去掉「(3码)」这类尾巴
		int p = rest.IndexOf('(');
		if (p < 0) p = rest.IndexOf('（');
		if (p >= 0) rest = rest.Substring(0, p);

		foreach (string raw in rest.Split(new[] { ',', '，', '、', ' ' }, StringSplitOptions.RemoveEmptyEntries))
		{
			string n = raw.Trim().TrimStart('★', '☆');
			if (n.Length > 0) names.Add(n);
		}
		return names.Count > 0;
	}

	private static Dictionary<string, long> Accumulate(string text, out int lines, out int used)
	{
		Dictionary<string, long> total = new Dictionary<string, long>();
		lines = 0; used = 0;
		foreach (string raw in (text ?? "").Replace("\r", "").Split('\n'))
		{
			lines++;
			int c;
			List<string> names;
			if (!ParseLine(raw, out c, out names)) continue;
			used++;
			foreach (string n in names)
			{
				long cur;
				total.TryGetValue(n, out cur);
				total[n] = cur + c;
			}
		}
		return total;
	}

	/// <summary>文本结果综合：按取值累加次数，从高到低输出。</summary>
	public static string Zonghe(XyFuncContext ctx)
	{
		int lines, used;
		Dictionary<string, long> total = Accumulate(ctx == null ? "" : ctx.Input, out lines, out used);
		if (total.Count == 0)
		{
			return "文本结果综合：输入框里没有「【N次】:…」这样的行。\n"
				 + "把窗口3/5 的结果整段粘到综合输入框再点执行。";
		}

		List<KeyValuePair<string, long>> list = new List<KeyValuePair<string, long>>(total);
		list.Sort(delegate (KeyValuePair<string, long> x, KeyValuePair<string, long> y)
		{
			int c = y.Value.CompareTo(x.Value);
			return c != 0 ? c : string.CompareOrdinal(x.Key, y.Key);
		});

		StringBuilder sb = new StringBuilder();
		sb.Append("文本结果综合：读取 ").Append(lines).Append(" 行，有效 ").Append(used)
		  .Append(" 行，合并 ").Append(list.Count).Append(" 个取值\r\n\r\n");
		foreach (KeyValuePair<string, long> kv in list)
		{
			sb.Append('【').Append(kv.Value).Append("次】:").Append(kv.Key).Append("\r\n");
		}
		return sb.ToString();
	}

	/// <summary>文本结果提取：按「需要组数」(ParamA) 取累计最高的前 N 个取值。</summary>
	public static string Tiqu(XyFuncContext ctx)
	{
		int lines, used;
		Dictionary<string, long> total = Accumulate(ctx == null ? "" : ctx.Input, out lines, out used);
		if (total.Count == 0)
		{
			return "文本结果提取：输入框里没有可提取的「【N次】:…」行。";
		}

		int groups = ctx != null && ctx.ParamA > 0 ? ctx.ParamA : 10;
		List<KeyValuePair<string, long>> list = new List<KeyValuePair<string, long>>(total);
		list.Sort(delegate (KeyValuePair<string, long> x, KeyValuePair<string, long> y)
		{
			int c = y.Value.CompareTo(x.Value);
			return c != 0 ? c : string.CompareOrdinal(x.Key, y.Key);
		});

		StringBuilder sb = new StringBuilder();
		sb.Append("文本结果提取：读取 ").Append(lines).Append(" 行，有效 ").Append(used)
		  .Append(" 行，按累计取前 ").Append(groups).Append(" 组\r\n\r\n");
		int n = 0;
		foreach (KeyValuePair<string, long> kv in list)
		{
			if (n >= groups) break;
			sb.Append('【').Append(kv.Value).Append("次】:").Append(kv.Key).Append("\r\n");
			n++;
		}
		return sb.ToString();
	}
}

internal sealed class XyFuncW5Zonghe : IXyFunc
{
	public string Name { get { return "文本结果综合"; } }
	public string Run(XyFuncContext ctx) { return W5Text.Zonghe(ctx); }
}

internal sealed class XyFuncW5Tiqu : IXyFunc
{
	public string Name { get { return "文本结果提取"; } }
	public string Run(XyFuncContext ctx) { return W5Text.Tiqu(ctx); }
}
