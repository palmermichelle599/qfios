using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace QFApp.Services;

/// <summary>一个期号抓到的结果：期号 + 该期的取值列表（一条一行，去重后按页面顺序）。</summary>
public sealed class AiGrabEntry
{
	public int Period { get; set; }
	/// <summary>该期取值的显示行，例如「345 → 虎,兔,马」。</summary>
	public string Line { get; set; } = "";
	public List<string> Values { get; } = new List<string>();
}

/// <summary>
/// 「AI 抓数据」的结果：Ok=true 时 Message 是成功那句话（含期号/条数/保存位置），
/// Ok=false 时 Message 已经是一句人话（不含正则/异常名/技术名词），页面直接显示就行。
/// </summary>
public sealed class AiGrabResult
{
	public bool Ok { get; set; }
	public string Kind { get; set; } = "";
	/// <summary>整批抓到的期数（= 写出的文件数）。</summary>
	public int PeriodCount { get; set; }
	/// <summary>整批抓到的条数（各期取值个数之和）。</summary>
	public int TotalRows { get; set; }
	/// <summary>页面直接显示的那一句话（成功/失败都只有这一句）。</summary>
	public string Message { get; set; } = "";
	/// <summary>成功时第一个写出的文件（绝对路径）。</summary>
	public string SavedPath { get; set; } = "";
	public List<string> SavedPaths { get; } = new List<string>();
	/// <summary>抓到的期号（新的在前）。</summary>
	public List<AiGrabEntry> Entries { get; } = new List<AiGrabEntry>();
	/// <summary>成功的那条网址。</summary>
	public string Url { get; set; } = "";
}

/// <summary>
/// 「AI 抓数据」：用户只给「类型名 + 网址 + 要抓什么」，剩下全自动——
///
///   1. 抓网页（GBK/UTF-8 自动判；一个网址打不开就换下一个）；
///   2. 去掉 script/style 截 ≤15KB 正文喂给 AI（Key / 地址 / 模型都复用 AI 页面那一套）；
///   3. 要 AI 只回 {"kind","listPattern","itemPattern","contentPattern"}，本机校验规则能不能用、
///      能不能真抓到东西，不行就带上原因重试（最多 3 轮，用户看不到这些）；
///   4. 用 AI 给的规则解析页面（复用 SourceScraper 的解析/归一化），得到「期号 → 值列表」；
///   5. 至少 1 条且期号认得出才算成功：每期存一份 XY\自定义统计\{类型}\{期号}.txt
///      （格式与现有统计一致：期号= / 正文统计行）；
///   6. 成功后把这条规则「追加」进 XY\抓取源.json（只追加，不动用户手改过的条目），
///      下次类型下拉里就能选到这个类型。
///
/// 失败只回一句人话（见 <see cref="AiGrabResult.Message"/>），绝不把正则/异常原样抛给用户。
/// </summary>
public static class AiGrab
{
	/// <summary>一次最多处理几个网址（多了费钱也费时间）。</summary>
	public const int MaxUrls = 6;
	/// <summary>预览最多显示多少条（期）。</summary>
	public const int MaxPreview = 10;
	/// <summary>一个网址最多让 AI 试几轮（含换详情页内容再问一次）。</summary>
	private const int MaxRounds = 3;

	/// <summary>给 AI 的正文片段上限：和「抓取源」AI 配规则保持同一口径。</summary>
	public const int MaxExcerpt = ScrapeRuleAi.MaxExcerpt;

