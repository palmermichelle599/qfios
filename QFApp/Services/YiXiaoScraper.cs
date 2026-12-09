using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace QFApp.Services;

/// <summary>一条「①肖中特」结果：专栏名 → 一肖。</summary>
public sealed class YiXiaoRow
{
	public string Source { get; set; } = "";
	public string Period { get; set; } = "";
	public string Zodiac { get; set; } = "";
}

/// <summary>抓不到一肖的条目（标题 / 地址 / 原因），用于页面显示「N 条解析失败」。</summary>
public sealed class YiXiaoFail
{
	public string Title { get; set; } = "";
	public string Url { get; set; } = "";
	public string Reason { get; set; } = "";
}

/// <summary>一肖抓取的完整结果：成功条目 + 失败条目 + 过程说明。</summary>
public sealed class YiXiaoResult
{
	public string ListUrl { get; set; } = "";
	/// <summary>列表页上出现的最新期号（0 = 认不出来）。</summary>
	public int ListLatestPeriod { get; set; }
	/// <summary>实际统计的期号（用户指定，或列表页最新）。</summary>
	public int Period { get; set; }
	/// <summary>列表页里 ①肖中特 条目总数（含其它期号）。</summary>
	public int ListItemCount { get; set; }
	/// <summary>与目标期匹配的条目数（真正去抓详情的数量）。</summary>
	public int TargetItemCount { get; set; }
	public List<YiXiaoRow> Rows { get; } = new List<YiXiaoRow>();
	public List<YiXiaoFail> Fails { get; } = new List<YiXiaoFail>();
	/// <summary>致命错误（列表页打不开 / 没有 ①肖条目）；非空表示整次抓取失败。</summary>
	public string Error { get; set; } = "";
	/// <summary>需要提醒用户的说明（例如列表页只有最新期、已回退到全部专栏里找指定期）。</summary>
	public string Note { get; set; } = "";

	public int OkCount => Rows.Count;
	public int FailCount => Fails.Count;
}

/// <summary>
/// 「一肖」抓取：澳门资料站（am1x）列表页 → 该期全部「①肖中特」条目 → 并发抓详情取一肖。
/// 列表地址/列表正则来自 ScrapeRule 里的「一肖」规则（不写死在页面里）；
/// 详情页的一肖有多种写法（『专栏①肖』【兔】 / 【专栏】①肖【兔】 / 《专栏》①肖 【兔】），
/// 按「期号行 → ①肖/一肖 标记后的生肖」统一解析，取不到就计入失败，不静默。
/// </summary>
public static class YiXiaoScraper
{
	/// <summary>并发抓详情的上限（用户要求 6~8）。</summary>
	private const int MaxParallel = 8;
	private const string ZodiacChars = "鼠牛虎兔龙蛇马羊猴鸡狗猪";

	/// <summary>列表页链接的正则（规则里没填时用这一条兜底；规则里填了就用规则的）。</summary>
	private const string DefaultListPattern = @"href=[""']([^""']*?/am1xinfo/id/\d+\.html)[""'][^>]*>([^<]{0,160})</a>";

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

	/// <summary>「一肖」抓取规则（把列表地址放在规则里，页面只用这里取，不写死）。</summary>
	public static ScrapeRule Rule
	{
		get
		{
			ScrapeRule r = ScrapeRule.Find("一肖");
			if (r == null)
			{
				r = ScrapeRule.Builtin().FirstOrDefault(x => (x.Name ?? "").Contains("一肖"));
			}
			return r;
		}
	}

	/// <summary>列表页地址（规则里的 Url）；规则缺失时为空串。</summary>
	public static string SourceUrl
	{
		get
		{
			try
			{
				ScrapeRule r = Rule;
				return r != null ? (r.Url ?? "") : "";
			}
			catch
			{
				return "";
			}
		}
	}

