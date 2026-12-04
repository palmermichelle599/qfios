using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace QFApp.Services;

/// <summary>
/// nq 指令引擎：一行一条指令，直接调本机各窗口的功能算，返回纯文本。
///
/// 支持的指令（大小写无关，"#" 或 "//" 开头的行是注释）：
///   开奖 [N]                        最近 N 期开奖（默认 10）
///   查询 [期数=N] [方向=X] [左=N] [右=N]   区域查询，后面跟公式
///   验证 [期数=N] [方向=X]                公式验证，后面跟公式
///   方案 &lt;方案名&gt; [期数=N] [方向=X]      跑一个 .fan 方案
///   帮助                            列出指令
///
/// 公式可以写在指令后面，也可以从下一行开始（直到下一条指令）。
/// </summary>
public static class NqEngine
{
	/// <summary>文本看起来像 nq 指令（给 AI 回复里挑 ```nq 代码块用）。</summary>
	public static bool Looks(string text)
	{
		if (string.IsNullOrWhiteSpace(text)) return false;
		string t = text.TrimStart();
		return t.StartsWith("开奖") || t.StartsWith("查询") || t.StartsWith("验证")
			|| t.StartsWith("方案") || t.StartsWith("帮助") || t.StartsWith("#");
	}

	/// <summary>执行一段 nq 文本，返回汇总结果。</summary>
	public static async Task<string> RunAsync(string text)
	{
		if (string.IsNullOrWhiteSpace(text)) return "（nq 内容为空）";
		string[] lines = text.Replace("\r", "").Split('\n');
		StringBuilder sb = new StringBuilder();
		List<string> pending = new List<string>();   // 属于当前指令的公式行
		string cur = "";
		int done = 0;

		for (int i = 0; i < lines.Length; i++)
		{
			string raw = lines[i];
			string line = raw.Trim();
			if (line.Length == 0) { pending.Add(""); continue; }
			if (line.StartsWith("#") || line.StartsWith("//")) continue;

			bool isCmd = IsCommand(line);
			if (isCmd && cur.Length > 0)
			{
				sb.Append(await ExecAsync(cur, string.Join("\n", pending).Trim('\n')));
				pending.Clear();
				done++;
			}
			if (isCmd) cur = line;
			else pending.Add(raw);
		}
		if (cur.Length > 0)
		{
			sb.Append(await ExecAsync(cur, string.Join("\n", pending).Trim('\n')));
			done++;
		}
		if (cur.Length == 0)
		{
			// 没有指令，只有公式：按「查询」理解
			sb.Append(await ExecAsync("查询", string.Join("\n", pending).Trim('\n')));
			done++;
		}
		return sb.ToString().TrimEnd();
	}

	private static bool IsCommand(string line)
	{
		string t = line.TrimStart();
		return t.StartsWith("开奖") || t.StartsWith("查询") || t.StartsWith("验证")
			|| t.StartsWith("方案") || t.StartsWith("帮助") || t.StartsWith("help")
			|| t.StartsWith("Help");
	}

