using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace QFApp.Services;

/// <summary>一条统计值：某来源、某期、取值（一肖=单个生肖；七尾=「0,2,3,5,6,8,9」）。</summary>
public sealed class StatRow
{
	public string Source { get; set; } = "";
	public int Period { get; set; }
	public string Value { get; set; } = "";
}

/// <summary>一条解析失败：来源 / 期号 / 标题 / 地址 / 原因。</summary>
public sealed class StatFail
{
	public string Source { get; set; } = "";
	public int Period { get; set; }
	public string Title { get; set; } = "";
	public string Url { get; set; } = "";
	public string Reason { get; set; } = "";
}

/// <summary>单个来源的抓取结果（含失败清单）。</summary>
public sealed class SourceResult
{
	public string Name { get; set; } = "";
	public string Url { get; set; } = "";
	public string Kind { get; set; } = "";
	/// <summary>true = 列表源（Url 是列表页，详情逐条抓）；false = Url 本身就是内容页。</summary>
	public bool IsListSource { get; set; }
	/// <summary>这个源里出现过的最新期号（用于「框留空=最新」和「这些源里没有 N 期」的说明）。</summary>
	public int LatestPeriod { get; set; }
	/// <summary>抓了几个内容页/条目（列表源 = 详情页数）。</summary>
	public int EntryCount { get; set; }
	/// <summary>页面里是否出现过该类型的标记（七尾/①肖…）；false 表示该源压根不提供这种资料。</summary>
	public bool MarkerSeen { get; set; }
	public List<StatRow> Rows { get; } = new List<StatRow>();
	public List<StatFail> Fails { get; } = new List<StatFail>();
	/// <summary>整个源打不开/规则坏了的致命错误；单条解析失败不算。</summary>
	public string Error { get; set; } = "";
}

/// <summary>多个来源合并后的结果。</summary>
public sealed class MultiStatResult
{
	/// <summary>实际统计的期号（用户填的，或留空时的最新期）。</summary>
	public int Period { get; set; }
	/// <summary>true = 期号框留空，用了各源最新一期。</summary>
	public bool PeriodFromBlank { get; set; }
	/// <summary>期号显示文本，如「343期」「2026年343期」。</summary>
	public string PeriodLabel { get; set; } = "";
	public string Kind { get; set; } = "";
	public List<SourceResult> Sources { get; } = new List<SourceResult>();
	/// <summary>致命错误（全部源都打不开 / 没选来源）。</summary>
	public string Error { get; set; } = "";
	/// <summary>「这些来源里没有第 N 期」的详细说明（不是失败，只是该期还没发布）。</summary>
	public string MissingPeriodNote { get; set; } = "";

	public int RowCount(int period)
	{
		int n = 0;
		foreach (SourceResult s in Sources) n += s.Rows.Count(x => x.Period == period);
		return n;
	}

	public int FailCount(int period)
	{
		int n = 0;
		foreach (SourceResult s in Sources) n += s.Fails.Count(x => x.Period == period);
		return n;
	}
}

/// <summary>
/// 多来源统计（一肖 / 七尾）：按 ScrapeRule 里每条来源规则抓页面，宽进严出地解析，
/// 只保留用户指定期号（留空时用各源最新一期），并把「按源计数 / 失败清单」一起返回。
///
/// 规则怎么驱动：
///   - ListPattern 非空 → 先抓列表页，再逐条抓详情（如 am1x 的 ①肖中特专栏列表）；
///   - ListPattern 为空 → Url 本身就是一个内容页（七尾那批 ar_content / 论坛帖）；
///   - ContentPattern 可选，先切出正文；ItemPattern 用命名组 period/zodiac 或 period/tails；
///   - Marker 用来判断「有标记但没解析出合法值」的失败，避免把标题/导航算成失败。
/// </summary>
public static class SourceScraper
{
	/// <summary>列表源里并发抓详情的上限（用户要求 6~8）。</summary>
	private const int MaxDetailParallel = 8;
	/// <summary>来源之间的并发数：某个站点被墙/超时不会拖住别的源。</summary>
	private const int MaxSourceParallel = 3;
	private const string ZodiacChars = "鼠牛虎兔龙蛇马羊猴鸡狗猪";
	private static readonly Regex PeriodRe = new Regex(@"(?<!\d)(\d{1,4})\s*期", RegexOptions.Compiled);

