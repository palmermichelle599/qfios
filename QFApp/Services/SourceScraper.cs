using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace QFApp.Services;

/// <summary>一条统计值：某来源、某期、取值（生肖 / 尾数 / 任意文字，由规则的正则命名组决定）。</summary>
public sealed class StatRow
{
	public string Source { get; set; } = "";
	public int Period { get; set; }
	/// <summary>取值：内置一肖=单个生肖；七尾="0,2,3,5,6,8,9"；自定义=正则 (?&lt;value&gt;) 抓到的文本。</summary>
	public string Value { get; set; } = "";
	/// <summary>页面上这条值的标题/人名（列表源=列表标题，单页=来源名），测试模式显示「标题→值」用。</summary>
	public string Title { get; set; } = "";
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
	/// <summary>失败来源汇总（「失败 N 个：源（原因）」）。</summary>
	public string FailNote { get; set; } = "";
	/// <summary>用户中断（剩下的来源标记为「未抓」，不算错误）。</summary>
	public bool Interrupted { get; set; }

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
/// 多来源统计（一肖 / 七尾 / 任意自定义类型）：按 ScrapeRule 里每条来源规则抓页面，宽进严出地解析，
/// 只保留用户指定期号（留空时用各源最新一期），并把「按源计数 / 失败清单」一起返回。
///
/// 规则怎么驱动：
///   - ListPattern 非空 → 先抓列表页，再逐条抓详情（命名组 url/title/period，兼容老的第 1/2 组写法）；
///   - ListPattern 为空 → Url 本身就是一个内容页（七尾那批 ar_content / 论坛帖）；
///   - ContentPattern 可选，先切出正文；ItemPattern 用命名组 value（任意文本），内置一肖/七尾用 zodiac/tails；
///   - Marker 用来判断「有标记但没解析出合法值」的失败，避免把标题/导航算成失败；
///   - Headers / Cookies / Encoding / UseWebView / RetryCount 控制请求方式。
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
		// 关掉自动跳转：手动跟随并在每一跳校验地址，避免被跳到内网/本机；
		// UA/Accept 每请求单独加（支持规则里的自定义请求头覆盖）。
		HttpClientHandler handler = new HttpClientHandler
		{
			AllowAutoRedirect = false,
			AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
		};
		return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
	}

	/// <summary>默认 iPhone Safari UA（规则里写了 User-Agent 就用规则的）。</summary>
	private const string DefaultUserAgent =
		"Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1";

	/// <summary>本地回归测试开关：设 QFAPP_ALLOW_LOCAL_FETCH=1 才允许抓 127.0.0.1 等内网地址。</summary>
	private static bool AllowLocalFetch
	{
		get
		{
			try { return Environment.GetEnvironmentVariable("QFAPP_ALLOW_LOCAL_FETCH") == "1"; }
			catch { return false; }
		}
	}

	/// <summary>
	/// 只允许 http/https，并拒绝本机/内网地址（127.*、10.*、192.168.*、172.16-31.*、169.254.*、::1、fc00::/7 等）。
	/// 域名会做一次 DNS 解析，防止域名指到内网；解析失败就交给 HttpClient 去报错。
	/// </summary>
	public static bool IsAllowedUrl(string url, out string reason)
	{
		reason = "";
		Uri uri;
		if (string.IsNullOrWhiteSpace(url)) { reason = "地址为空"; return false; }
		if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri)) { reason = "网址格式不对"; return false; }
		if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
		{
			reason = "只支持 http/https 网址（不能是 " + uri.Scheme + ":）";
			return false;
		}
		string host = uri.DnsSafeHost;
		if (string.IsNullOrEmpty(host)) { reason = "网址里没有域名"; return false; }
		if (AllowLocalFetch) return true;
		if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
			|| host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
			|| host.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
		{
			reason = "不能抓取本机/内网地址（" + host + "）";
			return false;
		}
		IPAddress ip;
		if (IPAddress.TryParse(host, out ip) && IsBlockedAddress(ip))
		{
			reason = "不能抓取本机/内网地址（" + host + "）";
			return false;
		}
		return true;
	}

	private static bool IsBlockedAddress(IPAddress ip)
	{
		if (ip == null || AllowLocalFetch) return false;
		try
		{
			if (IPAddress.IsLoopback(ip)) return true;
			if (ip.AddressFamily == AddressFamily.InterNetworkV6)
			{
				if (ip.IsIPv4MappedToIPv6) return IsBlockedAddress(ip.MapToIPv4());
				byte[] b6 = ip.GetAddressBytes();
				if ((b6[0] & 0xFE) == 0xFC) return true;                 // fc00::/7
				if (b6[0] == 0xFE && (b6[1] & 0xC0) == 0x80) return true; // fe80::/10
				return false;
			}
			if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
			byte[] b = ip.GetAddressBytes();
			if (b[0] == 0 || b[0] == 10 || b[0] == 127) return true;
			if (b[0] == 169 && b[1] == 254) return true;
			if (b[0] == 192 && b[1] == 168) return true;
			if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;
			if (b[0] >= 224) return true;                                // 组播/保留
		}
		catch
		{
		}
		return false;
	}

	private static async Task EnsureAllowedHostAsync(Uri uri, CancellationToken ct)
	{
		if (AllowLocalFetch) return;
		string host = uri.DnsSafeHost;
		IPAddress ip;
		if (IPAddress.TryParse(host, out ip))
		{
			if (IsBlockedAddress(ip)) throw new Exception("不允许抓取本机/内网地址（" + host + "）");
			return;
		}
		IPAddress[] addrs;
		try
		{
			addrs = await Dns.GetHostAddressesAsync(host, ct);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch
		{
			return;   // DNS 解析不了：让 HttpClient 去报具体错误
		}
		if (addrs == null) return;
		foreach (IPAddress a in addrs)
		{
			if (IsBlockedAddress(a))
				throw new Exception("不允许抓取内网地址（" + host + " → " + a + "）");
		}
	}

	/// <summary>所有可用于多源统计的规则（Kind 非空）。统一从 ScrapeRuleStore.Current 取，保存后立即生效。</summary>
	public static List<ScrapeRule> AllRules()
	{
		try
		{
			return ScrapeRuleStore.Current
				.Where(r => r != null && !string.IsNullOrEmpty(r.Kind))
				.ToList();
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

	/// <summary>当前所有类型（按来源列表出现顺序去重），统计页的类型下拉用。</summary>
	public static List<string> Kinds()
	{
		List<string> list = new List<string>();
		foreach (ScrapeRule r in AllRules())
		{
			if (!string.IsNullOrEmpty(r.Kind) && !list.Contains(r.Kind)) list.Add(r.Kind);
		}
		return list;
	}

	/// <summary>
	/// 测试一条规则（管理页「测试这条规则」）：抓一遍、解析，返回结果但不保存、不过滤期号。
	/// period 只是给调用方提示；调用方自己按 period 过滤显示即可。
	/// </summary>
	public static async Task<SourceResult> TestAsync(ScrapeRule rule, IProgress<string> progress, CancellationToken ct)
	{
		if (rule == null) return new SourceResult { Error = "规则为空。" };
		return await ScrapeSourceAsync(rule, progress, ct);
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
		System.Collections.Concurrent.ConcurrentDictionary<string, int> failStreak = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();
		int doneCount = 0;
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
						XyProgress.Checkpoint();
						progress?.Report("来源 " + (idx + 1) + "/" + rules.Count + "：" + rule.Name);
						DateTime t0 = DateTime.Now;
						int timeoutSec = 20;
						try { int v; if (int.TryParse(Environment.GetEnvironmentVariable("QFAPP_SOURCE_TIMEOUT"), out v) && v >= 3) timeoutSec = v; } catch { }
						SourceResult sr = null;
						string why = "";
						bool retried = false;
						for (int attempt = 1; attempt <= 2; attempt++)
						{
							try
							{
								using (CancellationTokenSource per = CancellationTokenSource.CreateLinkedTokenSource(ct))
								{
									per.CancelAfter(TimeSpan.FromSeconds(timeoutSec));
									sr = await ScrapeSourceAsync(rule, progress, per.Token);
								}
								break;
							}
							catch (OperationCanceledException)
							{
								if (ct.IsCancellationRequested) throw;
								why = "超时 " + timeoutSec + "s";
							}
							catch (Exception ex)
							{
								why = ex.GetType().Name + " " + ex.Message;
							}
							if (attempt == 1) { retried = true; progress?.Report("来源 " + (idx + 1) + "/" + rules.Count + "：" + rule.Name + "（重试 1 次）"); }
						}
						if (sr == null) sr = new SourceResult { Error = why.Length > 0 ? why : "抓取失败" };
						slots[idx] = sr;
						if (string.IsNullOrEmpty(sr.Error)) failStreak[rule.Name ?? ""] = 0;
						else failStreak.AddOrUpdate(rule.Name ?? "", 1, (k, v) => v + 1);
						progress?.Report("已完成 " + System.Threading.Interlocked.Increment(ref doneCount) + "/" + rules.Count + " 个来源");
						try
						{
							string logDir = null;
							try { logDir = XyDirs.Root; } catch { }
							if (!string.IsNullOrEmpty(logDir))
							{
								string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\t" + rule.Name + "\t"
									+ ((int)(DateTime.Now - t0).TotalMilliseconds) + "ms\t"
									+ (string.IsNullOrEmpty(sr.Error) ? ("成功 " + sr.Rows.Count + " 条") : ("失败：" + sr.Error))
									+ (retried ? "（重试 1 次）" : "") + "\r\n";
								System.IO.File.AppendAllText(System.IO.Path.Combine(logDir, "抓取日志.txt"), line);
							}
						}
						catch { }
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
			// 用户中断：剩下的来源标记为「未抓」，不报错
			result.Interrupted = true;
		}
		foreach (SourceResult s in slots)
		{
			if (s != null) result.Sources.Add(s);
			else result.Sources.Add(new SourceResult { Error = result.Interrupted ? "未抓（已中断）" : "未完成" });
		}
		try
		{
			int failN = 0;
			System.Text.StringBuilder fn = new System.Text.StringBuilder();
			foreach (SourceResult s in result.Sources)
			{
				if (string.IsNullOrEmpty(s.Error)) continue;
				failN++;
				if (fn.Length > 0) fn.Append("；");
				fn.Append(s.Name).Append("（").Append(s.Error).Append("）");
			}
			if (failN > 0) result.FailNote = "失败 " + failN + " 个：" + fn.ToString();
		}
		catch { }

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
				string html = await GetAsync(rule.Url, ct, "内容页", rule);
				ParsePage(rule, sr, html, rule.Url, sr.Name, null);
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
		string listHtml = await GetAsync(rule.Url, ct, "列表页", rule);
		Regex listRe = BuildRegex(rule.ListPattern, null);
		if (listRe == null)
		{
			sr.Error = "列表页正则无效（ListPattern）";
			return;
		}
		List<ListItem> items = new List<ListItem>();
		foreach (Match m in listRe.Matches(listHtml ?? ""))
		{
			// 优先命名组 url/title/period（万能规则写法）；兼容老规则「第 1 组链接、第 2 组标题」
			string href = GroupOf(m, "url");
			if (href.Length == 0 && m.Groups.Count > 1) href = m.Groups[1].Value;
			if (string.IsNullOrEmpty(href)) continue;

			string full = href;
			try { full = new Uri(new Uri(rule.Url), WebUtility.HtmlDecode(href)).ToString(); }
			catch { }

			string title = GroupOf(m, "title");
			if (title.Length == 0 && m.Groups.Count > 2) title = m.Groups[2].Value;
			title = CleanText(title);

			int period = 0;
			string periodText = GroupOf(m, "period");
			if (periodText.Length > 0)
			{
				Match ppm = Regex.Match(periodText, @"\d{1,4}");
				if (ppm.Success) int.TryParse(ppm.Value, out period);
			}
			if (period <= 0)
			{
				Match pm = PeriodRe.Match(title);
				if (pm.Success) int.TryParse(pm.Groups[1].Value, out period);
			}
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
						html = await GetAsync(it.Url, ct, "详情页", rule);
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
					ParsePage(rule, one, html, it.Url, name, it.Title);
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
					// 自定义 value 源同一期可以有多个值，按 Source|期|值 去重
					string key = r.Source + "|" + r.Period + "|" + r.Value;
					if (seen.Add(key)) sr.Rows.Add(r);
				}
			}
			if (fails[i] != null) sr.Fails.AddRange(fails[i]);
		}
		sr.EntryCount = items.Count;
	}

	/// <summary>
	/// 用一条规则解析「已经抓到的 HTML」（不重新联网）。
	/// AI 抓数据用：页面内容只抓一次，解析直接在这份 HTML 上做。
	/// </summary>
	public static SourceResult ParseHtml(ScrapeRule rule, string html, string sourceName)
	{
		SourceResult sr = new SourceResult
		{
			Name = sourceName ?? "",
			Url = rule != null ? rule.Url ?? "" : "",
			Kind = rule != null ? rule.Kind ?? "" : ""
		};
		if (rule == null)
		{
			sr.Error = "规则为空。";
			return sr;
		}
		try
		{
			ParsePage(rule, sr, html ?? "", rule.Url ?? "", sr.Name, null);
		}
		catch (Exception ex)
		{
			sr.Error = "解析失败：" + Describe(ex);
		}
		sr.LatestPeriod = MaxPeriod(sr);
		return sr;
	}

	// ---------------- 页面解析 ----------------

	/// <summary>
	/// 解析一页：正文正则按行匹配，取命名组 value（万能）/ zodiac（一肖）/ tails（七尾）。
	/// 同一个源的一肖/七尾每期只留一条；自定义 value 源同一期可以有多个不同值（按值分组计数）。
	/// </summary>
	private static void ParsePage(ScrapeRule rule, SourceResult sr, string html, string url, string sourceName, string title)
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
		if (itemRe == null)
		{
			sr.Error = "正文正则无效（ItemPattern）";
			return;
		}

		string[] groupNames = itemRe.GetGroupNames();
		bool hasValue = groupNames.Contains("value");
		bool hasZodiac = groupNames.Contains("zodiac");
		bool hasTails = groupNames.Contains("tails");
		string valueGroup = hasValue ? "value" : (hasTails ? "tails" : (hasZodiac ? "zodiac" : ""));
		if (valueGroup.Length == 0)
		{
			sr.Error = "正文正则里没有取值命名组（要有 (?<value>...)）";
			return;
		}

		// 内置语义：一肖/七尾按老口径归一化（种类少、能校验），其它类型按抓到的文本原样统计
		bool zodiacMode = valueGroup == "zodiac" || (valueGroup == "value" && rule.Kind == "一肖");
		bool tailMode = valueGroup == "tails" || (valueGroup == "value" && rule.Kind == "七尾");
		bool singlePerPeriod = valueGroup != "value" || zodiacMode || tailMode;

		string marker = rule.Marker;
		if (string.IsNullOrEmpty(marker))
		{
			if (tailMode) marker = "七尾";
			else if (zodiacMode) marker = "①肖";
		}
		string[] markers = (marker ?? "").Split('|');
		string rowTitle = string.IsNullOrEmpty(title) ? sourceName : title;

		string text = ToText(content);
		HashSet<int> markerPeriods = new HashSet<int>();
		HashSet<int> resolvedPeriods = new HashSet<int>();
		HashSet<string> rowKeys = new HashSet<string>();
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
			sr.MarkerSeen = true;

			int period = eff;
			Group pg = m.Groups["period"];
			if (pg != null && pg.Success && int.TryParse(pg.Value, out int gp) && gp > 0) period = gp;
			if (period <= 0) continue;

			Group vg = m.Groups[valueGroup];
			string rawValue = vg != null && vg.Success ? vg.Value : "";
			string value = "";
			string reason = "";
			if (tailMode)
			{
				value = NormalizeTails(rawValue, out reason);
				if (value.Length == 0 && reason.Length == 0) continue;   // 不是尾数行（例如标题）
			}
			else if (zodiacMode)
			{
				value = NormalizeZodiac(rawValue);
				if (value.Length == 0)
					reason = "「" + marker + "」后面没有合法生肖（读到：" + Shorten(rawValue) + "）";
			}
			else
			{
				value = NormalizeGeneric(rawValue, out reason);
				if (value.Length == 0 && reason.Length == 0) continue;
			}

			if (value.Length > 0)
			{
				bool exists = singlePerPeriod
					? resolvedPeriods.Contains(period) || sr.Rows.Any(x => x.Source == sourceName && x.Period == period)
					: !rowKeys.Add(sourceName + "|" + period + "|" + value);
				if (!exists)
				{
					sr.Rows.Add(new StatRow { Source = sourceName, Title = rowTitle, Period = period, Value = value });
					resolvedPeriods.Add(period);
				}
			}
			else if (reason.Length > 0)
			{
				string key = sourceName + "|" + period + "|" + reason;
				if (failKeys.Add(key))
				{
					sr.Fails.Add(new StatFail
					{
						Source = sourceName,
						Period = period,
						Title = rowTitle + " 第 " + period + " 期",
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
			string reason;
			if (tailMode) reason = "有「" + marker + "」标记，但没解析出正好 7 个尾数";
			else if (zodiacMode) reason = "有「" + marker + "」标记，但没解析出合法生肖";
			else reason = "有「" + marker + "」标记，但没解析出合法取值";
			sr.Fails.Add(new StatFail
			{
				Source = sourceName,
				Period = p,
				Title = rowTitle + " 第 " + p + " 期",
				Url = url,
				Reason = reason
			});
		}
	}

	/// <summary>万能取值：任意文本，压掉多余空白；过长只截断显示（防止正则失手抓整页）。</summary>
	private static string NormalizeGeneric(string raw, out string reason)
	{
		reason = "";
		if (string.IsNullOrEmpty(raw))
		{
			reason = "正则匹配到了，但 (?<value>) 是空的";
			return "";
		}
		string v = Regex.Replace(raw, @"\s+", " ").Trim();
		if (v.Length == 0)
		{
			reason = "正则匹配到了，但 (?<value>) 是空的";
			return "";
		}
		if (v.Length > 200) v = v.Substring(0, 200);
		return v;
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

	/// <summary>取命名组（不存在/没匹配返回空串），兼容老规则的编号分组写法。</summary>
	private static string GroupOf(Match m, string name)
	{
		try
		{
			Group g = m.Groups[name];
			return g != null && g.Success ? g.Value : "";
		}
		catch
		{
			return "";
		}
	}

	/// <summary>抓一页 HTML（GBK/UTF-8 自动判；AI 配规则、测试都用这一条通道）。</summary>
	public static Task<string> FetchPageAsync(string url, CancellationToken ct)
	{
		return GetAsync(url, ct, "页面", null);
	}

	private static async Task<string> GetAsync(string url, CancellationToken ct, string what, ScrapeRule rule)
	{
		// 每次请求前过一个「暂停/中断」检查点（多源抓取的暂停就是停在这里，继续后接着抓）
		XyProgress.Checkpoint();
		if (string.IsNullOrEmpty(url)) throw new Exception("地址为空");
		string reason;
		if (!IsAllowedUrl(url, out reason)) throw new Exception(reason);

		// 可选：先用内置浏览器打开（能拿到 JS 渲染后的 DOM，部分反爬站也只认浏览器）；
		// 失败就自动退回普通网络请求，不把用户卡死。
		if (rule != null && rule.UseWebView)
		{
			string rendered = await ScrapeWebView.FetchHtmlAsync(url, TimeSpan.FromSeconds(30));
			if (!string.IsNullOrEmpty(rendered)) return rendered;
		}

		int extra = rule != null ? Math.Max(0, Math.Min(3, rule.RetryCount)) : 1;
		int attempts = 1 + extra;
		Exception last = null;
		for (int attempt = 0; attempt < attempts; attempt++)
		{
			if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
			try
			{
				return await GetOnceAsync(url, ct, rule);
			}
			catch (OperationCanceledException oce) when (!ct.IsCancellationRequested)
			{
				// HttpClient 的 25 秒超时也是 OperationCanceledException，这里当成超时重试
				last = new TimeoutException("请求超时（" + Http.Timeout.TotalSeconds.ToString("0") + " 秒）", oce);
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex)
			{
				last = ex;
				// HTTP 4xx 不是临时问题，不重试
				string msg = ex.Message ?? "";
				if (msg.StartsWith("HTTP 4", StringComparison.Ordinal)) break;
			}
			await Task.Delay(700, ct);
		}
		throw new Exception((what ?? "页面") + " 打不开：" + Describe(last));
	}

	private static async Task<string> GetOnceAsync(string url, CancellationToken ct, ScrapeRule rule)
	{
		string current = url;
		for (int hop = 0; hop < 6; hop++)
		{
			Uri uri;
			string reason;
			if (!IsAllowedUrl(current, out reason)) throw new Exception(reason);
			if (!Uri.TryCreate(current, UriKind.Absolute, out uri)) throw new Exception("网址格式不对");
			await EnsureAllowedHostAsync(uri, ct);

			using HttpRequestMessage req = BuildRequest(current, rule);
			using HttpResponseMessage resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
			int code = (int)resp.StatusCode;
			if (code == 301 || code == 302 || code == 303 || code == 307 || code == 308)
			{
				Uri loc = resp.Headers.Location;
				if (loc == null) throw new Exception("HTTP " + code + " 但没有跳转地址");
				string next = loc.IsAbsoluteUri ? loc.ToString() : new Uri(uri, loc).ToString();
				if (!IsAllowedUrl(next, out reason)) throw new Exception("跳转到了不允许的地址：" + reason);
				current = next;
				continue;
			}
			if (!resp.IsSuccessStatusCode)
				throw new Exception("HTTP " + code + " " + (resp.ReasonPhrase ?? ""));
			byte[] raw = await resp.Content.ReadAsByteArrayAsync(ct);
			return DecodeHtml(raw, rule != null ? rule.Encoding : "");
		}
		throw new Exception("跳转次数过多");
	}

	private static HttpRequestMessage BuildRequest(string url, ScrapeRule rule)
	{
		HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
		req.Headers.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9");
		req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,*/*;q=0.8");
		string ua = DefaultUserAgent;
		if (rule != null && !string.IsNullOrWhiteSpace(rule.Headers))
		{
			foreach (string raw in rule.Headers.Replace("\r", "").Split('\n'))
			{
				string line = (raw ?? "").Trim();
				if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
				int i = line.IndexOf(':');
				if (i <= 0) continue;
				string name = line.Substring(0, i).Trim();
				string val = line.Substring(i + 1).Trim();
				if (name.Length == 0) continue;
				if (string.Equals(name, "User-Agent", StringComparison.OrdinalIgnoreCase)) { ua = val; continue; }
				try { req.Headers.TryAddWithoutValidation(name, val); } catch { }
			}
		}
		req.Headers.TryAddWithoutValidation("User-Agent", ua);
		if (rule != null && !string.IsNullOrWhiteSpace(rule.Cookies))
		{
			string ck = rule.Cookies.Trim();
			if (ck.StartsWith("Cookie:", StringComparison.OrdinalIgnoreCase)) ck = ck.Substring(7).Trim();
			try { req.Headers.TryAddWithoutValidation("Cookie", ck); } catch { }
		}
		return req;
	}

	private static string DecodeHtml(byte[] raw, string encoding)
	{
		if (raw == null || raw.Length == 0) return "";
		string enc = (encoding ?? "").Trim().ToLowerInvariant();
		if (enc.Length == 0 || enc == "auto" || enc == "自动") return XyFanText.DecodeText(raw);
		try
		{
			if (enc == "utf-8" || enc == "utf8") return Encoding.UTF8.GetString(raw);
			if (enc == "gbk" || enc == "gb2312") return XyFanText.Gbk(raw);
			if (enc == "gb18030")
			{
				EnsureCodePages();
				try { return Encoding.GetEncoding(18030).GetString(raw); }
				catch { return XyFanText.Gbk(raw); }
			}
			EnsureCodePages();
			return Encoding.GetEncoding(enc).GetString(raw);
		}
		catch
		{
			return XyFanText.DecodeText(raw);
		}
	}

	private static bool _codePagesReady;

	private static void EnsureCodePages()
	{
		if (_codePagesReady) return;
		_codePagesReady = true;
		try
		{
			Type t = Type.GetType("System.Text.CodePagesEncodingProvider, System.Text.Encoding.CodePages", false);
			if (t == null) return;
			System.Reflection.PropertyInfo pi = t.GetProperty("Instance",
				System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
			if (pi == null) return;
			object inst = pi.GetValue(null, null);
			System.Reflection.MethodInfo m = typeof(Encoding).GetMethod("RegisterProvider",
				new Type[] { typeof(EncodingProvider) });
			if (m != null && inst != null) m.Invoke(null, new object[] { inst });
		}
		catch
		{
		}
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
		else if (r.Kind == "一肖")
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
		else
		{
			// 万能取值：不假设是生肖/尾数，直接按 (?<value>) 抓到的文本分组计数
			Dictionary<string, int> vc = new Dictionary<string, int>(StringComparer.Ordinal);
			foreach (StatRow row in rows)
			{
				string v = row.Value ?? "";
				if (v.Length == 0) continue;
				if (!vc.ContainsKey(v)) vc[v] = 0;
				vc[v]++;
			}
			lines.Add("取值 " + total + " 条，" + vc.Count + " 种");
			foreach (var g in vc.GroupBy(x => x.Value)
				.OrderByDescending(g2 => g2.Key)
				.ThenBy(g2 => g2.First().Key, StringComparer.Ordinal))
			{
				List<string> vs = g.Select(x => x.Key).ToList();
				lines.Add("〖" + g.Key + "次〗:" + string.Join(",", vs) + ",(" + vs.Count + "个)");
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
		string sourceLabel;
		if (r.Kind == "七尾") sourceLabel = "尾数源";
		else if (r.Kind == "一肖") sourceLabel = "生肖源";
		else if (string.IsNullOrEmpty(r.Kind)) sourceLabel = "来源";
		else sourceLabel = r.Kind + "源";
		lines.Add(sourceLabel + " " + r.Sources.Count + " 个：" + string.Join("，", parts));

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