	private static async Task<string> ExecAsync(string cmdLine, string body)
	{
		string[] w = cmdLine.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
		string verb = w.Length > 0 ? w[0] : "";
		try
		{
			if (verb == "帮助" || verb.Equals("help", StringComparison.OrdinalIgnoreCase))
				return Help();

			if (verb == "开奖")
			{
				int n = 10;
				if (w.Length > 1) int.TryParse(w[1], out n);
				return await DrawTextAsync(n);
			}

			if (verb == "查询")
			{
				XyFuncContext ctx = await BuildCtxAsync(cmdLine, body, 10);
				if (ctx == null) return "【查询】没有开奖数据，先更新数据。\n";
				ctx.Left = Opt(cmdLine, "左", 4);
				ctx.Right = Opt(cmdLine, "右", 4);
				string outp = await XyFuncRegistry.RunOffThreadAsync("查询", ctx, 120000);
				return "【查询】方向=" + DirName(ctx.Dir) + " 左" + ctx.Left + "右" + ctx.Right
					+ " 期数=" + ctx.Terms + "\n" + Cut(outp, 3000) + "\n";
			}

			if (verb == "验证")
			{
				XyFuncContext ctx = await BuildCtxAsync(cmdLine, body, 10);
				if (ctx == null) return "【验证】没有开奖数据，先更新数据。\n";
				string outp = await XyFuncRegistry.RunOffThreadAsync("验证", ctx, 120000);
				return "【验证】方向=" + DirName(ctx.Dir) + " 期数=" + ctx.Terms + "\n" + Cut(outp, 3000) + "\n";
			}

			if (verb == "方案")
			{
				if (w.Length < 2) return "【方案】要写方案名，例如：方案 b300011 期数=5\n";
				XyFuncContext ctx = await BuildCtxAsync(cmdLine, "", 5);
				if (ctx == null) return "【方案】没有开奖数据，先更新数据。\n";
				ctx.Input = w[1];
				ctx.ParamAText = w[1];
				string outp = await XyFuncRegistry.RunOffThreadAsync("方案计算", ctx, 300000);
				return "【方案 " + w[1] + "】方向=" + DirName(ctx.Dir) + " 期数=" + ctx.Terms + "\n"
					+ Cut(outp, 3000) + "\n";
			}
		}
		catch (Exception ex)
		{
			return "【" + verb + "】执行失败：" + ex.Message + "\n";
		}
		return "【" + verb + "】不认识的指令，发「帮助」看用法。\n";
	}

	private static string Help()
	{
		return "nq 指令：\n"
			+ "  开奖 [N]                          最近 N 期开奖（默认 10）\n"
			+ "  查询 [期数=N] [方向=X] [左=N] [右=N]  区域查询，公式写在后面或下一行\n"
			+ "  验证 [期数=N] [方向=X]              公式验证，公式写在后面或下一行\n"
			+ "  方案 <方案名> [期数=N] [方向=X]      跑一个 .fan 方案\n"
			+ "  帮助                              这条\n"
			+ "方向可写：特别号 / 平码一..平码六 / 纯平码 / 平特码\n";
	}

	private static async Task<XyFuncContext> BuildCtxAsync(string cmdLine, string body, int defTerms)
	{
		List<XyVerify.Row> rows = await RowsAsync();
		if (rows.Count == 0) return null;
		string formulas = StripOptions(body).Trim();
		string inline = StripOptions(StripVerb(cmdLine));
		if (inline.Length > 0)
		{
			formulas = inline + (formulas.Length > 0 ? "\n" + formulas : "");
		}
		XyFuncContext ctx = new XyFuncContext
		{
			Rows = rows,
			EndIndex = rows.Count - 1,
			Terms = Opt(cmdLine, "期数", defTerms),
			Dir = DirOf(cmdLine),
			ClassIdx = ClassOf(formulas),
			Input = formulas,
			ParamAText = "nq 指令",
			Left = 4,
			Right = 4
		};
		if (ctx.Terms < 1) ctx.Terms = 1;
		if (ctx.Terms > 200) ctx.Terms = 200;
		return ctx;
	}

	private static async Task<List<XyVerify.Row>> RowsAsync()
	{
		await DrawStore.LoadAsync(false);
		List<XyVerify.Row> rows = new List<XyVerify.Row>();
		foreach (Draw d in DrawStore.Rows)
		{
			int y;
			int.TryParse((d.Date ?? "").Substring(0, 4), out y);
			rows.Add(new XyVerify.Row { Year = y, Period = d.Period, Balls = d.Balls });
		}
		return rows;
	}