	private static readonly HttpClient Http = CreateClient();

	private static HttpClient CreateClient()
	{
		HttpClient c = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
		try
		{
			c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
				"Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1");
			c.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9");
			c.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml");
		}
		catch
		{
		}
		return c;
	}

	/// <summary>所有可用于多源统计的规则（Kind 非空）。</summary>
	public static List<ScrapeRule> AllRules()
	{
		try
		{
			return ScrapeRule.Load().Where(r => r != null && !string.IsNullOrEmpty(r.Kind)).ToList();
		}
		catch
		{
			return ScrapeRule.Builtin().Where(r => r != null && !string.IsNullOrEmpty(r.Kind)).ToList();
		}
	}

	public static List<ScrapeRule> RulesOf(string kind)
	{
		return AllRules().Where(r => r.Kind == kind).ToList();
	}

	/// <summary>抓取并合并。period &lt;= 0 表示「各源最新一期」。</summary>
	public static async Task<MultiStatResult> FetchAsync(IList<ScrapeRule> rules, int period,
		IProgress<string> progress, CancellationToken ct)
	{
		MultiStatResult result = new MultiStatResult { Kind = rules != null && rules.Count > 0 ? rules[0].Kind : "" };
		if (rules == null || rules.Count == 0)
		{
			result.Error = "没有选择任何来源。";
			return result;
		}

		// 来源之间并发 MaxSourceParallel 个：某个站点被墙/超时不会拖住别的源
		SourceResult[] slots = new SourceResult[rules.Count];
		SemaphoreSlim gate = new SemaphoreSlim(MaxSourceParallel);
		List<Task> tasks = new List<Task>(rules.Count);
		for (int i = 0; i < rules.Count; i++)
		{
			int idx = i;
			ScrapeRule rule = rules[i];
			tasks.Add(Task.Run(async delegate
			{
				await gate.WaitAsync(ct);
				try
				{
					// 进度卡的暂停/中断：暂停在这里原地等，中断抛 OperationCanceledException
					XyProgress.Checkpoint();
					progress?.Report("来源 " + (idx + 1) + "/" + rules.Count + "：" + rule.Name);
					slots[idx] = await ScrapeSourceAsync(rule, progress, ct);
				}
				finally
				{
					gate.Release();
				}
			}, ct));
		}
		try
		{
			await Task.WhenAll(tasks);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		foreach (SourceResult s in slots)
		{
			if (s != null) result.Sources.Add(s);
		}

		int latest = 0;
		foreach (SourceResult s in result.Sources)
		{
			if (s.LatestPeriod > latest) latest = s.LatestPeriod;
			foreach (StatRow r in s.Rows) if (r.Period > latest) latest = r.Period;
			foreach (StatFail f in s.Fails) if (f.Period > latest) latest = f.Period;
		}

		int chosen = period > 0 ? period : latest;
		result.Period = chosen;
		result.PeriodFromBlank = period <= 0;
		result.PeriodLabel = chosen > 0 ? chosen + "期" : "";
		if (chosen <= 0)
		{
			result.Error = "所有来源都没有解析出期号，没法确定统计哪一期。";
			return result;
		}

		int rows = 0;
		foreach (SourceResult s in result.Sources)
		{
			s.Rows.RemoveAll(x => x.Period != chosen);
			s.Fails.RemoveAll(x => x.Period != chosen);
			rows += s.Rows.Count;
		}

		if (rows == 0)
		{
			int fails = result.FailCount(chosen);
			if (fails > 0) return result;   // 有该期内容但全解析失败 → 页面只报失败条数

			// 所有源都打不开 → 算抓取失败；只是「这一期还没发布」→ 归到「没有第 N 期」，不算失败
			bool allBroken = result.Sources.Count > 0
				&& result.Sources.All(s => !string.IsNullOrEmpty(s.Error));
			System.Text.StringBuilder sb = new System.Text.StringBuilder();
			if (allBroken) sb.Append("所有来源都打不开：");
			else sb.Append("这些来源里没有第 ").Append(chosen).Append(" 期。");
			foreach (SourceResult s in result.Sources)
			{
				if (!string.IsNullOrEmpty(s.Error))
				{
					sb.Append("\n· ").Append(s.Name).Append("：").Append(s.Error).Append("（").Append(s.Url).Append("）");
					continue;
				}
				if (s.LatestPeriod > 0)
					sb.Append("\n· ").Append(s.Name).Append("：最新只有第 ").Append(s.LatestPeriod).Append(" 期");
				else
					sb.Append("\n· ").Append(s.Name).Append("：没有解析到期号");
			}
			if (allBroken) result.Error = sb.ToString();
			else result.MissingPeriodNote = sb.ToString();
		}
		return result;
	}

	// ---------------- 单个来源 ----------------

	private static async Task<SourceResult> ScrapeSourceAsync(ScrapeRule rule, IProgress<string> progress, CancellationToken ct)
	{
		SourceResult sr = new SourceResult
		{
			Name = string.IsNullOrEmpty(rule.SourceName) ? rule.Name : rule.SourceName,
			Url = rule.Url ?? "",
			Kind = rule.Kind ?? "",
			IsListSource = !string.IsNullOrEmpty(rule.ListPattern)
		};
		try
		{
			if (!string.IsNullOrEmpty(rule.ListPattern))
			{
				await ScrapeListAsync(rule, sr, progress, ct);
			}
			else
			{
				progress?.Report("  " + sr.Name + "：抓内容页…");
				string html = await GetAsync(rule.Url, ct, "内容页");
				ParsePage(rule, sr, html, rule.Url, sr.Name);
				sr.EntryCount = 1;
			}
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex)
		{
			sr.Error = "打不开/抓取异常：" + Describe(ex);
		}
		sr.LatestPeriod = MaxPeriod(sr);
		return sr;
	}

	private sealed class ListItem
	{
		public string Url = "";
		public string Title = "";
		public int Period;
	}

	private static async Task ScrapeListAsync(ScrapeRule rule, SourceResult sr, IProgress<string> progress, CancellationToken ct)
	{
		string listHtml = await GetAsync(rule.Url, ct, "列表页");
		Regex listRe = BuildRegex(rule.ListPattern, null);
		if (listRe == null)
		{
			sr.Error = "列表页正则无效（ListPattern）";
			return;
		}
		List<ListItem> items = new List<ListItem>();
		foreach (Match m in listRe.Matches(listHtml ?? ""))
		{
			string href = m.Groups.Count > 1 ? m.Groups[1].Value : "";
			if (string.IsNullOrEmpty(href)) continue;
			string full = href;
			try { full = new Uri(new Uri(rule.Url), WebUtility.HtmlDecode(href)).ToString(); }
			catch { }
			string title = m.Groups.Count > 2 ? CleanText(m.Groups[2].Value) : "";
			int period = 0;
			Match pm = PeriodRe.Match(title);
			if (pm.Success) int.TryParse(pm.Groups[1].Value, out period);
			items.Add(new ListItem { Url = full, Title = title, Period = period });
		}
		if (items.Count == 0)
		{
			sr.Error = "列表页里没找到条目（ListPattern 可能过期）";
			return;
		}

		progress?.Report("  " + sr.Name + "：列表 " + items.Count + " 条，开始抓详情…");
		List<StatRow>[] slots = new List<StatRow>[items.Count];
		List<StatFail>[] fails = new List<StatFail>[items.Count];
		int done = 0;
		SemaphoreSlim gate = new SemaphoreSlim(MaxDetailParallel);
		List<Task> tasks = new List<Task>(items.Count);
		for (int i = 0; i < items.Count; i++)
		{
			int idx = i;
			ListItem it = items[i];
			tasks.Add(Task.Run(async delegate
			{
				await gate.WaitAsync(ct);
				try
				{
					string name = NameFromTitle(it.Title, rule);
					SourceResult one = new SourceResult { Name = name, Kind = rule.Kind, Url = it.Url };
					string html;
					try
					{
						html = await GetAsync(it.Url, ct, "详情页");
					}
					catch (OperationCanceledException)
					{
						throw;
					}
					catch (Exception ex)
					{
						fails[idx] = new List<StatFail>
						{
							new StatFail
							{
								Source = name,
								Period = it.Period,
								Title = it.Title,
								Url = it.Url,
								Reason = "网络失败：" + Describe(ex)
							}
						};
						return;
					}
					ParsePage(rule, one, html, it.Url, name);
					if (one.Rows.Count > 0) slots[idx] = one.Rows;
					if (one.Fails.Count > 0) fails[idx] = one.Fails;
					if (one.MarkerSeen) sr.MarkerSeen = true;
				}
				finally
				{
					gate.Release();
					int n = Interlocked.Increment(ref done);
					progress?.Report("  " + sr.Name + " 已抓 " + n + "/" + items.Count);
				}
			}, ct));
		}
		try
		{
			await Task.WhenAll(tasks);
		}
		catch (OperationCanceledException)
		{
			throw;
		}

		HashSet<string> seen = new HashSet<string>();
		for (int i = 0; i < slots.Length; i++)
		{
			if (slots[i] != null)
			{
				foreach (StatRow r in slots[i])
				{
					string key = r.Source + "|" + r.Period;
					if (seen.Add(key)) sr.Rows.Add(r);
				}
			}
			if (fails[i] != null) sr.Fails.AddRange(fails[i]);
		}
		sr.EntryCount = items.Count;
	}

	// ---------------- 页面解析 ----------------

	private static void ParsePage(ScrapeRule rule, SourceResult sr, string html, string url, string sourceName)
	{
		string content = html ?? "";
		if (!string.IsNullOrEmpty(rule.ContentPattern))
		{
			Regex cr = BuildRegex(rule.ContentPattern, RegexOptions.Singleline);
			if (cr != null)
			{
				// 有的页面同 class 的 div 出现多次（第一个是页头 logo），取正文最长的那块
				string best = "";
				foreach (Match cm in cr.Matches(content))
				{
					if (cm.Groups.Count > 1 && cm.Groups[1].Value.Length > best.Length) best = cm.Groups[1].Value;
				}
				if (best.Trim().Length > 0) content = best;
			}
		}

		Regex itemRe = BuildRegex(rule.ItemPattern, null);
		if (itemRe == null) return;

		bool tail = rule.Kind == "七尾";
		string marker = rule.Marker;
		if (string.IsNullOrEmpty(marker)) marker = tail ? "七尾" : "①肖";
		string[] markers = marker.Split('|');

		string text = ToText(content);
		HashSet<int> markerPeriods = new HashSet<int>();
		HashSet<int> resolvedPeriods = new HashSet<int>();
		HashSet<string> failKeys = new HashSet<string>();
		int lastPeriod = 0;

		foreach (string raw in text.Split('\n'))
		{
			string line = (raw ?? "").Trim();
			if (line.Length == 0) continue;

			int own = 0;
			Match pm = PeriodRe.Match(line);
			if (pm.Success && int.TryParse(pm.Groups[1].Value, out int pp) && pp > 0) own = pp;
			if (own > 0) lastPeriod = own;
			int eff = own > 0 ? own : lastPeriod;

			bool hasMarker = false;
			foreach (string mk in markers)
			{
				if (mk.Length > 0 && line.Contains(mk)) { hasMarker = true; break; }
			}
			if (hasMarker && eff > 0)
			{
				markerPeriods.Add(eff);
				sr.MarkerSeen = true;
			}

			Match m = itemRe.Match(line);
			if (!m.Success) continue;

			int period = eff;
			Group pg = m.Groups["period"];
			if (pg != null && pg.Success && int.TryParse(pg.Value, out int gp) && gp > 0) period = gp;
			if (period <= 0) continue;

			Group vg = m.Groups[tail ? "tails" : "zodiac"];
			string rawValue = vg != null && vg.Success ? vg.Value : "";
			string value = "";
			string reason = "";
			if (tail)
			{
				value = NormalizeTails(rawValue, out reason);
				if (value.Length == 0 && reason.Length == 0) continue;   // 不是尾数行（例如标题）
			}
			else
			{
				value = NormalizeZodiac(rawValue);
				if (value.Length == 0) reason = "「" + marker + "」后面没有合法生肖（读到：" + Shorten(rawValue) + "）";
			}

			if (value.Length > 0)
			{
				if (!resolvedPeriods.Contains(period) && !sr.Rows.Any(x => x.Source == sourceName && x.Period == period))
				{
					sr.Rows.Add(new StatRow { Source = sourceName, Period = period, Value = value });
					resolvedPeriods.Add(period);
				}
			}
			else
			{
				string key = sourceName + "|" + period + "|" + reason;
				if (failKeys.Add(key))
				{
					sr.Fails.Add(new StatFail
					{
						Source = sourceName,
						Period = period,
						Title = sourceName + " 第 " + period + " 期",
						Url = url,
						Reason = reason
					});
				}
			}
		}

		// 有标记、但既没有合法值也没有记失败（例如标记后面没有括号/数字）→ 也算解析失败，不静默
		foreach (int p in markerPeriods)
		{
			if (resolvedPeriods.Contains(p)) continue;
			if (sr.Fails.Any(x => x.Source == sourceName && x.Period == p)) continue;
			string reason = tail
				? "有「" + marker + "」标记，但没解析出正好 7 个尾数"
				: "有「" + marker + "」标记，但没解析出合法生肖";
			sr.Fails.Add(new StatFail
			{
				Source = sourceName,
				Period = p,
				Title = sourceName + " 第 " + p + " 期",
				Url = url,
				Reason = reason
			});
		}
	}

	private static string NormalizeZodiac(string raw)
	{
		if (string.IsNullOrEmpty(raw)) return "";
		string zs = new string(raw.Where(c => ZodiacChars.IndexOf(c) >= 0).Distinct().ToArray());
		return zs.Length == 1 ? zs : "";
	}

	/// <summary>七尾：宽进（0-9 任意分隔、全角数字都认）严出（必须正好 7 个不同尾数）。</summary>
	private static string NormalizeTails(string raw, out string reason)
	{
		reason = "";
		if (string.IsNullOrEmpty(raw)) return "";
		List<int> digits = new List<int>();
		foreach (char c in raw)
		{
			int d = -1;
			if (c >= '0' && c <= '9') d = c - '0';
			else if (c >= '０' && c <= '９') d = c - '０';
			if (d < 0) continue;
			if (!digits.Contains(d)) digits.Add(d);
		}
		if (digits.Count == 0) return "";          // 这行没有尾数（例如标题），不算失败
		if (digits.Count != 7)
		{
			reason = "七尾个数=" + digits.Count + "（要正好 7 个不同尾数）：" + Shorten(raw);
			return "";
		}
		digits.Sort();
		return string.Join(",", digits);
	}

	// ---------------- 工具 ----------------

	private static Regex BuildRegex(string pattern, RegexOptions? extra)
	{
		if (string.IsNullOrEmpty(pattern)) return null;
		try
		{
			return new Regex(pattern, RegexOptions.IgnoreCase | (extra ?? RegexOptions.None));
		}
		catch
		{
			return null;
		}
	}

	private static int MaxPeriod(SourceResult s)
	{
		int max = 0;
		foreach (StatRow r in s.Rows) if (r.Period > max) max = r.Period;
		foreach (StatFail f in s.Fails) if (f.Period > max) max = f.Period;
		return max;
	}

	private static string NameFromTitle(string title, ScrapeRule rule)
	{
		try
		{
			Match m = Regex.Match(title ?? "", @"[【〖\[](?<s>[^】〗\]]{1,16})[】〗\]]");
			if (m.Success) return m.Groups["s"].Value.Trim();
			Match m2 = Regex.Match(title ?? "", @"《(?<s>[^》]{1,16})》");
			if (m2.Success) return m2.Groups["s"].Value.Trim();
		}
		catch
		{
		}
		return string.IsNullOrEmpty(rule.SourceName) ? rule.Name : rule.SourceName;
	}

	private static async Task<string> GetAsync(string url, CancellationToken ct, string what)
	{
		// 每次请求前过一个「暂停/中断」检查点（多源抓取的暂停就是停在这里，继续后接着抓）
		XyProgress.Checkpoint();
		if (string.IsNullOrEmpty(url)) throw new Exception("地址为空");
		Exception last = null;
		for (int attempt = 0; attempt < 2; attempt++)
		{
			if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
			try
			{
				using HttpResponseMessage resp = await Http.GetAsync(url, ct);
				if (resp.IsSuccessStatusCode)
				{
					byte[] raw = await resp.Content.ReadAsByteArrayAsync(ct);
					return XyFanText.DecodeText(raw);
				}
				last = new Exception("HTTP " + (int)resp.StatusCode + " " + (resp.ReasonPhrase ?? ""));
				if ((int)resp.StatusCode < 500) break;
			}
			catch (OperationCanceledException oce)
			{
				if (ct.IsCancellationRequested) throw;
				// HttpClient 的 25 秒超时也是 OperationCanceledException，这里当成超时重试
				last = new TimeoutException("请求超时（" + Http.Timeout.TotalSeconds.ToString("0") + " 秒）", oce);
			}
			catch (Exception ex)
			{
				last = ex;
			}
			await Task.Delay(700, ct);
		}
		throw new Exception((what ?? "页面") + " 打不开：" + Describe(last));
	}

	private static string Describe(Exception ex)
	{
		if (ex == null) return "未知错误";
		string msg = ex.Message ?? "";
		if (msg.Length > 220) msg = msg.Substring(0, 220) + "…";
		return ex.GetType().Name + "：" + msg;
	}

	private static string Shorten(string s)
	{
		if (string.IsNullOrEmpty(s)) return "";
		s = Regex.Replace(s, @"\s+", " ").Trim();
		return s.Length > 60 ? s.Substring(0, 60) + "…" : s;
	}

	private static string ToText(string html)
	{
		string t = Regex.Replace(html ?? "", "(?is)<(script|style).*?</\\1>", " ");
		t = Regex.Replace(t, "(?i)<br\\s*/?>", "\n");
		t = Regex.Replace(t, "(?i)</p\\s*>", "\n");
		t = Regex.Replace(t, "(?i)</div\\s*>", "\n");
		t = Regex.Replace(t, "(?i)</tr\\s*>", "\n");
		t = Regex.Replace(t, "(?i)</t[dh]\\s*>", " ");
		t = Regex.Replace(t, "<[^>]+>", " ");
		t = WebUtility.HtmlDecode(t);
		t = Regex.Replace(t, "[ \\t\\u3000]+", " ");
		return t;
	}

	private static string CleanText(string html)
	{
		string t = Regex.Replace(html ?? "", "<[^>]+>", " ");
		t = WebUtility.HtmlDecode(t);
		t = Regex.Replace(t, "[\\s\\u3000]+", " ");
		return t.Trim();
	}
}

