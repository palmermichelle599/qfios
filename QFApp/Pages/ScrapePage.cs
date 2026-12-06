using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

/// <summary>
/// 抓取工具（脚本化）：按「抓取规则」抓「人名 : 取值」并统计。
/// 规则存在 scrape_rules.json，可在此页直接改 JSON 并保存，不用改代码。
/// </summary>
public class ScrapePage : ContentPage
{
	private static readonly Regex PatA = new(@"<a[^>]+href=[""']([^""']+)[""'][^>]*>(.*?)</a>",
		RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
	private static readonly Regex PatTag = new("<[^>]+>", RegexOptions.Compiled);
	private static readonly Regex PatSpace = new(@"\s+", RegexOptions.Compiled);

	private static readonly HttpClient Http = CreateClient();

	private readonly Picker _rulePick = new() { Title = "抓取规则" };
	private readonly Entry _url = new() { FontSize = 12, ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
	private readonly Entry _stop = new() { Placeholder = "终点人名（留空用规则默认）", FontSize = 12 };
	private readonly Entry _qi = new() { Placeholder = "留空抓到底", FontSize = 14, Keyboard = Keyboard.Numeric, HorizontalTextAlignment = TextAlignment.Center };
	private readonly Label _status = new() { Text = "准备就绪", FontSize = 11, TextColor = Color.FromArgb("#8A97A5") };
	private readonly Editor _out = new() { IsReadOnly = true, FontSize = 11.5F, FontFamily = "Menlo", BackgroundColor = Colors.White };
	private readonly Editor _ruleJson = new() { FontSize = 10.5F, FontFamily = "Menlo", BackgroundColor = Color.FromArgb("#FBFCFE"), HeightRequest = 240, IsVisible = false };
	private readonly Button _run;
	private CancellationTokenSource _cts;
	private string _last = "";
	private List<ScrapeRule> _rules;

	public ScrapePage()
	{
		Title = "抓取工具";
		BackgroundColor = Color.FromArgb("#F5F6F8");

		_rules = ScrapeRule.Load();

		VerticalStackLayout root = new() { Spacing = 8, Padding = new Thickness(12, 8, 12, 12) };
		root.Children.Add(new Label { Text = "🧲 抓取工具", FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1F2A36") });
		root.Children.Add(new Label { Text = "按规则抓「人名 : 取值」并统计；规则可编辑（JSON）", FontSize = 11, TextColor = Color.FromArgb("#8A97A5") });

		foreach (ScrapeRule r in _rules) _rulePick.Items.Add(r.Name);
		if (_rulePick.Items.Count > 0) _rulePick.SelectedIndex = 0;
		_rulePick.SelectedIndexChanged += delegate { ApplyRule(); };
		root.Children.Add(_rulePick);
		root.Children.Add(_url);
		root.Children.Add(_stop);

		Grid row = new() { ColumnSpacing = 8 };
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = 70 });
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = 80 });
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		row.Add(new Label { Text = "指定期数", FontSize = 12, VerticalOptions = LayoutOptions.Center }, 0, 0);
		row.Add(_qi, 1, 0);
		Button run = new() { Text = "开始抓取", FontSize = 14, CornerRadius = 8, HeightRequest = 38, BackgroundColor = Color.FromArgb("#2F6BFF"), TextColor = Colors.White };
		run.Clicked += async delegate { await RunAsync(); };
		row.Add(run, 2, 0);
		_run = run;
		root.Children.Add(row);

		Grid bar = new() { ColumnSpacing = 8 };
		bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		bar.ColumnDefinitions.Add(new ColumnDefinition { Width = 84 });
		bar.ColumnDefinitions.Add(new ColumnDefinition { Width = 84 });
		bar.Add(_status, 0, 0);

		Button copy = new() { Text = "复制结果", FontSize = 12, CornerRadius = 8, HeightRequest = 32, BackgroundColor = Color.FromArgb("#34C759"), TextColor = Colors.White };
		copy.Clicked += async delegate
		{
			if (_last.Length == 0) { await DisplayAlert("提示", "还没有结果", "好"); return; }
			await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.SetTextAsync(_last);
			_status.Text = "✓ 已复制";
			_status.TextColor = Color.FromArgb("#34C759");
		};
		bar.Add(copy, 1, 0);

		Button edit = new() { Text = "规则", FontSize = 12, CornerRadius = 8, HeightRequest = 32, BackgroundColor = Color.FromArgb("#EEF2F8"), TextColor = Color.FromArgb("#1F2A36") };
		edit.Clicked += delegate
		{
			_ruleJson.IsVisible = !_ruleJson.IsVisible;
			if (_ruleJson.IsVisible)
			{
				try
				{
					_ruleJson.Text = System.Text.Json.JsonSerializer.Serialize(_rules,
						new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
				}
				catch
				{
				}
			}
		};
		bar.Add(edit, 2, 0);
		Button saveTxt = new() { Text = "存TXT", FontSize = 12, CornerRadius = 8, HeightRequest = 32, BackgroundColor = Color.FromArgb("#EEF2F8"), TextColor = Color.FromArgb("#1F2A36") };
		saveTxt.Clicked += async delegate
		{
			if (_last.Length == 0) { await DisplayAlert("提示", "还没有结果", "好"); return; }
			ScrapeRule r0 = Current;
			string path = SaveTxt(r0, 0, _last);
			if (path.Length > 0) { _status.Text = "已保存 TXT"; await DisplayAlert("已保存", path, "好"); }
			else await DisplayAlert("保存失败", "写入失败，检查存储空间", "好");
		};
		bar.ColumnDefinitions.Add(new ColumnDefinition { Width = 84 });
		bar.Add(saveTxt, 3, 0);
		root.Children.Add(bar);

		Button saveRule = new() { Text = "💾 保存规则", FontSize = 12, CornerRadius = 8, HeightRequest = 32, BackgroundColor = Color.FromArgb("#EAF1FF"), TextColor = Color.FromArgb("#1B3A8B") };
		saveRule.Clicked += async delegate
		{
			try
			{
				List<ScrapeRule> list = System.Text.Json.JsonSerializer.Deserialize<List<ScrapeRule>>(_ruleJson.Text ?? "");
				if (list == null || list.Count == 0) { await DisplayAlert("保存失败", "规则为空", "好"); return; }
				ScrapeRule.Save(list);
				_rules = list;
				_rulePick.Items.Clear();
				foreach (ScrapeRule r in _rules) _rulePick.Items.Add(r.Name);
				_rulePick.SelectedIndex = 0;
				ApplyRule();
				await DisplayAlert("已保存", "规则已保存：" + _rules.Count + " 条", "好");
			}
			catch (Exception ex)
			{
				await DisplayAlert("保存失败", ex.Message, "好");
			}
		};
		root.Children.Add(saveRule);
		root.Children.Add(_ruleJson);

		root.Children.Add(_out);
		_out.HeightRequest = 520;

		Content = new ScrollView { Content = root };
		ApplyRule();
	}

	private ScrapeRule Current =>
		_rulePick.SelectedIndex >= 0 && _rulePick.SelectedIndex < _rules.Count ? _rules[_rulePick.SelectedIndex] : null;

	private void ApplyRule()
	{
		ScrapeRule r = Current;
		if (r == null) return;
		_url.Text = r.Url ?? "";
		_status.Text = "规则：" + r.Name;
	}

	private static HttpClient CreateClient()
	{
		HttpClient c = new() { Timeout = TimeSpan.FromSeconds(15) };
		c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
			"Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1");
		c.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9");
		return c;
	}