	/// <summary>
	/// 抓一期的全部 ①肖中特（period &lt;= 0 表示「列表页最新这一期」）。
	/// 只返回成功条目；失败条目请用 FetchDetailedAsync。
	/// </summary>
	public static async Task<List<YiXiaoRow>> FetchAsync(int period, IProgress<string> progress)
	{
		YiXiaoResult r = await FetchDetailedAsync(period, progress, CancellationToken.None);
		return r.Rows;
	}

	/// <summary>抓全部细节（含失败清单 / 过程说明），页面用这个。</summary>
	public static async Task<YiXiaoResult> FetchDetailedAsync(int period, IProgress<string> progress, CancellationToken ct)
	{
		YiXiaoResult result = new YiXiaoResult();
		ScrapeRule rule = Rule;
		if (rule == null || string.IsNullOrEmpty(rule.Url))
		{
			result.Error = "找不到「一肖」抓取规则：scrape_rules.json 与内置规则里都没有带 Url 的一肖规则。";
			return result;
		}
		string listUrl = rule.Url.Trim();
		result.ListUrl = listUrl;
		progress?.Report("一肖：正在抓列表页…");

		// ---------- 1. 列表页 ----------
		string listHtml;
		try
		{
			listHtml = await GetAsync(listUrl, ct, "列表页");
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex)
		{
			result.Error = "抓列表页失败\n地址：" + listUrl + "\n原因：" + Describe(ex);
			return result;
		}

		List<ListItem> items = ParseList(listHtml, listUrl, rule);
		result.ListItemCount = items.Count;
		if (items.Count == 0)
		{
			result.Error = "列表页没有解析到「①肖中特」条目\n地址：" + listUrl
				+ "\n（可能源站改版，或列表页暂时是空的；本次没有去抓详情）";
			return result;
		}

		int latest = items.Max(x => x.Period);
		result.ListLatestPeriod = latest;
		int target = period > 0 ? period : latest;
		result.Period = target;
		if (target <= 0)
		{
			result.Error = "列表页条目里认不出期号（标题格式可能变了），没法确定要抓哪一期。\n地址：" + listUrl;
			return result;
		}

		List<ListItem> selected = items.Where(x => x.Period == target).ToList();
		if (selected.Count == 0)
		{
			// 列表页只挂最新一期；用户填了别的期，就到全部 ①肖专栏的详情里找那一期（有就取，没有就算失败）
			result.Note = "列表页当前只有第 " + latest + " 期，已改为在全部 " + items.Count + " 个①肖专栏的详情里找第 " + target + " 期。";
			selected = items.ToList();
		}
		result.TargetItemCount = selected.Count;
		progress?.Report("列表页：第 " + target + " 期，①肖中特 " + selected.Count + " 条，开始抓详情…");

		// ---------- 2. 并发抓详情 ----------
		YiXiaoRow[] slots = new YiXiaoRow[selected.Count];
		YiXiaoFail[] fails = new YiXiaoFail[selected.Count];
		int done = 0;
		SemaphoreSlim gate = new SemaphoreSlim(MaxParallel);
		List<Task> tasks = new List<Task>(selected.Count);
		for (int i = 0; i < selected.Count; i++)
		{
			int idx = i;
			ListItem it = selected[i];
			tasks.Add(Task.Run(async delegate
			{
				await gate.WaitAsync(ct);
				try
				{
					string body;
					try
					{
						body = await GetAsync(it.Url, ct, "详情页");
					}
					catch (OperationCanceledException)
					{
						throw;
					}
					catch (Exception ex)
					{
						fails[idx] = new YiXiaoFail
						{
							Title = it.Title,
							Url = it.Url,
							Reason = "网络失败：" + Describe(ex)
						};
						return;
					}

					string text = ToText(body);
					string zodiac;
					string why;
					if (!TryParseZodiac(text, target, out zodiac, out why))
					{
						fails[idx] = new YiXiaoFail { Title = it.Title, Url = it.Url, Reason = why };
						return;
					}
					string source = it.Source;
					if (string.IsNullOrEmpty(source)) source = SourceFromBody(text, target);
					if (string.IsNullOrEmpty(source)) source = "未署名";
					slots[idx] = new YiXiaoRow
					{
						Source = source,
						Period = target + "期",
						Zodiac = zodiac
					};
				}
				finally
				{
					gate.Release();
					int n = Interlocked.Increment(ref done);
					progress?.Report("已抓 " + n + "/" + selected.Count);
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
				if (!seen.Add(slots[i].Source)) continue;
				result.Rows.Add(slots[i]);
			}
			else if (fails[i] != null)
			{
				result.Fails.Add(fails[i]);
			}
			else
			{
				result.Fails.Add(new YiXiaoFail { Title = selected[i].Title, Url = selected[i].Url, Reason = "未知原因：没有拿到解析结果" });
			}
		}
		return result;
	}

	private sealed class ListItem
	{
		public int Period;
		public string Source = "";
		public string Title = "";
		public string Url = "";
	}

	/// <summary>列表页 → 该页所有 ①肖中特 条目（排除 ②肖中特）。</summary>
	private static List<ListItem> ParseList(string html, string listUrl, ScrapeRule rule)
	{
		List<ListItem> list = new List<ListItem>();
		if (string.IsNullOrEmpty(html)) return list;
		string pat = (rule != null && !string.IsNullOrEmpty(rule.ListPattern)) ? rule.ListPattern : DefaultListPattern;
		Regex re;
		try
		{
			re = new Regex(pat, RegexOptions.IgnoreCase | RegexOptions.Singleline);
		}
		catch
		{
			re = new Regex(DefaultListPattern, RegexOptions.IgnoreCase | RegexOptions.Singleline);
		}

		Uri baseUri;
		try { baseUri = new Uri(listUrl); }
		catch { baseUri = null; }

		foreach (Match m in re.Matches(html))
		{
			string href = m.Groups.Count > 1 ? m.Groups[1].Value : "";
			if (href.Length == 0) continue;
			string title = m.Groups.Count > 2 ? CleanText(m.Groups[2].Value) : "";
			if (title.Length == 0) continue;
			// 只要 ①肖；②肖中特 那批一律不进
			if (!(title.Contains("①肖") || title.Contains("一肖"))) continue;
			if (title.Contains("②肖") || title.Contains("二肖")) continue;

			string url = href;
			if (baseUri != null)
			{
				try { url = new Uri(baseUri, WebUtility.HtmlDecode(href)).ToString(); }
				catch { }
			}
			int period = 0;
			Match pm = Regex.Match(title, @"(\d{1,4})\s*期");
			if (pm.Success) int.TryParse(pm.Groups[1].Value, out period);
			string source = "";
			Match nm = Regex.Match(title, @"[【〖\[](?<s>[^】〗\]]{1,16})[】〗\]]");
			if (nm.Success) source = nm.Groups["s"].Value.Trim();
			if (source.Length == 0)
			{
				Match nm2 = Regex.Match(title, @"(《)(?<s>[^》]{1,16})》");
				if (nm2.Success) source = nm2.Groups["s"].Value.Trim();
			}
			list.Add(new ListItem { Period = period, Source = source, Title = title, Url = url });
		}
		return list;
	}

	/// <summary>
	/// 从详情正文里取指定期的一肖。返回 false 时 why 说明为什么没取到。
	/// 支持：343期:『专栏①肖』【兔】 / 343期:【专栏】①肖【兔】 / 343期:《专栏》①肖 【兔】 / ①肖：兔
	/// </summary>
	private static bool TryParseZodiac(string text, int period, out string zodiac, out string why)
	{
		zodiac = "";
		why = "";
		if (string.IsNullOrEmpty(text))
		{
			why = "详情页是空的（没有正文）";
			return false;
		}
		bool sawSamePeriod = false;
		foreach (string raw in text.Split('\n'))
		{
			string line = (raw ?? "").Trim();
			if (line.Length == 0) continue;
			int marker = MarkerIndex(line);
			if (marker < 0) continue;
			Match pm = Regex.Match(line, @"(\d{1,4})\s*期");
			if (!pm.Success) continue;
			int linePeriod;
			if (!int.TryParse(pm.Groups[1].Value, out linePeriod)) continue;
			if (linePeriod != period) continue;
			sawSamePeriod = true;
			string z = ZodiacAfterMarker(line, marker);
			if (z.Length > 0)
			{
				zodiac = z;
				return true;
			}
		}
		why = sawSamePeriod
			? "正文第 " + period + " 期那行有「①肖」，但后面认不出生肖"
			: "正文里没有第 " + period + " 期的「①肖」（该期可能还没发布/已被删）";
		return false;
	}

	/// <summary>行内「①肖」/「一肖」标记位置（没有返回 -1）。</summary>
	private static int MarkerIndex(string line)
	{
		int a = line.IndexOf("①肖", StringComparison.Ordinal);
		int b = line.IndexOf("一肖", StringComparison.Ordinal);
		if (a < 0) return b;
		if (b < 0) return a;
		return Math.Min(a, b);
	}

	/// <summary>取标记后面的生肖：优先【兔】/〖兔〗/[兔]/（兔），否则取标记后 6 个字内第一个生肖。</summary>
	private static string ZodiacAfterMarker(string line, int marker)
	{
		string suffix = line.Substring(marker + 2);
		Match m = Regex.Match(suffix, @"^[\s:：』】》\]）)]*[【〖\[（(]\s*([" + ZodiacChars + @"])");
		if (m.Success) return m.Groups[1].Value;
		Match m2 = Regex.Match(suffix, @"^[^" + ZodiacChars + @"]{0,6}([" + ZodiacChars + @"])");
		if (m2.Success) return m2.Groups[1].Value;
		Match m3 = Regex.Match(suffix, @"[" + ZodiacChars + @"]");
		if (m3.Success) return m3.Value;
		return "";
	}

	/// <summary>正文里的专栏名（列表标题没解析出来时兜底）。</summary>
	private static string SourceFromBody(string text, int period)
	{
		foreach (string raw in text.Split('\n'))
		{
			string line = (raw ?? "").Trim();
			if (line.Length == 0 || MarkerIndex(line) < 0) continue;
			Match pm = Regex.Match(line, @"(\d{1,4})\s*期");
			if (!pm.Success || !int.TryParse(pm.Groups[1].Value, out int p) || p != period) continue;
			Match a = Regex.Match(line, @"『([^』]{1,16}?)[①一]肖』");
			if (a.Success) return a.Groups[1].Value.Trim();
			Match b = Regex.Match(line, @"[【〖\[](?<s>[^】〗\]]{1,16})[】〗\]]\s*[①一]肖");
			if (b.Success) return b.Groups["s"].Value.Trim();
			Match c = Regex.Match(line, @"《(?<s>[^》]{1,16})》\s*[①一]肖");
			if (c.Success) return c.Groups["s"].Value.Trim();
		}
		return "";
	}

	// ---------- 网络 / 文本 ----------

	private static async Task<string> GetAsync(string url, CancellationToken ct, string what)
	{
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
		// URL 太长就截断，保证错误提示能看
		if (msg.Length > 220) msg = msg.Substring(0, 220) + "…";
		return ex.GetType().Name + "：" + msg;
	}

	/// <summary>HTML → 纯文本（段/换行保留成 \n，方便按「N期」逐行找）。</summary>
	private static string ToText(string html)
	{
		string t = Regex.Replace(html ?? "", "(?is)<(script|style).*?</\\1>", " ");
		t = Regex.Replace(t, "(?i)<br\\s*/?>", "\n");
		t = Regex.Replace(t, "(?i)</p\\s*>", "\n");
		t = Regex.Replace(t, "(?i)</div\\s*>", "\n");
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