/// <summary>
/// 多源统计结果的文字排版（结果区只保留：期号/类型/总条数/失败条数 + 统计 + 一行来源汇总），
/// 不逐条列来源明细；没有数据的源只在汇总行里点名，真正的解析失败最多点 3 个名字。
/// </summary>
public static class SourceStatsFormat
{
	private const string Zodiac = "鼠牛虎兔龙蛇马羊猴鸡狗猪";

	public static string Build(MultiStatResult r)
	{
		if (r == null) return "";
		int period = r.Period;
		List<StatRow> rows = new List<StatRow>();
		foreach (SourceResult s in r.Sources) rows.AddRange(s.Rows.Where(x => x.Period == period));
		int total = rows.Count;
		int failCount = r.FailCount(period);

		List<string> lines = new List<string>();
		lines.Add("📊 " + r.PeriodLabel + " " + r.Kind + "统计｜共 " + total + " 条｜失败 " + failCount + " 条");
		if (r.PeriodFromBlank) lines.Add("说明：期号留空 → 用了最新 " + period + " 期");

		int check = 0;
		if (r.Kind == "七尾")
		{
			Dictionary<int, int> tc = new Dictionary<int, int>();
			for (int i = 0; i < 10; i++) tc[i] = 0;
			foreach (StatRow row in rows)
			{
				foreach (string part in (row.Value ?? "").Split(','))
				{
					if (!int.TryParse(part, out int t) || !tc.ContainsKey(t)) continue;
					tc[t]++;
					check++;
				}
			}
			lines.Add("校验 " + total + "×7=" + (total * 7) + " 实际 " + check + " " + (check == total * 7 ? "✅" : "⚠️"));
			foreach (var g in tc.GroupBy(x => x.Value).OrderByDescending(g2 => g2.Key))
			{
				List<int> ts = g.Select(x => x.Key).OrderBy(x => x).ToList();
				lines.Add("〖" + g.Key + "次〗:" + string.Join(",", ts.Select(t => t + "尾")) + ",(" + ts.Count + "码)");
			}
		}
		else
		{
			Dictionary<string, int> zc = new Dictionary<string, int>();
			foreach (char c in Zodiac) zc[c.ToString()] = 0;
			foreach (StatRow row in rows)
			{
				if (string.IsNullOrEmpty(row.Value) || row.Value.Length != 1) continue;
				if (!zc.ContainsKey(row.Value)) continue;
				zc[row.Value]++;
				check++;
			}
			lines.Add("校验 " + total + "×1=" + total + " 实际 " + check + " " + (check == total ? "✅" : "⚠️"));
			foreach (var g in zc.GroupBy(x => x.Value).OrderByDescending(g2 => g2.Key))
			{
				List<string> zs = g.Select(x => x.Key).OrderBy(z => Zodiac.IndexOf(z[0])).ToList();
				lines.Add("〖" + g.Key + "次〗:" + string.Join(",", zs) + ",(" + zs.Count + "码)");
			}
		}

		// 一行来源汇总：有数据 / 没有这一期 / 打不开（只在这行点名，不再逐条列明细）
		int ok = r.Sources.Count(s => s.Rows.Any(x => x.Period == period));
		List<SourceResult> noData = r.Sources.Where(s => !s.Rows.Any(x => x.Period == period)
			&& !s.Fails.Any(f => f.Period == period)
			&& string.IsNullOrEmpty(s.Error)).ToList();
		List<SourceResult> broken = r.Sources.Where(s => !string.IsNullOrEmpty(s.Error)).ToList();
		List<string> parts = new List<string> { ok + " 个有数据" };
		if (noData.Count > 0)
			parts.Add(noData.Count + " 个没有第 " + period + " 期（" + JoinNames(noData.Select(x => ShortName(x.Name))) + "）");
		if (broken.Count > 0)
			parts.Add(broken.Count + " 个打不开（" + JoinNames(broken.Select(x => ShortName(x.Name))) + "）");
		lines.Add((r.Kind == "七尾" ? "尾数源" : "生肖源") + " " + r.Sources.Count + " 个：" + string.Join("，", parts));

		// 真正解析失败（页面有内容但认不出）才点名字，最多 3 个
		List<StatFail> fails = new List<StatFail>();
		foreach (SourceResult s in r.Sources) fails.AddRange(s.Fails.Where(f => f.Period == period));
		if (fails.Count > 0)
		{
			List<string> names = fails.Select(f => ShortName(f.Source)).Distinct().Take(3).ToList();
			string more = fails.Select(f => f.Source).Distinct().Count() > names.Count ? " 等" : "";
			lines.Add("解析失败 " + fails.Count + " 个：" + string.Join("、", names) + more);
		}
		return string.Join("\n", lines);
	}

	private static string ShortName(string name)
	{
		string n = name ?? "";
		foreach (string p in new[] { "七尾（", "一肖（" })
		{
			if (n.StartsWith(p, StringComparison.Ordinal)) n = n.Substring(p.Length);
		}
		if (n.EndsWith("）", StringComparison.Ordinal)) n = n.Substring(0, n.Length - 1);
		else if (n.EndsWith(")", StringComparison.Ordinal)) n = n.Substring(0, n.Length - 1);
		return n.Trim();
	}

	private static string JoinNames(IEnumerable<string> names)
	{
		List<string> list = names.Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
		if (list.Count == 0) return "";
		if (list.Count <= 5) return string.Join("、", list);
		return string.Join("、", list.Take(5)) + " 等 " + list.Count + " 个";
	}
}