	private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(40) };

	// ------------------------------------------------------------------ 目录 / 类型

	/// <summary>自定义统计根目录：XY\自定义统计。</summary>
	public static string RootDir
	{
		get
		{
			XyDirs.Ensure();
			return Path.Combine(XyDirs.Root, "自定义统计");
		}
	}

	/// <summary>类型名做目录名：去掉路径非法字符，空串兜底成「自定义」。</summary>
	public static string SafeKind(string kind)
	{
		string s = (kind ?? "").Trim();
		try
		{
			foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
		}
		catch
		{
		}
		s = s.Replace('/', '_').Replace('\\', '_').Replace(':', '_').Trim();
		if (s.Length == 0) s = "自定义";
		if (s.Length > 40) s = s.Substring(0, 40);
		return s;
	}

	/// <summary>该类型的保存目录（自动创建）：XY\自定义统计\{类型}\。</summary>
	public static string DirOf(string kind)
	{
		string d = Path.Combine(RootDir, SafeKind(kind));
		try { Directory.CreateDirectory(d); } catch { }
		return d;
	}

	/// <summary>界面显示用的保存位置（不露手机上的真实路径）：XY\自定义统计\{类型}\。</summary>
	public static string DisplayDir(string kind)
	{
		return "XY\\自定义统计\\" + SafeKind(kind) + "\\";
	}

	/// <summary>已有的类型名（抓取源里出现过的 + 两个常用类型），页面「选已有」用。</summary>
	public static List<string> KnownKinds()
	{
		List<string> list = new List<string>();
		try
		{
			foreach (string k in SourceScraper.Kinds())
			{
				if (!string.IsNullOrEmpty(k) && !list.Contains(k)) list.Add(k);
			}
		}
		catch
		{
		}
		foreach (string k in new[] { "一肖", "七尾" })
		{
			if (!list.Contains(k)) list.Add(k);
		}
		return list;
	}

	// ------------------------------------------------------------------ 主流程

	/// <summary>
	/// 跑一次「AI 抓数据」。urlsText 是多行网址（一行一个）；want 是「要抓什么」的白话。
	/// 整个过程不抛异常：任何失败都折成 <see cref="AiGrabResult.Message"/> 里的一句人话。
	/// </summary>
	public static async Task<AiGrabResult> RunAsync(string kind, string urlsText, string want,
		IProgress<string> progress, CancellationToken ct)
	{
		AiGrabResult r = new AiGrabResult { Kind = (kind ?? "").Trim() };
		string wantText = (want ?? "").Trim();
		List<string> urls = ParseUrls(urlsText);
		if (r.Kind.Length == 0) return Fail(r, "❌ 先填一下类型名（比如 一肖、七尾）。");
		if (wantText.Length == 0) return Fail(r, "❌ 再填一下要抓什么（比如 每期的生肖）。");
		if (urls.Count == 0) return Fail(r, "❌ 先填网址，一行一个。");
		if (ScrapeRuleAi.ApiKey.Length == 0)
			return Fail(r, "❌ 还没填 AI 的 Key：到 AI 页面填好，再回来点开始。");

		bool anyPageOk = false;
		for (int i = 0; i < urls.Count; i++)
		{
			ct.ThrowIfCancellationRequested();
			string url = urls[i];
			progress?.Report(urls.Count > 1
				? "正在打开第 " + (i + 1) + "/" + urls.Count + " 个网页…"
				: "正在打开网页…");

			string html = "";
			try
			{
				html = await SourceScraper.FetchPageAsync(url, ct);
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch
			{
				continue;   // 这个网址打不开 → 自动换下一个
			}
			if (string.IsNullOrWhiteSpace(html)) continue;
			anyPageOk = true;

			string excerpt = ScrapeRuleAi.BuildExcerpt(html, null);
			if (excerpt.Length == 0) continue;

			GrabOutcome got;
			try
			{
				got = await TryUrlAsync(r.Kind, wantText, url, html, excerpt, progress, ct);
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (AiGrabAiException ex)
			{
				// AI 那边的问题：Key / 额度 / 连不上 —— 换网址也没用，直接给人话
				return Fail(r, ex.Human);
			}
			catch
			{
				got = null;
			}
			if (got != null && got.Rows.Count > 0)
			{
				AiGrabEntry[] entries = GroupByPeriod(got.Rows);
				if (entries.Length > 0)
				{
					progress?.Report("正在保存…");
					List<string> paths = SaveAll(r, entries, url);
					if (paths.Count == 0) return Fail(r, "❌ 抓到了，但没存下来，稍后再试一次。");
					Remember(got.Rule, wantText);
					return Succeed(r, entries, paths, url);
				}
			}
			// 这个网址没抓到 → 继续换下一个
		}

		if (!anyPageOk) return Fail(r, "❌ 这个网址打不开，换个网址试试？");
		return Fail(r, "❌ 没抓到数据：这个页面里没找到你说的“" + Trim(wantText, 12) + "”，换个网址试试？");
	}

	/// <summary>一次尝试的结果：规则 + 解析出来的行。</summary>
	private sealed class GrabOutcome
	{
		public ScrapeRule Rule;
		public List<StatRow> Rows = new List<StatRow>();
	}

	/// <summary>
	/// 对一条网址：问 AI → 校验 → 解析，最多 3 轮。
	/// 如果 AI 说这个页面只是「一堆链接」，第 2 轮就把其中一条内容页的内容也给它看，
	/// 让它按内容页写取值的写法；这时取链接的那条规则沿用上一轮的（这样每一列的内容页都会被抓到，
	/// 不会只抓到看过的这一条）。
	/// </summary>
	private static async Task<GrabOutcome> TryUrlAsync(string kind, string want, string url, string html,
		string excerpt, IProgress<string> progress, CancellationToken ct)
	{
		string forAi = excerpt;
		string note = "";
		string previousJson = "";
		string failure = "";
		// 已经验证过能取到链接的「列表规则」：下一轮如果 AI 只写了取值，就拼在它前面用
		string listPatternSoFar = "";
		GrabOutcome last = null;

		for (int round = 0; round < MaxRounds; round++)
		{
			ct.ThrowIfCancellationRequested();
			progress?.Report(round == 0 ? "AI 正在看网页…" : "AI 正在再试一次…");

			string user = BuildPrompt(kind, want, url, forAi, note, previousJson, failure);
			string content = await ChatAsync("你是网页抓取规则生成器。只输出一个 JSON 对象，不要解释，不要 markdown。", user, ct);
			previousJson = content;

			ScrapeRule rule = ReadRule(content, kind, url, out string ruleError);
			if (rule == null)
			{
				failure = "上一次输出不能直接用：" + ruleError;
				continue;
			}

			ScrapeRule use = rule;
			if (listPatternSoFar.Length > 0 && string.IsNullOrWhiteSpace(rule.ListPattern))
			{
				use = rule.Clone();
				use.ListPattern = listPatternSoFar;
			}

			SourceResult sr;
			try
			{
				// 网址本身就是内容页 → 直接用已经抓下来的 HTML 解析，不再联网；
				// 是列表页（规则要给链接）→ 交给 SourceScraper 的列表+详情流程。
				sr = string.IsNullOrWhiteSpace(use.ListPattern)
					? SourceScraper.ParseHtml(use, html, want)
					: await SourceScraper.TestAsync(use, null, ct);
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex)
			{
				failure = "用上一次的规则解析时出错：" + Trim(ex.Message, 120);
				continue;
			}

			last = new GrabOutcome { Rule = use };
			if (sr != null)
			{
				foreach (StatRow row in sr.Rows)
				{
					if (row == null || row.Period <= 0 || string.IsNullOrWhiteSpace(row.Value)) continue;
					last.Rows.Add(row);
				}
			}
			if (last.Rows.Count > 0) return last;

			// 一条都没抓到：把原因带回去，必要时换「内容页」内容再问一次
			if (!string.IsNullOrWhiteSpace(rule.ListPattern) && round == 0)
			{
				string detail = await FirstDetailExcerptAsync(rule, html, ct);
				if (detail.Length > 0)
				{
					listPatternSoFar = rule.ListPattern;
					forAi = detail;
					note = "【补充】上面那段是列表页（只有链接）。下面这段是列表里点进去的第一条内容页，"
						+ "同一个站点的每一条内容页结构都一样：要抓的内容在这里面。\n";
					failure = "上一次只写了取链接的规则，没有给出内容页里取值的写法。";
					continue;
				}
			}
			failure = string.IsNullOrEmpty(sr != null ? sr.Error : "")
				? "用上一次的规则，这段内容里一条都没抓到。"
				: "用上一次的规则解析失败：" + Trim(sr.Error, 120);
		}
		return last;
	}

	/// <summary>列表页规则匹配到的第一条链接，抓下来截一段给 AI 当参考（失败返回空串）。</summary>
	private static async Task<string> FirstDetailExcerptAsync(ScrapeRule rule, string listHtml, CancellationToken ct)
	{
		try
		{
			Regex re = new Regex(rule.ListPattern, RegexOptions.IgnoreCase);
			foreach (Match m in re.Matches(listHtml ?? ""))
			{
				string href = "";
				try { href = m.Groups["url"].Success ? m.Groups["url"].Value : (m.Groups.Count > 1 ? m.Groups[1].Value : ""); }
				catch { }
				if (string.IsNullOrWhiteSpace(href)) continue;
				string full = href;
				try { full = new Uri(new Uri(rule.Url), WebUtility.HtmlDecode(href)).ToString(); } catch { }
				string html = await SourceScraper.FetchPageAsync(full, ct);
				string ex = ScrapeRuleAi.BuildExcerpt(html, rule.ContentPattern);
				if (ex.Length > 400) return ex;
			}
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch
		{
		}
		return "";
	}

	// ------------------------------------------------------------------ 期号 / 保存

	/// <summary>把解析出来的行按「期号」归并：新的在前，值去重后按页面顺序。</summary>
	private static AiGrabEntry[] GroupByPeriod(List<StatRow> rows)
	{
		List<AiGrabEntry> list = new List<AiGrabEntry>();
		foreach (IGrouping<int, StatRow> g in rows.Where(x => x != null && x.Period > 0)
			.GroupBy(x => x.Period).OrderByDescending(x => x.Key))
		{
			AiGrabEntry e = new AiGrabEntry { Period = g.Key };
			foreach (StatRow row in g)
			{
				string v = (row.Value ?? "").Trim();
				if (v.Length == 0 || e.Values.Contains(v)) continue;
				e.Values.Add(v);
			}
			if (e.Values.Count == 0) continue;
			e.Line = g.Key + " → " + string.Join(",", e.Values.ToArray());
			list.Add(e);
		}
		return list.ToArray();
	}

	/// <summary>每期写一份 XY\自定义统计\{类型}\{期号}.txt（格式与现有统计一致）。返回写出的文件。</summary>
	private static List<string> SaveAll(AiGrabResult r, AiGrabEntry[] entries, string url)
	{
		List<string> paths = new List<string>();
		foreach (AiGrabEntry e in entries)
		{
			string path = SaveOne(r.Kind, e, url);
			if (path.Length > 0) paths.Add(path);
		}
		return paths;
	}

	private static string SaveOne(string kind, AiGrabEntry entry, string url)
	{
		try
		{
			string body = StatsBody(kind, entry, url);
			StringBuilder sb = new StringBuilder();
			sb.Append("期号=").Append(entry.Period.ToString()).Append("\r\n");
			sb.Append("类型=").Append(kind).Append("\r\n");
			sb.Append("保存时间=").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("\r\n");
			if (!string.IsNullOrEmpty(url)) sb.Append("来源=").Append(url).Append("\r\n");
			sb.Append("----\r\n");
			sb.Append(body ?? "");

			string path = Path.Combine(DirOf(kind), entry.Period.ToString() + ".txt");
			File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
			return path;
		}
		catch
		{
			return "";
		}
	}

	/// <summary>正文：复用 SourceStatsFormat（和「一肖/七尾统计」存档的统计行一模一样）。</summary>
	private static string StatsBody(string kind, AiGrabEntry entry, string url)
	{
		try
		{
			MultiStatResult mr = new MultiStatResult
			{
				Period = entry.Period,
				Kind = kind,
				PeriodLabel = entry.Period + "期"
			};
			SourceResult sr = new SourceResult
			{
				Name = kind + "（AI 抓取）",
				Kind = kind,
				Url = url ?? ""
			};
			foreach (string v in entry.Values)
				sr.Rows.Add(new StatRow { Source = sr.Name, Title = kind, Period = entry.Period, Value = v });
			mr.Sources.Add(sr);
			string text = SourceStatsFormat.Build(mr);
			if (!string.IsNullOrWhiteSpace(text)) return text + "\n";
		}
		catch
		{
		}
		StringBuilder sb = new StringBuilder();
		sb.Append("📊 ").Append(entry.Period).Append("期 ").Append(kind).Append("｜共 ")
		  .Append(entry.Values.Count).Append(" 条\n");
		sb.Append("取值：").Append(string.Join(",", entry.Values.ToArray())).Append('\n');
		return sb.ToString();
	}

	private static AiGrabResult Succeed(AiGrabResult r, AiGrabEntry[] entries, List<string> paths, string url)
	{
		r.Ok = true;
		r.Url = url ?? "";
		r.Entries.AddRange(entries);
		r.SavedPaths.AddRange(paths);
		r.SavedPath = paths.Count > 0 ? paths[0] : "";
		r.PeriodCount = entries.Length;
		int total = 0;
		foreach (AiGrabEntry e in entries) total += e.Values.Count;
		r.TotalRows = total;

		string periods;
		if (entries.Length == 1)
		{
			periods = entries[0].Period + " 期";
		}
		else if (entries.Length == 2)
		{
			periods = entries[0].Period + "、" + entries[1].Period + " 期";
		}
		else
		{
			periods = entries[0].Period + "～" + entries[entries.Length - 1].Period + " 期（共 " + entries.Length + " 期）";
		}
		string where = "已保存到 " + DisplayDir(r.Kind);
		if (entries.Length == 1)
			where += Path.GetFileName(paths[0]);
		else
			where += "（" + paths.Count + " 个文件）";
		r.Message = "✅ 抓取成功：" + periods + "，共 " + total + " 条，" + where;
		return r;
	}

	private static AiGrabResult Fail(AiGrabResult r, string message)
	{
		r.Ok = false;
		r.Message = message ?? "";
		return r;
	}

	// ------------------------------------------------------------------ 记住类型（追加到抓取源.json）

	/// <summary>
	/// 把这次能用的规则「追加」进 XY\抓取源.json（作为一条普通源），下次类型下拉里就能选到这个类型。
	/// 只追加：同一个类型 + 同一个网址已经有一条源了就不再重复加（否则统计页会把同一份数据算两遍），
	/// 也绝不覆盖用户手改过的条目；这一步失败不影响抓取结果。
	/// </summary>
	private static void Remember(ScrapeRule rule, string want)
	{
		if (rule == null) return;
		try
		{
			foreach (ScrapeRuleStore.ScrapeRuleInfo info in ScrapeRuleStore.Infos())
			{
				ScrapeRule ex = info != null ? info.Rule : null;
				if (ex == null) continue;
				if (!string.Equals((ex.Kind ?? "").Trim(), (rule.Kind ?? "").Trim(), StringComparison.Ordinal)) continue;
				if (!string.Equals((ex.Url ?? "").Trim(), (rule.Url ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) continue;
				return;   // 同类型同网址已经有源了：不重复加（内置的、用户改过的都不动）
			}
			ScrapeRule add = rule.Clone();
			add.Id = "";
			add.Name = rule.Kind + "（AI 抓数据）";
			add.Marker = "";
			add.Notes = "AI 抓数据：" + Trim(want, 60) + " · " + DateTime.Now.ToString("yyyy-MM-dd HH:mm");
			ScrapeRuleStore.Add(add, out _);
		}
		catch
		{
		}
	}

	// ------------------------------------------------------------------ 让 AI 写规则

	private static string BuildPrompt(string kind, string want, string url, string excerpt,
		string note, string previousJson, string failure)
	{
		StringBuilder sb = new StringBuilder();
		sb.Append("【任务】按下面这个网页的内容，给出一条能抓到「用户要抓的东西」的规则。\n");
		sb.Append("只输出一个 JSON 对象，不要解释，不要 markdown。\n");
		sb.Append("【类型】").Append(kind).Append('\n');
		sb.Append("【用户要抓什么】").Append(want).Append('\n');
		sb.Append("【网址】").Append(url).Append("\n\n");
		if (!string.IsNullOrEmpty(note)) sb.Append(note).Append('\n');
		sb.Append("【网页内容（已去掉 script/style，保留了标签结构）】\n");
		sb.Append(excerpt).Append("\n【内容结束】\n\n");
		if (!string.IsNullOrEmpty(previousJson))
		{
			sb.Append("【上一次的输出】\n").Append(Trim(previousJson, 2200)).Append('\n');
			sb.Append("【上一次为什么不行】\n").Append(Trim(failure, 600)).Append('\n');
			sb.Append("请针对这个问题改一版，重新只输出一个 JSON。\n\n");
		}
		sb.Append("【只输出这个 JSON】\n");
		sb.Append("{\"kind\":\"").Append(kind).Append("\",\"listPattern\":\"\",\"itemPattern\":\"\",\"contentPattern\":\"\"}\n\n");
		sb.Append("【字段要求】\n");
		sb.Append("· itemPattern：必填。用 (?<value>…) 把要抓的那段文字括起来（文字/号码/生肖都行）；\n");
		sb.Append("  如果这一行里有期号（像「344期」），就在同一行再加 (?<period>\\d{1,4})。\n");
		sb.Append("· contentPattern：可选。页面里其他地方也有相似文字时，先用它把正文区切出来；只能有 1 个括号；\n");
		sb.Append("  不确定就写空字符串。\n");
		sb.Append("· listPattern：只有「这个页面本身只是一堆链接，点进去才是内容」时才写，用 (?<url>…) 括住链接；\n");
		sb.Append("  否则写空字符串。\n");
		sb.Append("· 按「一期一条」来抓，不要把标题、导航、日期里的字当成数据；太窄的写法要放宽一点。\n");
		sb.Append("· JSON 里的反斜杠要转义：\\d 写成 \\\\d，\\s 写成 \\\\s。\n");
		return sb.ToString();
	}

	/// <summary>AI 返回的内容 → 一条可用的规则；读不出来/不能用返回 null（error 里是原因，只给内部重试用）。</summary>
	private static ScrapeRule ReadRule(string content, string kind, string url, out string error)
	{
		error = "";
		string json = ExtractJson(content);
		if (json.Length == 0)
		{
			error = "没找到 JSON";
			return null;
		}
		string kindText = kind;
		string list, item, content2;
		try
		{
			using JsonDocument doc = JsonDocument.Parse(json);
			JsonElement root = doc.RootElement;
			JsonElement obj = root;
			// 兼容模型多包一层 {"candidates":[…]} 的写法：取第一条
			JsonElement arr;
			if (root.ValueKind == JsonValueKind.Object
				&& root.TryGetProperty("candidates", out arr)
				&& arr.ValueKind == JsonValueKind.Array
				&& arr.GetArrayLength() > 0)
			{
				obj = arr[0];
			}
			if (obj.ValueKind != JsonValueKind.Object)
			{
				error = "不是 JSON 对象";
				return null;
			}
			list = Field(obj, "listPattern");
			item = Field(obj, "itemPattern");
			content2 = Field(obj, "contentPattern");
			string k = Field(obj, "kind");
			if (!string.IsNullOrWhiteSpace(k)) kindText = k.Trim();
		}
		catch (Exception ex)
		{
			error = "JSON 不合法：" + Trim(ex.Message, 120);
			return null;
		}
		if (string.IsNullOrWhiteSpace(item))
		{
			error = "没有给 itemPattern";
			return null;
		}

		ScrapeRule rule = new ScrapeRule
		{
			Name = "AI 抓数据-" + kindText,
			Kind = kindText,
			Url = (url ?? "").Trim(),
			ListPattern = list ?? "",
			ItemPattern = item ?? "",
			ContentPattern = content2 ?? "",
			Encoding = "自动",
			RetryCount = 1
		};
		// 本机校验：正则能不能编译、有没有取值命名组、网址是否允许……错误文本只用于让 AI 再试一次
		string bad = ScrapeRuleStore.Validate(rule);
		if (!string.IsNullOrEmpty(bad))
		{
			error = bad;
			return null;
		}
		return rule;
	}

	private static string Field(JsonElement obj, string name)
	{
		foreach (JsonProperty p in obj.EnumerateObject())
		{
			if (!string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
			if (p.Value.ValueKind == JsonValueKind.String) return p.Value.GetString() ?? "";
			return "";
		}
		return "";
	}

	/// <summary>从回复里抠出 JSON（去掉 ``` 围栏，取第一个 { 到最后一个 }）。</summary>
	private static string ExtractJson(string content)
	{
		if (string.IsNullOrWhiteSpace(content)) return "";
		string s = content.Trim();
		if (s.StartsWith("```", StringComparison.Ordinal))
		{
			int nl = s.IndexOf('\n');
			if (nl >= 0) s = s.Substring(nl + 1);
			int end = s.LastIndexOf("```", StringComparison.Ordinal);
			if (end >= 0) s = s.Substring(0, end);
			s = s.Trim();
		}
		int a = s.IndexOf('{');
		int b = s.LastIndexOf('}');
		if (a < 0 || b <= a) return "";
		return s.Substring(a, b - a + 1);
	}

	// ------------------------------------------------------------------ AI 接口

	private sealed class AiGrabAiException : Exception
	{
		public string Human;
		public AiGrabAiException(string human) : base(human) { Human = human; }
	}

	/// <summary>调用 OpenAI 兼容的 /chat/completions（Key/地址/模型都取 AI 页面存的那一份）。</summary>
	private static async Task<string> ChatAsync(string system, string user, CancellationToken ct)
	{
		string key = ScrapeRuleAi.ApiKey;
		if (key.Length == 0) throw new AiGrabAiException("❌ 还没填 AI 的 Key：到 AI 页面填好，再回来点开始。");

		JsonObject payload = new JsonObject
		{
			["model"] = ScrapeRuleAi.Model,
			["messages"] = new JsonArray
			{
				new JsonObject { ["role"] = "system", ["content"] = system },
				new JsonObject { ["role"] = "user", ["content"] = user }
			},
			["temperature"] = 0.1,
			["max_tokens"] = 900,
			["stream"] = false
		};

		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
		timeout.CancelAfter(TimeSpan.FromSeconds(35));
		try
		{
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, ScrapeRuleAi.BaseUrl + "/chat/completions");
			req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
			req.Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
			using HttpResponseMessage resp = await Http.SendAsync(req, timeout.Token);
			string body = await resp.Content.ReadAsStringAsync(timeout.Token);
			if (!resp.IsSuccessStatusCode)
			{
				int code = (int)resp.StatusCode;
				if (code == 401 || code == 403)
					throw new AiGrabAiException("❌ AI 的 Key 不对或过期了：到 AI 页面重新填一下。");
				if (code == 402)
					throw new AiGrabAiException("❌ AI 的额度用完了，充值后再试。");
				throw new AiGrabAiException("❌ AI 那边没回应，稍等一下再点一次。");
			}
			using JsonDocument doc = JsonDocument.Parse(body);
			JsonElement choices;
			if (!doc.RootElement.TryGetProperty("choices", out choices) || choices.GetArrayLength() == 0)
				throw new AiGrabAiException("❌ AI 没给出能用的结果，稍等一下再点一次。");
			JsonElement msg = choices[0].GetProperty("message");
			JsonElement contentEl;
			if (!msg.TryGetProperty("content", out contentEl))
				throw new AiGrabAiException("❌ AI 没给出能用的结果，稍等一下再点一次。");
			string content = contentEl.GetString() ?? "";
			if (content.Trim().Length == 0)
				throw new AiGrabAiException("❌ AI 没给出能用的结果，稍等一下再点一次。");
			return content;
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			throw new AiGrabAiException("❌ AI 那边有点慢，稍等一下再点一次。");
		}
		catch (HttpRequestException)
		{
			throw new AiGrabAiException("❌ 现在连不上 AI，稍等一下再点一次。");
		}
	}

	// ------------------------------------------------------------------ 小工具

	/// <summary>多行网址 → 干净列表（只认 http/https，去重，最多 <see cref="MaxUrls"/> 个）。</summary>
	private static List<string> ParseUrls(string text)
	{
		List<string> list = new List<string>();
		if (string.IsNullOrWhiteSpace(text)) return list;
		foreach (string raw in text.Replace("\r", "").Split('\n'))
		{
			string line = (raw ?? "").Trim().Trim('"', '\'', '<', '>');
			if (line.Length == 0) continue;
			if (!line.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
				&& !line.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
			{
				if (!line.Contains(".")) continue;
				line = "https://" + line;
			}
			if (list.Contains(line, StringComparer.OrdinalIgnoreCase)) continue;
			list.Add(line);
			if (list.Count >= MaxUrls) break;
		}
		return list;
	}

	private static string Trim(string s, int max)
	{
		if (string.IsNullOrEmpty(s)) return "";
		s = Regex.Replace(s, "\\s+", " ").Trim();
		return s.Length <= max ? s : s.Substring(0, max) + "…";
	}
}
