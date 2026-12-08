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

namespace QFApp.Pages;

/// <summary>
/// 三/四/五肖统计（由 Pythonista 脚本改写）：
/// 抓列表页 → 逐篇文章解析「【人名】N肖：【生肖】」→ 按人名去重 → 分次数统计（带校验）。
/// </summary>
public class Zodiac345Page : ContentPage
{
	private const string Zodiac = "鼠牛虎兔龙蛇马羊猴鸡狗猪";
	private static readonly string[] BadWords =
	{
		"资料", "公开", "澳门", "提供", "本期", "上期", "点击", "预测", "文章", "更多",
		"查看", "首页", "上一页", "下一页", "记录", "投注", "娱乐", "记住网址", "中特",
		"参赛", "发表", "开奖", "直播"
	};

	private static readonly HttpClient Http = CreateClient();

	private readonly Entry _url = new() { Text = "https://aa.5705755.com/Article/ar_list/id/75/p/1.html", FontSize = 11 };
	private readonly Entry _qi = new() { Text = "340", Keyboard = Keyboard.Numeric, FontSize = 13, HorizontalTextAlignment = TextAlignment.Center };
	private readonly Label _status = new() { Text = "准备就绪", FontSize = 11, TextColor = Color.FromArgb("#8A97A5") };
	private readonly Editor _out = new() { IsReadOnly = true, FontSize = 11, FontFamily = "Menlo", BackgroundColor = Colors.White, HeightRequest = 420 };
	private readonly Picker _kind = new() { Title = "肖数" };
	private readonly Entry _delNo = new() { Placeholder = "删编号，如 1,3,5", FontSize = 12 };
	private readonly Button _run;

	private readonly Dictionary<int, Dictionary<string, string>> _data = new()
	{
		{ 3, new Dictionary<string, string>() },
		{ 4, new Dictionary<string, string>() },
		{ 5, new Dictionary<string, string>() }
	};

	private readonly Dictionary<int, Dictionary<string, int>> _idx = new()
	{
		{ 3, new Dictionary<string, int>() },
		{ 4, new Dictionary<string, int>() },
		{ 5, new Dictionary<string, int>() }
	};

	private readonly Dictionary<int, HashSet<int>> _deleted = new()
	{
		{ 3, new HashSet<int>() },
		{ 4, new HashSet<int>() },
		{ 5, new HashSet<int>() }
	};

	private string _ql = "本期";
	private CancellationTokenSource _cts;

