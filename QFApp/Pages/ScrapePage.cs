using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

/// <summary>
/// 四肖收割机：抓取指定网站的「人名 : 四肖」数据，统计各生肖出现次数与概率。
/// 由 Pythonista 脚本改写为 App 内置功能（不跳转）。
/// </summary>
public class ScrapePage : ContentPage
{
	private const string Zodiac = "鼠牛虎兔龙蛇马羊猴鸡狗猪";
	private const string DefaultUrl = "https://48zl.net/article/list.aspx?id=75";

	private static readonly Regex PatQi = new(@"(\d+)\s*期", RegexOptions.Compiled);
	private static readonly Regex PatDetail = new(
		@"(\d+)\s*期\s*[〖【]?\s*([\u4e00-\u9fa5A-Za-z0-9]{2,10})\s*[〗】]?\s*(?:四肖)?\s*[:：]\s*[〖【]?\s*([鼠牛虎兔龙蛇马羊猴鸡狗猪]{4})(?![鼠牛虎兔龙蛇马羊猴鸡狗猪])",
		RegexOptions.Compiled | RegexOptions.IgnoreCase);
	private static readonly Regex PatData2 = new(
		@"[〖【]?\s*([\u4e00-\u9fa5A-Za-z0-9]{2,10})\s*[〗】]?\s*(?:四肖)?\s*[:：]\s*[〖【]?\s*([鼠牛虎兔龙蛇马羊猴鸡狗猪]{4})(?![鼠牛虎兔龙蛇马羊猴鸡狗猪])",
		RegexOptions.Compiled | RegexOptions.IgnoreCase);
	private static readonly Regex PatA = new(@"<a[^>]+href=[""']([^""']+)[""'][^>]*>(.*?)</a>", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
	private static readonly Regex PatArticle = new(@"href=[""']([^""']*(?:show|article)\.aspx\?id=\d+)[""']", RegexOptions.Compiled | RegexOptions.IgnoreCase);
	private static readonly Regex PatTag = new("<[^>]+>", RegexOptions.Compiled);
	private static readonly Regex PatSpace = new(@"\s+", RegexOptions.Compiled);

	private static readonly HttpClient Http = CreateClient();

	private readonly Entry _url = new() { Text = DefaultUrl, FontSize = 12, ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
	private readonly Entry _qi = new() { Placeholder = "留空抓到底", FontSize = 14, Keyboard = Keyboard.Numeric, HorizontalTextAlignment = TextAlignment.Center };
	private readonly Label _status = new() { Text = "准备就绪（抓到「听其自流」自动停止）", FontSize = 11, TextColor = Color.FromArgb("#8A97A5") };
	private readonly Editor _out = new()
	{
		IsReadOnly = true,
		FontSize = 11.5F,
		FontFamily = "Menlo",
		BackgroundColor = Colors.White,
		AutoSize = EditorAutoSizeOption.Disabled
	};
	private readonly Button _run;
	private readonly Button _copy;
	private CancellationTokenSource _cts;
	private string _last = "";

	public ScrapePage()
	{
		Title = "四肖收割机";
		BackgroundColor = Color.FromArgb("#F5F6F8");

		VerticalStackLayout root = new() { Spacing = 8, Padding = new Thickness(12, 8, 12, 12) };

		root.Children.Add(new Label { Text = "🧲 四肖收割机", FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1F2A36") });
		root.Children.Add(new Label { Text = "抓取「人名 : 四肖」并统计出现次数与概率（遇到「听其自流」自动停）", FontSize = 11, TextColor = Color.FromArgb("#8A97A5") });

		root.Children.Add(_url);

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
		bar.ColumnDefinitions.Add(new ColumnDefinition { Width = 96 });
		bar.Add(_status, 0, 0);
		Button copy = new() { Text = "复制结果", FontSize = 12, CornerRadius = 8, HeightRequest = 32, BackgroundColor = Color.FromArgb("#34C759"), TextColor = Colors.White };
		copy.Clicked += async delegate
		{
			if (_last.Length == 0) { await DisplayAlert("提示", "还没有结果", "好"); return; }
			await Clipboard.SetTextAsync(_last);
			_status.Text = "✓ 已复制到剪贴板";
			_status.TextColor = Color.FromArgb("#34C759");
		};
		bar.Add(copy, 1, 0);
		_copy = copy;
		root.Children.Add(bar);

		root.Children.Add(_out);
		_out.HeightRequest = 520;

		Content = new ScrollView { Content = root };
	}

	private static HttpClient CreateClient()
	{
		HttpClient c = new() { Timeout = TimeSpan.FromSeconds(15) };
		c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
			"Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1");
		c.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9");
		return c;
	}

	private void Log(string s)
	{
		_out.Text = (_out.Text ?? "") + s + "\n";
	}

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

	private static string StripTags(string page)
	{
		string t = WebUtility.HtmlDecode(PatTag.Replace(page, " "));
		return PatSpace.Replace(t, " ").Trim();
	}

	private static string PrevUrl(string page, string baseUrl)
	{
		foreach (Match m in PatA.Matches(page))
		{
			if (m.Groups[2].Value.Contains("上一篇"))
			{
				string href = WebUtility.HtmlDecode(m.Groups[1].Value);
				return new Uri(new Uri(baseUrl), href).ToString();
			}
		}
		return null;
	}

	private async Task RunAsync()
	{
		if (_cts != null) return;

		string startUrl = (_url.Text ?? "").Trim();
		if (!startUrl.StartsWith("http"))
		{
			_status.Text = "请输入有效的网址";
			_status.TextColor = Color.FromArgb("#FF3B30");
			return;
		}
		int targetQi = int.TryParse((_qi.Text ?? "").Trim(), out int tq) ? tq : 0;

		_cts = new CancellationTokenSource();
		_run.IsEnabled = false;
		_out.Text = "";
		_last = "";

		try
		{
			Log("1. 正在读取列表页…");
			string page = await FetchAsync(startUrl);
			if (page == null)
			{
				Log("❌ 列表页打不开");
				return;
			}

			List<string> queue = new();
			foreach (Match m in PatArticle.Matches(page))
			{
				string full = new Uri(new Uri(startUrl), WebUtility.HtmlDecode(m.Groups[1].Value)).ToString();
				if (!queue.Contains(full)) queue.Add(full);
			}
			Log("✅ 初始提取到 " + queue.Count + " 个链接，开始深挖…\n");

			Dictionary<string, (int qi, string z)> masters = new();
			HashSet<string> visited = new();
			string fallback = null;
			int maxQi = 0, fail = 0;

			while ((queue.Count > 0 || fallback != null) && !masters.ContainsKey("听其自流"))
			{
				if (fail >= 200)
				{
					Log("\n🛑 连续 200 页没有数据，自动停止。");
					break;
				}

				string url;
				if (queue.Count > 0)
				{
					url = queue[0];
					queue.RemoveAt(0);
				}
				else
				{
					url = fallback;
					fallback = null;
				}
				if (string.IsNullOrEmpty(url) || !visited.Add(url)) continue;

				_status.Text = "已深挖 " + visited.Count + " 页 | 四肖 " + masters.Count + " 人";

				string p = await FetchAsync(url);
				if (p == null)
				{
					fail++;
					fallback ??= NextIdUrl(url);
					continue;
				}

				string text = StripTags(p);
				List<int> qis = PatQi.Matches(text).Select(x => int.TryParse(x.Groups[1].Value, out int v) ? v : 0).Where(v => v > 0).ToList();
				if (qis.Count > 0) maxQi = Math.Max(maxQi, qis.Max());

				List<(int qi, string name, string z)> found = new();
				foreach (Match m in PatDetail.Matches(text))
				{
					found.Add((int.TryParse(m.Groups[1].Value, out int q) ? q : 0, m.Groups[2].Value.Trim(), m.Groups[3].Value));
				}
				if (found.Count == 0)
				{
					foreach (Match m in PatData2.Matches(text)) found.Add((0, m.Groups[1].Value.Trim(), m.Groups[2].Value));
				}

				bool any = false;
				foreach ((int qi, string name, string z) in found)
				{
					string nm = name.Trim('〖', '〗', '【', '】');
					if (nm.Length < 2) continue;
					if (nm is "上一篇" or "下一篇" or "文章" or "预测" or "精准" or "本期" or "上期" or "点击" or "五肖" or "四肖" or "三肖") continue;
					if (targetQi > 0 && qi != targetQi) continue;
					if (z.Length != 4) continue;

					any = true;
					fail = 0;
					if (!masters.TryGetValue(nm, out var old))
					{
						masters[nm] = (qi, z);
						Log("✅ [四肖] " + nm + " : 【" + z + "】");
					}
					else if (qi > old.qi)
					{
						masters[nm] = (qi, z);
						Log("🔄 [四肖] " + nm + " 更新至第" + qi + "期");
					}
				}

				// 兜底：文本里出现「听其自流」
				if (text.Contains("听其自流") && !masters.ContainsKey("听其自流"))
				{
					int idx = text.IndexOf("听其自流", StringComparison.Ordinal);
					string snippet = idx + 150 <= text.Length ? text.Substring(idx, 150) : text.Substring(idx);
					Match fb = Regex.Match(snippet, "[鼠牛虎兔龙蛇马羊猴鸡狗猪]{4}");
					if (fb.Success)
					{
						if (targetQi > 0)
						{
							if (qis.Contains(targetQi))
							{
								masters["听其自流"] = (targetQi, fb.Value);
								Log("🔨 暴力提取 [四肖] 听其自流 : 【" + fb.Value + "】");
								any = true;
							}
						}
						else
						{
							masters["听其自流"] = (maxQi, fb.Value);
							Log("🔨 暴力提取 [四肖] 听其自流 : 【" + fb.Value + "】");
							any = true;
						}
					}
				}

				if (!any) fail++;

				if (masters.ContainsKey("听其自流"))
				{
					Log("\n🛑 已收录【听其自流】，停止深挖！");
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

			if (masters.Count == 0)
			{
				Log("\n❌ 未能提取到任何四肖数据。");
				return;
			}

			// ===== 统计 =====
			List<string> detail = new() { "【四肖数据明细】" };
			Dictionary<char, int> cnt = new();
			foreach (char c in Zodiac) cnt[c] = 0;

			foreach (KeyValuePair<string, (int qi, string z)> kv in masters.OrderBy(x => x.Key, StringComparer.Ordinal))
			{
				detail.Add(kv.Value.qi > 0
					? "[" + kv.Key + "] (第" + kv.Value.qi + "期): " + kv.Value.z
					: "[" + kv.Key + "]: " + kv.Value.z);
				foreach (char c in kv.Value.z) if (cnt.ContainsKey(c)) cnt[c]++;
			}

			List<string> stats = new()
			{
				"\n🏆 第 " + maxQi + " 期 四肖 统计结果 (共 " + masters.Count + " 人)",
				"统计结果:"
			};

			foreach (IGrouping<int, char> g in cnt.Where(x => x.Value > 0)
				.GroupBy(x => x.Value).OrderBy(g2 => g2.Key))
			{
				List<char> zs = g.ToList();
				stats.Add("【" + g.Key + "次】:" + string.Join(",", zs) + ",(共" + zs.Count + "个)");
			}

			int total = masters.Count;
			stats.Add("\n📊 【四肖出场概率】");
			stats.Add("(12选4,理论命中率 33.33%)\n");

			var list = cnt.Select(kv => new
			{
				z = kv.Key,
				count = kv.Value,
				prob = total > 0 ? kv.Value * 100.0 / total : 0
			}).OrderByDescending(x => x.count).ToList();

			HashSet<char> stars = list.OrderBy(x => Math.Abs(x.prob - 33.33)).Take(3).Select(x => x.z).ToHashSet();

			foreach (var it in list)
			{
				double diff = Math.Abs(it.prob - 33.33);
				stats.Add(it.z + " : " + it.prob.ToString("0.0") + "% (" + it.count + "次) | 距33.33%差 "
					+ diff.ToString("0.0") + "%" + (stars.Contains(it.z) ? " ⭐⭐⭐⭐⭐" : ""));
			}

			stats.Add("\n(共验证了 " + total + " 个大师,总频次 " + cnt.Values.Sum() + " 次)");

			string statsText = string.Join("\n", stats);
			_last = string.Join("\n", detail) + "\n" + statsText;
			try
			{
				await Clipboard.SetTextAsync(_last);
			}
			catch
			{
			}

			Log("\n" + new string('=', 20));
			Log(statsText);
			Log(new string('=', 20));
			Log("全部明细和统计已复制！");

			_status.Text = "✓ 成功提取 " + total + " 人（已复制）";
			_status.TextColor = Color.FromArgb("#34C759");
		}
		catch (OperationCanceledException)
		{
			Log("\n已停止。");
		}
		catch (Exception ex)
		{
			Log("\n出错了：" + ex.Message);
		}
		finally
		{
			_cts?.Dispose();
			_cts = null;
			_run.IsEnabled = true;
		}
	}

	private static string NextIdUrl(string url)
	{
		Match m = Regex.Match(url, @"id=(\d+)");
		if (!m.Success) return null;
		int next = int.Parse(m.Groups[1].Value) - 1;
		Uri u = new(url);
		return u.Scheme + "://" + u.Host + "/article/show.aspx?id=" + next;
	}
}