	private void Log(string s) => _out.Text = (_out.Text ?? "") + s + "\n";

	private async Task<string> FetchAsync(string url)
	{
		for (int attempt = 0; attempt < 2; attempt++)
		{
			try
			{
				using HttpResponseMessage resp = await Http.GetAsync(url, _cts.Token);
				if (!resp.IsSuccessStatusCode) continue;
				byte[] raw = await resp.Content.ReadAsByteArrayAsync(_cts.Token);
				return XyFanText.DecodeText(raw);
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch
			{
				await Task.Delay(800);
			}
		}
		return null;
	}

	private static string StripTags(string page) =>
		PatSpace.Replace(WebUtility.HtmlDecode(PatTag.Replace(page, " ")), " ").Trim();

	private static string PrevUrl(string page, string baseUrl)
	{
		foreach (Match m in PatA.Matches(page))
		{
			if (m.Groups[2].Value.Contains("上一篇"))
				return new Uri(new Uri(baseUrl), WebUtility.HtmlDecode(m.Groups[1].Value)).ToString();
		}
		return null;
	}

	private static string NextIdUrl(string url)
	{
		Match m = Regex.Match(url, @"id=(\d+)");
		if (!m.Success) return null;
		int next = int.Parse(m.Groups[1].Value) - 1;
		Uri u = new(url);
		return u.Scheme + "://" + u.Host + "/article/show.aspx?id=" + next;
	}

	private async Task RunAsync()
	{
		if (_cts != null) return;
		ScrapeRule rule = Current;
		if (rule == null) { await DisplayAlert("提示", "没有可用的规则", "好"); return; }

		string startUrl = (_url.Text ?? "").Trim();
		if (!startUrl.StartsWith("http")) { _status.Text = "请输入有效网址"; return; }
		int targetQi = int.TryParse((_qi.Text ?? "").Trim(), out int tq) ? tq : 0;
		string stopWord = (_stop.Text ?? "").Trim();
		if (stopWord.Length == 0) stopWord = rule.StopKeyword;
		rule.StopKeyword = stopWord;

		_cts = new CancellationTokenSource();
		_run.IsEnabled = false;
		_out.Text = "";
		_last = "";

		try
		{
			Log("1. 读取列表页…");
			string page = await FetchAsync(startUrl);
			if (page == null) { Log("❌ 列表页打不开"); return; }

			Regex listPat = new(rule.ListPattern, RegexOptions.IgnoreCase);
			Regex itemPat = string.IsNullOrEmpty(rule.ItemPattern) ? null : new(rule.ItemPattern, RegexOptions.IgnoreCase);
			Regex itemPat2 = string.IsNullOrEmpty(rule.ItemPattern2) ? null : new(rule.ItemPattern2, RegexOptions.IgnoreCase);
			Regex qiPat = string.IsNullOrEmpty(rule.PeriodPattern) ? null : new(rule.PeriodPattern);

			List<string> queue = new();
			foreach (Match m in listPat.Matches(page))
			{
				string full = new Uri(new Uri(startUrl), WebUtility.HtmlDecode(m.Groups[1].Value)).ToString();
				if (!queue.Contains(full)) queue.Add(full);
			}
			if (queue.Count == 0) queue.Add(startUrl);   // 起始页本身就是文章页
			Log("✅ 初始 " + queue.Count + " 个链接，开始深挖…\n");

			Dictionary<string, (int qi, string v)> data = new();
			HashSet<string> visited = new();
			string fallback = null;
			int maxQi = 0, fail = 0;

			while ((queue.Count > 0 || fallback != null) && (string.IsNullOrEmpty(rule.StopKeyword) || !data.ContainsKey(rule.StopKeyword)))
			{
				if (fail >= 200) { Log("\n🛑 连续 200 页无数据，自动停止。"); break; }

				string url;
				if (queue.Count > 0) { url = queue[0]; queue.RemoveAt(0); }
				else { url = fallback; fallback = null; }
				if (string.IsNullOrEmpty(url) || !visited.Add(url)) continue;

				_status.Text = "已抓 " + visited.Count + " 页 | 数据 " + data.Count + " 条";

				string p = await FetchAsync(url);
				if (p == null) { fail++; fallback ??= NextIdUrl(url); continue; }

				string text = StripTags(p);
				if (qiPat != null)
				{
					List<int> qis = qiPat.Matches(text).Select(x => int.TryParse(x.Groups[1].Value, out int v) ? v : 0).Where(v => v > 0).ToList();
					if (qis.Count > 0) maxQi = Math.Max(maxQi, qis.Max());
				}

				List<(int qi, string name, string v)> found = new();
				if (itemPat != null)
					foreach (Match m in itemPat.Matches(text))
						found.Add((int.TryParse(m.Groups[1].Value, out int q) ? q : 0, m.Groups[2].Value.Trim(), m.Groups[3].Value));
				if (found.Count == 0 && itemPat2 != null)
					foreach (Match m in itemPat2.Matches(text))
						found.Add((0, m.Groups[1].Value.Trim(), m.Groups[2].Value));

				bool any = false;
				foreach ((int qi, string name, string v) in found)
				{
					string nm = name.Trim('〖', '〗', '【', '】');
					string key = rule.KeyByPeriod ? (qi + "_" + nm) : nm;
					if (nm.Length < 2) continue;
					if (targetQi > 0 && qi != targetQi) continue;
					if (!string.IsNullOrEmpty(rule.Universe))
					{
						string pure = new string(v.Where(c => rule.Universe.Contains(c)).ToArray());
						v = pure;
					}
					if (v.Length == 0) continue;
					if (rule.ValueLength > 0 && v.Length != rule.ValueLength) continue;

					any = true;
					fail = 0;
					if (!data.TryGetValue(key, out var old))
					{
						data[key] = (qi, v);
						Log("✅ " + nm + " : 【" + v + "】");
					}
					else if (qi > old.qi && !rule.KeyByPeriod)
					{
						data[key] = (qi, v);
						Log("🔄 " + nm + " 更新至第" + qi + "期");
					}
				}

				if (!string.IsNullOrEmpty(rule.StopKeyword) && text.Contains(rule.StopKeyword) && !data.ContainsKey(rule.StopKeyword))
				{
					int idx = text.IndexOf(rule.StopKeyword, StringComparison.Ordinal);
					string snippet = idx + 150 <= text.Length ? text.Substring(idx, 150) : text.Substring(idx);
					Match fb = Regex.Match(snippet, "[:：]\\s*[〖【]?\\s*([^\\s〖【】]{2,12})");
					if (fb.Success)
					{
						string val = (fb.Groups[1].Value ?? "").Trim().Trim('〖', '〗', '【', '】', ',', '，');
						if (rule.ValueLength > 0 && val.Length != rule.ValueLength)
						{
							Match fb2 = Regex.Match(snippet, "[\\u4e00-\\u9fa5A-Za-z0-9]{2,12}");
							if (fb2.Success) val = fb2.Value;
						}
						if (val.Length > 0)
						{
							data[rule.StopKeyword] = (targetQi > 0 ? targetQi : maxQi, val);
							Log("🔨 兜底提取 " + rule.StopKeyword + " : 【" + val + "】");
							any = true;
						}
					}
				}

				if (!any) fail++;
				if (!string.IsNullOrEmpty(rule.StopKeyword) && data.ContainsKey(rule.StopKeyword))
				{
					Log("\n🛑 已收录【" + rule.StopKeyword + "】，停止。");
					break;
				}

				if (queue.Count == 0)
				{
					string prev = PrevUrl(p, url);
					if (!string.IsNullOrEmpty(prev) && !visited.Contains(prev)) fallback = prev;
					else fallback ??= NextIdUrl(url);
				}

				await Task.Delay(200, _cts.Token);
			}

			if (data.Count == 0) { Log("\n❌ 没有提取到数据。"); return; }

			// 上期开出的特肖（最后一条开奖记录的特码）
			char special = '\0';
			string specialInfo = "";
			try
			{
				if (DrawStore.Rows.Count > 0)
				{
					Draw lastDraw = DrawStore.Rows[DrawStore.Rows.Count - 1];
					int tn = lastDraw.Balls[6];
					int yr = int.TryParse(lastDraw.Date.Substring(0, 4), out int yy) ? yy : DateTime.Now.Year;
					special = ZodiacOfNumber(tn, yr);
					specialInfo = "上期特肖：" + special + "（第" + lastDraw.Period.ToString("000") + "期 特码 " + tn.ToString("00") + "）";
				}
			}
			catch
			{
			}

			List<string> detail = new() { "【数据明细】" };
			foreach (KeyValuePair<string, (int qi, string v)> kv in data.OrderBy(x => x.Key, StringComparer.Ordinal))
				detail.Add(kv.Value.qi > 0 ? "[" + kv.Key + "] (第" + kv.Value.qi + "期): " + kv.Value.v : "[" + kv.Key + "]: " + kv.Value.v);

			StringBuilder2 stats = new();
			stats.Add("\n🏆 第 " + maxQi + " 期 统计结果 (共 " + data.Count + " 条)");
			stats.Add("统计结果:");
			if (specialInfo.Length > 0) stats.Add(specialInfo);

			Dictionary<char, int> cnt = new();
			if (rule.StatsZodiac)
			{
				foreach (char c in rule.Universe) cnt[c] = 0;
				foreach (KeyValuePair<string, (int qi, string v)> kv in data)
					foreach (char c in kv.Value.v)
						if (cnt.ContainsKey(c)) cnt[c]++;

				foreach (var g in cnt.Where(x => x.Value > 0).GroupBy(x => x.Value).OrderBy(g2 => g2.Key))
				{
					List<char> zs = g.Select(kv => kv.Key).ToList();
					stats.Add("【" + g.Key + "次】:" + string.Join(",", zs.Select(c => c == special ? c + "★" : c.ToString())) + ",(共" + zs.Count + "个)");
				}

				int total = data.Count;
				stats.Add("\n📊 【" + (string.IsNullOrEmpty(rule.StatsTitle) ? "出现概率" : rule.StatsTitle) + "】");
				stats.Add("(" + rule.TheoryLabel + ",理论命中率 " + rule.TheoryPct.ToString("0.##") + "%)\n");
				var list = cnt.Select(kv => new { z = kv.Key, count = kv.Value, prob = total > 0 ? kv.Value * 100.0 / total : 0 })
					.OrderByDescending(x => x.count).ToList();
				HashSet<char> stars = list.OrderBy(x => Math.Abs(x.prob - rule.TheoryPct)).Take(3).Select(x => x.z).ToHashSet();
				// 特肖落在哪一档
				if (special != '\0' && cnt.TryGetValue(special, out int sc))
				{
					int sameCount = cnt.Count(kv => kv.Value == sc);
					stats.Add("特肖 " + special + " 出现在「" + sc + "次」这一档，同档 " + sameCount + " 个");
				}

				stats.Add("\n【各取值次数（少→多）】");
				foreach (var it in list.OrderBy(x => x.count))
					stats.Add(it.z + " : " + it.count + "次" + (it.z == special ? " ★" : ""));

				foreach (var it in list)
				{
					double diff = Math.Abs(it.prob - rule.TheoryPct);
					stats.Add(it.z + " : " + it.prob.ToString("0.0") + "% (" + it.count + "次) | 距" + rule.TheoryPct.ToString("0.##") + "%差 " + diff.ToString("0.0") + "%" + (it.z == special ? " ★" : "")
						+ (stars.Contains(it.z) ? " ⭐⭐⭐⭐⭐" : ""));
				}
				stats.Add("\n(共 " + total + " 条,总频次 " + cnt.Values.Sum() + " 次)");
			}

			string statsText = stats.ToString();
			_last = string.Join("\n", detail) + "\n" + statsText;
			try { await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.SetTextAsync(_last); } catch { }

			Log("\n" + new string('=', 18));
			Log(statsText);
			Log(new string('=', 18));
			Log("已复制到剪贴板");

			// 保存成 txt（App 数据目录/统计/ 下）
			string savedPath = SaveTxt(rule, maxQi, _last);

			_status.Text = "✓ 提取 " + data.Count + " 条（已复制）";
			if (savedPath.Length > 0) Log("已保存：" + savedPath);
			_status.TextColor = Color.FromArgb("#34C759");
		}
		catch (OperationCanceledException)
		{
			Log("\n已停止。");
		}
		catch (Exception ex)
		{
			Log("\n出错：" + ex);
		}
		finally
		{
			_cts?.Dispose();
			_cts = null;
			_run.IsEnabled = true;
		}
	}

	/// <summary>号码对应的实际生肖（按年份旋转；2026 马年时 01 是马）。</summary>
	private static char ZodiacOfNumber(int n, int year)
	{
		string all = "鼠牛虎兔龙蛇马羊猴鸡狗猪";
		if (n < 1) n = 1;
		int r = ((year - 2020) % 12 + 12) % 12 + 1;      // 当年生肖的名次
		int idx = ((r - 1 - ((n - 1) % 12)) % 12 + 12) % 12;
		return all[idx];
	}

	/// <summary>把结果写成 txt：App 数据目录/统计/规则名_第N期_时间.txt</summary>
	private static string SaveTxt(ScrapeRule rule, int qi, string text)
	{
		try
		{
			string dir = System.IO.Path.Combine(Microsoft.Maui.Storage.FileSystem.AppDataDirectory, "统计");
			System.IO.Directory.CreateDirectory(dir);
			string name = (rule?.Name ?? "抓取") + "_第" + qi + "期_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt";
			string path = System.IO.Path.Combine(dir, name);
			System.IO.File.WriteAllText(path, text ?? "");
			return path;
		}
		catch
		{
			return "";
		}
	}

	/// <summary>简单字符串拼接器（省得和 Models 里的类型撞名）。</summary>
	private sealed class StringBuilder2
	{
		private readonly System.Text.StringBuilder _sb = new();
		public void Add(string s) => _sb.Append(s).Append('\n');
		public override string ToString() => _sb.ToString();
	}
}