	public Zodiac345Page()
	{
		Title = "三/四/五肖统计";
		BackgroundColor = Color.FromArgb("#EEF4FF");

		VerticalStackLayout root = new() { Spacing = 8, Padding = new Thickness(10) };
		// 标题行：左边文字，右边挂当年生肖图标（随年份变）
		Grid headRow = new() { ColumnSpacing = 8 };
		headRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		headRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		headRow.Add(new Label { Text = "🐲 三/四/五肖统计", FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1F2A36"), VerticalOptions = LayoutOptions.Center }, 0, 0);
		try
		{
			headRow.Add(QFApp.Services.ZodiacIcon.Chip(QFApp.Services.ZodiacIcon.CurrentYear(),
				Color.FromArgb("#E8EFFF"), Color.FromArgb("#1F2A36")), 1, 0);
		}
		catch
		{
		}
		root.Children.Add(headRow);
		root.Children.Add(_url);

		Grid row = new() { ColumnSpacing = 8 };
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = 60 });
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = 80 });
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		row.Add(new Label { Text = "期数", FontSize = 12, VerticalOptions = LayoutOptions.Center }, 0, 0);
		row.Add(_qi, 1, 0);
		Button run = new() { Text = "开始抓取", FontSize = 14, CornerRadius = 8, HeightRequest = 36, BackgroundColor = Color.FromArgb("#5856D6"), TextColor = Colors.White };
		run.Clicked += async delegate { await RunAsync(); };
		row.Add(run, 2, 0);
		_run = run;
		root.Children.Add(row);

		Grid bar = new() { ColumnSpacing = 6 };
		bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		bar.ColumnDefinitions.Add(new ColumnDefinition { Width = 70 });
		bar.Add(_status, 0, 0);
		Button copy = new() { Text = "复制", FontSize = 12, CornerRadius = 8, HeightRequest = 32, BackgroundColor = Color.FromArgb("#34C759"), TextColor = Colors.White };
		copy.Clicked += async delegate
		{
			if ((_out.Text ?? "").Length == 0) { await DisplayAlert("提示", "还没有结果", "好"); return; }
			await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.SetTextAsync(_out.Text);
			_status.Text = "✓ 已复制";
			_status.TextColor = Color.FromArgb("#34C759");
		};
		bar.Add(copy, 1, 0);
		root.Children.Add(bar);

		// 历史统计（含开奖特肖对照）
		Button hist = new() { Text = "📜 历史统计（看特肖有没有中）", FontSize = 12, CornerRadius = 8, HeightRequest = 32, BackgroundColor = Color.FromArgb("#EEF2F6"), TextColor = Color.FromArgb("#1F2A36") };
		hist.Clicked += async delegate
		{
			try { await Navigation.PushAsync(new Zodiac345HistoryPage()); }
			catch
			{
				try { await Navigation.PushModalAsync(new NavigationPage(new Zodiac345HistoryPage())); } catch { }
			}
		};
		root.Children.Add(hist);

		Grid del = new() { ColumnSpacing = 6 };
		del.ColumnDefinitions.Add(new ColumnDefinition { Width = 90 });
		del.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		del.ColumnDefinitions.Add(new ColumnDefinition { Width = 60 });
		del.ColumnDefinitions.Add(new ColumnDefinition { Width = 60 });
		foreach (string s in new[] { "三肖", "四肖", "五肖" }) _kind.Items.Add(s);
		_kind.SelectedIndex = 0;
		del.Add(_kind, 0, 0);
		del.Add(_delNo, 1, 0);
		Button doDel = new() { Text = "删除", FontSize = 12, CornerRadius = 8, HeightRequest = 32, BackgroundColor = Color.FromArgb("#FF3B30"), TextColor = Colors.White };
		doDel.Clicked += async delegate { await DeleteAsync(); };
		del.Add(doDel, 2, 0);
		Button doReset = new() { Text = "恢复", FontSize = 12, CornerRadius = 8, HeightRequest = 32, BackgroundColor = Color.FromArgb("#8E8E93"), TextColor = Colors.White };
		doReset.Clicked += delegate
		{
			int cnt = 3 + _kind.SelectedIndex;
			_deleted[cnt].Clear();
			Render();
			_status.Text = "已恢复";
			_status.TextColor = Color.FromArgb("#34C759");
		};
		del.Add(doReset, 3, 0);
		root.Children.Add(del);

		root.Children.Add(_out);
		Content = new ScrollView { Content = root };
	}

	private static HttpClient CreateClient()
	{
		HttpClient c = new() { Timeout = TimeSpan.FromSeconds(15) };
		c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
			"Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1");
		return c;
	}

	private async Task<string> FetchAsync(string url)
	{
		for (int i = 0; i < 2; i++)
		{
			try
			{
				using HttpResponseMessage r = await Http.GetAsync(url, _cts.Token);
				if (r.IsSuccessStatusCode)
				{
					byte[] raw = await r.Content.ReadAsByteArrayAsync(_cts.Token);
					return Services.XyFanText.DecodeText(raw);
				}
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

	private static string ToText(string html)
	{
		string t = Regex.Replace(html, "(?is)<(script|style).*?</\\1>", " ");
		t = Regex.Replace(t, "(?i)<br\\s*/?>", " ");
		t = Regex.Replace(t, "<[^>]+>", " ");
		t = WebUtility.HtmlDecode(t);
		return Regex.Replace(t, "[\\s\\u3000]+", " ");
	}

	private static List<(string name, string z)> Extract(string text, int cnt)
	{
		List<(string, string)> list = new();
		string cn = cnt == 3 ? "三" : cnt == 4 ? "四" : "五";
		// 【人名】N肖：【生肖】
		Regex cur = new("【([^】]{2,12})】\\s*" + cn + "\\s*肖\\s*[:：]\\s*【\\s*([^】]*?)\\s*】");
		foreach (Match m in cur.Matches(text))
		{
			string n = m.Groups[1].Value.Trim();
			string z = Regex.Replace(m.Groups[2].Value, "\\s+", "");
			if (!Valid(n, z, cnt)) continue;
			if (list.Any(x => x.Item1 == n)) continue;
			list.Add((n, z));
		}
		if (list.Count > 0) return list;

		// 兜底：N肖 后面 60 字内的连续 N 个生肖
		Regex loose = new(cn + "\\s*肖[^" + Zodiac + "]{0,60}([" + Zodiac + "]{" + cnt + "})(?![" + Zodiac + "])");
		foreach (Match m in loose.Matches(text))
		{
			string z = m.Groups[1].Value;
			int pos = text.IndexOf(z, StringComparison.Ordinal);
			string head = pos > 80 ? text.Substring(pos - 80, 80) : (pos > 0 ? text.Substring(0, pos) : "");
			Match nm = Regex.Match(head, "【([^】]{2,12})】");
			string n = nm.Success ? nm.Groups[1].Value.Trim() : "未署名";
			if (!Valid(n, z, cnt)) continue;
			if (list.Any(x => x.Item2 == z)) continue;
			list.Add((n, z));
		}
		return list;
	}

	private static bool Valid(string name, string z, int cnt)
	{
		if (z.Length != cnt) return false;
		if (z.Distinct().Count() != cnt) return false;
		foreach (char c in z) if (!Zodiac.Contains(c)) return false;
		foreach (string bw in BadWords) if (name.Contains(bw)) return false;
		return name.Length >= 2;
	}

	private List<(int idx, string name, string z)> Visible(int cnt)
	{
		List<(int, string, string)> list = new();
		foreach (KeyValuePair<string, string> kv in _data[cnt])
		{
			int idx = _idx[cnt].TryGetValue(kv.Key, out int v) ? v : 0;
			if (idx <= 0 || _deleted[cnt].Contains(idx)) continue;
			list.Add((idx, kv.Key, kv.Value));
		}
		list.Sort((a, b) => a.Item1.CompareTo(b.Item1));
		return list;
	}

	private string StatText(int cnt)
	{
		List<(int idx, string name, string z)> recs = Visible(cnt);
		int total = recs.Count;
		string cn = cnt == 3 ? "三" : cnt == 4 ? "四" : "五";
		if (total == 0) return "📊 " + _ql + " " + cn + "肖｜共 0 人";

		Dictionary<char, int> zc = new();
		foreach (char c in Zodiac) zc[c] = 0;
		foreach (var r in recs) foreach (char c in r.z) if (zc.ContainsKey(c)) zc[c]++;

		int check = zc.Values.Sum();
		bool ok = total * cnt == check;
		double pct = cnt * 100.0 / 12.0;

		List<string> lines = new()
		{
			"📊 " + _ql + " " + cn + "肖｜" + total + "人 理论" + pct.ToString("0.0") + "%",
			"校验 " + total + "×" + cnt + "=" + (total * cnt) + " 实际" + check + " " + (ok ? "✅" : "⚠️")
		};

		foreach (var g in zc.GroupBy(x => x.Value).OrderBy(g2 => g2.Key))
		{
			List<char> zs = g.Select(x => x.Key).ToList();
			lines.Add(g.Key + "次：" + string.Join("、", zs) + "（" + zs.Count + "）");
		}
		return string.Join("\n", lines);
	}

	private void Render()
	{
		List<string> parts = new();
		foreach (int cnt in new[] { 3, 4, 5 }) parts.Add(StatText(cnt));
		_out.Text = string.Join("\n\n", parts);
	}

	private async Task DeleteAsync()
	{
		int cnt = 3 + _kind.SelectedIndex;
		string txt = (_delNo.Text ?? "").Trim();
		if (txt.Length == 0) { await DisplayAlert("提示", "先填要删的编号", "好"); return; }
		int n = 0;
		foreach (Match m in Regex.Matches(txt, "\\d+"))
		{
			if (int.TryParse(m.Value, out int i) && _idx[cnt].Values.Contains(i))
			{
				_deleted[cnt].Add(i);
				n++;
			}
		}
		_delNo.Text = "";
		Render();
		_status.Text = "已删 " + n + " 人（不参与统计）";
		_status.TextColor = Color.FromArgb("#FF3B30");
	}

	private async Task RunAsync()
	{
		if (_cts != null) return;
		string start = (_url.Text ?? "").Trim();
		if (!start.StartsWith("http")) { await DisplayAlert("提示", "网址无效", "好"); return; }

		int qi = int.TryParse((_qi.Text ?? "").Trim(), out int q) ? q : 0;
		_ql = qi > 0 ? qi + "期" : "本期";

		_cts = new CancellationTokenSource();
		_run.IsEnabled = false;
		_out.Text = _ql + " 统计中…";
		foreach (int c in new[] { 3, 4, 5 }) { _data[c].Clear(); _idx[c].Clear(); _deleted[c].Clear(); }

		try
		{
			string tpl = Regex.IsMatch(start, "/p/\\d+\\.html")
				? Regex.Replace(start, "/p/\\d+\\.html", "/p/{0}.html")
				: start.Replace(".html", "/p/{0}.html");

			HashSet<string> seen = new();
			int empty = 0;
			for (int page = 1; page <= 40; page++)
			{
				string listUrl = tpl.Replace("{0}", page.ToString());
				_status.Text = _ql + "｜第 " + page + " 页…";
				string listHtml = await FetchAsync(listUrl);
				if (listHtml == null) continue;

				List<string> urls = new();
				foreach (Match m in Regex.Matches(listHtml, "href=[\"']([^\"']*?/ar_content/[^\"']*?)[\"']", RegexOptions.IgnoreCase))
				{
					string full = new Uri(new Uri(listUrl), WebUtility.HtmlDecode(m.Groups[1].Value)).ToString().Split('?')[0];
					if (!urls.Contains(full)) urls.Add(full);
				}
				if (urls.Count == 0)
				{
					if (++empty >= 2) break;
					continue;
				}
				empty = 0;

				foreach (string u in urls)
				{
					if (!seen.Add(u)) continue;
					string html = await FetchAsync(u);
					if (html == null) continue;
					string text = ToText(html);
					// 按用户要求：只要框里填的那一期，其它期次直接跳过
					if (qi > 0 && !text.Contains(qi.ToString()))
						continue;
					foreach (int c in new[] { 3, 4, 5 })
					{
						foreach ((string name, string z) in Extract(text, c))
						{
							if (_data[c].ContainsKey(name)) continue;
							_data[c][name] = z;
							_idx[c][name] = _idx[c].Count + 1;
						}
					}
					_status.Text = _ql + "｜三" + _data[3].Count + "/四" + _data[4].Count + "/五" + _data[5].Count;
					await Task.Delay(120, _cts.Token);
				}
				await Task.Delay(220, _cts.Token);
			}

			Render();
			if (_data[3].Count + _data[4].Count + _data[5].Count == 0)
			{
				_out.Text = qi > 0
					? (_ql + "：网站上没有找到这一期（或该期还没发布），换个期数或稍后再试")
					: (_ql + " 无数据，检查网址/期数");
				_status.Text = "无数据";
				_status.TextColor = Color.FromArgb("#FF3B30");
				return;
			}

			// 只出统计结果，不列明细（用户要求：三肖/四肖/五肖统计出来时不要明细）
			List<string> all = new();
			foreach (int cnt in new[] { 3, 4, 5 }) all.Add(StatText(cnt));
			string final = string.Join("\n\n", all);
			_out.Text = final;
			try { await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.SetTextAsync(final); } catch { }

			// 按用户要求：统计结果存起来，等开出后对照特肖（历史页里会标 ★）
			string saved = QFApp.Services.Zodiac345Store.Save(_ql, final);

			_status.Text = "✓ " + _ql + " 三" + _data[3].Count + "/四" + _data[4].Count + "/五" + _data[5].Count + " 已复制";
			if (!string.IsNullOrEmpty(saved)) _status.Text += "　已存档";
			_status.TextColor = Color.FromArgb("#34C759");
		}
		catch (OperationCanceledException)
		{
			_status.Text = "已停止";
		}
		catch (Exception ex)
		{
			_out.Text = "出错：" + ex;
		}
		finally
		{
			_cts?.Dispose();
			_cts = null;
			_run.IsEnabled = true;
		}
	}
}