	private static async Task<string> DrawTextAsync(int n)
	{
		List<XyVerify.Row> rows = await RowsAsync();
		if (rows.Count == 0) return "【开奖】没有开奖数据，先更新数据。\n";
		if (n < 1) n = 1;
		if (n > 100) n = 100;
		StringBuilder sb = new StringBuilder();
		sb.Append("【开奖】共 ").Append(rows.Count).Append(" 期，最近 ").Append(n).Append(" 期：\n");
		for (int i = Math.Max(0, rows.Count - n); i < rows.Count; i++)
		{
			XyVerify.Row r = rows[i];
			sb.Append(r.Year).Append(" 第").Append(r.Period.ToString("000")).Append(" 期：");
			for (int k = 0; k < 7 && k < r.Balls.Length; k++) sb.Append(r.Balls[k].ToString("00")).Append(' ');
			sb.Append('\n');
		}
		return sb.ToString();
	}

	/// <summary>从指令里取 key=值 / key值 两种写法的整数。</summary>
	private static int Opt(string cmdLine, string key, int def)
	{
		int i = cmdLine.IndexOf(key, StringComparison.Ordinal);
		if (i < 0) return def;
		string rest = cmdLine.Substring(i + key.Length).TrimStart('=', '：', ':', ' ');
		int j = 0;
		while (j < rest.Length && char.IsDigit(rest[j])) j++;
		int v;
		if (j > 0 && int.TryParse(rest.Substring(0, j), out v)) return v;
		return def;
	}

	/// <summary>去掉行内选项（期数= / 方向= / 左= / 右=）只留公式。</summary>
	private static string StripOptions(string s)
	{
		if (string.IsNullOrEmpty(s)) return "";
		string[] keys = { "期数", "方向", "左", "右" };
		string[] w = s.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
		StringBuilder sb = new StringBuilder();
		for (int i = 0; i < w.Length; i++)
		{
			bool isOpt = false;
			foreach (string k in keys)
			{
				if (w[i].StartsWith(k + "=") || w[i].StartsWith(k + "：") || w[i].StartsWith(k + ":")) { isOpt = true; break; }
			}
			if (!isOpt) sb.Append(w[i]).Append('\n');
		}
		return sb.ToString();
	}

	private static string StripVerb(string cmdLine)
	{
		if (string.IsNullOrEmpty(cmdLine)) return "";
		int sp = cmdLine.IndexOf(' ');
		return sp < 0 ? "" : cmdLine.Substring(sp + 1);
	}

	private static int DirOf(string cmdLine)
	{
		if (cmdLine.IndexOf("平特码", StringComparison.Ordinal) >= 0) return 8;
		if (cmdLine.IndexOf("纯平码", StringComparison.Ordinal) >= 0) return 7;
		string[] cn = { "平码一", "平码二", "平码三", "平码四", "平码五", "平码六" };
		for (int i = 0; i < cn.Length; i++)
		{
			if (cmdLine.IndexOf("方向=" + cn[i], StringComparison.Ordinal) >= 0
				|| cmdLine.IndexOf("方向" + cn[i], StringComparison.Ordinal) >= 0) return i;
		}
		return 6;   // 特别号
	}

	private static string DirName(int dir)
	{
		string[] cn = { "平码一", "平码二", "平码三", "平码四", "平码五", "平码六" };
		if (dir >= 0 && dir < cn.Length) return cn[dir];
		if (dir == 7) return "纯平码";
		if (dir == 8) return "平特码";
		return "特别号";
	}

	/// <summary>从公式里的 [X类] 标签推属性类，推不出就用肖位类。</summary>
	private static int ClassOf(string formulas)
	{
		int i = formulas.IndexOf('[');
		int j = formulas.IndexOf(']', i + 1);
		if (i >= 0 && j > i)
		{
			string tag = formulas.Substring(i + 1, j - i - 1);
			for (int k = 0; k < MxyEngine.ClassNames.Length; k++)
			{
				if (MxyEngine.ClassNames[k] == tag) return k;
			}
		}
		return 3;   // 肖位类
	}

	private static string Cut(string s, int n)
	{
		if (string.IsNullOrEmpty(s)) return "";
		return s.Length <= n ? s : s.Substring(0, n) + "\n…（后面省略）";
	}
}
