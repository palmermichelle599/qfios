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

	/// <summary>三四五肖默认列表地址（一肖模式的地址来自 ScrapeRule，不在这里写）。</summary>
	private const string Default345Url = "https://aa.5705755.com/Article/ar_list/id/75/p/1.html";
	/// <summary>删除/恢复下拉的序号 → 肖数（1 = 一肖）。</summary>
	private static readonly int[] KindValues = { 3, 4, 5, 1 };

	private readonly Entry _url = new() { Text = Default345Url, FontSize = 11 };
	private readonly Entry _qi = new() { Text = "", Placeholder = "留空=最新", Keyboard = Keyboard.Numeric, FontSize = 13, HorizontalTextAlignment = TextAlignment.Center };
	private readonly Label _status = new() { Text = "准备就绪", FontSize = 11, TextColor = Color.FromArgb("#8A97A5") };
	private readonly Editor _out = new() { IsReadOnly = true, FontSize = 11, FontFamily = "Menlo", BackgroundColor = Colors.White, HeightRequest = 420 };
	private readonly Picker _kind = new() { Title = "肖数" };
	/// <summary>统计类型：三/四/五肖（ar_list 全量）或 一肖（澳门①肖中特）。</summary>
	private readonly Picker _mode = new() { Title = "统计类型" };
	private readonly Entry _delNo = new() { Placeholder = "删编号，如 1,3,5", FontSize = 12 };
	private readonly Button _run;
	/// <summary>一肖那一次的完整结果（成功/失败清单），重绘统计时要用。</summary>
	private QFApp.Services.YiXiaoResult _one;

	private readonly Dictionary<int, Dictionary<string, string>> _data = new()
	{
		{ 3, new Dictionary<string, string>() },
		{ 4, new Dictionary<string, string>() },
		{ 5, new Dictionary<string, string>() },
		{ 1, new Dictionary<string, string>() }
	};

	private readonly Dictionary<int, Dictionary<string, int>> _idx = new()
	{
		{ 3, new Dictionary<string, int>() },
		{ 4, new Dictionary<string, int>() },
		{ 5, new Dictionary<string, int>() },
		{ 1, new Dictionary<string, int>() }
	};

	private readonly Dictionary<int, HashSet<int>> _deleted = new()
	{
		{ 3, new HashSet<int>() },
		{ 4, new HashSet<int>() },
		{ 5, new HashSet<int>() },
		{ 1, new HashSet<int>() }
	};

	private string _ql = "本期";
	private CancellationTokenSource _cts;

	public Zodiac345Page()
	{
		Title = "三/四/五/一肖统计";
		BackgroundColor = Color.FromArgb("#EEF4FF");

		VerticalStackLayout root = new() { Spacing = 8, Padding = new Thickness(10) };
		// 标题行：左边文字，右边挂当年生肖图标（随年份变）
		Grid headRow = new() { ColumnSpacing = 8 };
		headRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		headRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		headRow.Add(new Label { Text = "🐲 三/四/五肖 · 一肖统计", FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1F2A36"), VerticalOptions = LayoutOptions.Center }, 0, 0);
		try
		{
			headRow.Add(QFApp.Services.ZodiacIcon.Chip(QFApp.Services.ZodiacIcon.CurrentYear(),
				Color.FromArgb("#E8EFFF"), Color.FromArgb("#1F2A36")), 1, 0);
		}
		catch
		{
		}
		root.Children.Add(headRow);

		// 统计类型：三四五肖（ar_list 全量） / 一肖（澳门①肖中特，源地址来自 ScrapeRule 规则）
		Grid modeRow = new() { ColumnSpacing = 8 };
		modeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = 60 });
		modeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		modeRow.Add(new Label { Text = "类型", FontSize = 12, VerticalOptions = LayoutOptions.Center }, 0, 0);
		_mode.Items.Add("三/四/五肖（ar_list）");
		_mode.Items.Add("一肖（澳门①肖中特）");
		_mode.SelectedIndex = 0;
		modeRow.Add(_mode, 1, 0);
		root.Children.Add(modeRow);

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
		foreach (string s in new[] { "三肖", "四肖", "五肖", "一肖" }) _kind.Items.Add(s);
		_kind.SelectedIndex = 0;
		del.Add(_kind, 0, 0);
		del.Add(_delNo, 1, 0);
		Button doDel = new() { Text = "删除", FontSize = 12, CornerRadius = 8, HeightRequest = 32, BackgroundColor = Color.FromArgb("#FF3B30"), TextColor = Colors.White };
		doDel.Clicked += async delegate { await DeleteAsync(); };
		del.Add(doDel, 2, 0);
		Button doReset = new() { Text = "恢复", FontSize = 12, CornerRadius = 8, HeightRequest = 32, BackgroundColor = Color.FromArgb("#8E8E93"), TextColor = Colors.White };
		doReset.Clicked += delegate
		{
			int cnt = KindOf(_kind.SelectedIndex);
			_deleted[cnt].Clear();
			Render();
			_status.Text = "已恢复";
			_status.TextColor = Color.FromArgb("#34C759");
		};
		del.Add(doReset, 3, 0);
		root.Children.Add(del);

		root.Children.Add(_out);
		Content = new ScrollView { Content = root };

		_mode.SelectedIndexChanged += delegate { ApplyMode(); };
		ApplyMode();
	}

	/// <summary>当前是不是「一肖」模式。</summary>
	private bool IsOneMode => _mode.SelectedIndex == 1;

	/// <summary>切换三/四/五肖 与 一肖：换数据源、换删除下拉、清空旧结果。</summary>
	private void ApplyMode()
	{
		bool one = IsOneMode;
		try
		{
			_kind.IsEnabled = !one;
			_kind.SelectedIndex = one ? 3 : 0;
			_url.IsVisible = !one;
			_qi.Placeholder = one ? "留空=列表最新一期" : "留空=抓到底";
		}
		catch
		{
		}
		if (one)
		{
			string src = QFApp.Services.YiXiaoScraper.SourceUrl;
			_url.Text = src;
			_status.Text = "一肖：源 " + (src.Length > 0 ? src : "（没找到「一肖」抓取规则）");
			_status.TextColor = Color.FromArgb("#8A97A5");
			_out.Text = "一肖模式：填期号（留空 = 列表页最新一期），点「开始抓取」。\n"
				+ "抓 am1x 列表里的全部「①肖中特」条目，按生肖统计被推荐了多少次。";
		}
		else
		{
			_url.Text = Default345Url;
			_status.Text = "准备就绪";
			_status.TextColor = Color.FromArgb("#8A97A5");
			_out.Text = "";
		}
	}

	private static int KindOf(int index)
	{
		return index >= 0 && index < KindValues.Length ? KindValues[index] : 3;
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
		if (IsOneMode)
		{
			_out.Text = OneStatText();
			return;
		}
		List<string> parts = new();
		foreach (int cnt in new[] { 3, 4, 5 }) parts.Add(StatText(cnt));
		_out.Text = string.Join("\n\n", parts);
	}

	/// <summary>
	/// 一肖统计：按「〖N次〗:鼠,牛,…(M码)」版式（和历史页/抓取工具一致），
	/// 附带总条目数、成功/解析失败条数与失败标题清单。
	/// </summary>
	private string OneStatText()
	{
		List<(int idx, string name, string z)> recs = Visible(1);
		int total = recs.Count;
		Dictionary<char, int> zc = new();
		foreach (char c in Zodiac) zc[c] = 0;
		int check = 0;
		foreach (var r in recs)
		{
			foreach (char c in r.z)
			{
				if (!zc.ContainsKey(c)) continue;
				zc[c]++;
				check++;
			}
		}

		List<string> lines = new()
		{
			"📊 " + _ql + " 一肖统计｜共 " + total + " 人",
			"校验 " + total + "×1=" + total + " 实际 " + check + " " + (total == check ? "✅" : "⚠️")
		};
		foreach (var g in zc.GroupBy(x => x.Value).OrderByDescending(g2 => g2.Key))
		{
			List<char> zs = g.Select(x => x.Key).OrderBy(c => Zodiac.IndexOf(c)).ToList();
			lines.Add("〖" + g.Key + "次〗:" + string.Join(",", zs) + ",(" + zs.Count + "码)");
		}

		if (_one != null)
		{
			lines.Add("");
			lines.Add("总条目 " + _one.TargetItemCount + " 条｜成功 " + _one.OkCount + " 条｜解析失败 " + _one.FailCount + " 条");
			if (!string.IsNullOrEmpty(_one.Note)) lines.Add("说明：" + _one.Note);
			if (_one.FailCount > 0)
			{
				lines.Add("⚠ 解析失败 " + _one.FailCount + " 条：");
				for (int i = 0; i < _one.Fails.Count; i++)
				{
					QFApp.Services.YiXiaoFail f = _one.Fails[i];
					lines.Add((i + 1) + ". " + f.Title);
					if (!string.IsNullOrEmpty(f.Url)) lines.Add("   地址：" + f.Url);
					lines.Add("   原因：" + f.Reason);
				}
			}
		}
		return string.Join("\n", lines);
	}

	private async Task DeleteAsync()
	{
		int cnt = KindOf(_kind.SelectedIndex);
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
		if (IsOneMode) await RunOneAsync();
		else await Run345Async();
	}

	/// <summary>一肖模式：am1x 列表 → 该期全部 ①肖中特 → 并发抓详情（失败逐条计数）。</summary>
	private async Task RunOneAsync()
	{
		if (_cts != null) return;
		int period = int.TryParse((_qi.Text ?? "").Trim(), out int q) ? q : 0;
		_ql = period > 0 ? period + "期" : "最新";

		_cts = new CancellationTokenSource();
		_run.IsEnabled = false;
		_one = null;
		_data[1].Clear();
		_idx[1].Clear();
		_deleted[1].Clear();
		_out.Text = _ql + " 一肖：开始抓取…";
		_status.TextColor = Color.FromArgb("#8A97A5");

		try
		{
			Progress<string> progress = new(delegate (string s)
			{
				try { _status.Text = s; } catch { }
			});
			QFApp.Services.YiXiaoResult r = await QFApp.Services.YiXiaoScraper.FetchDetailedAsync(period, progress, _cts.Token);
			_one = r;

			if (!string.IsNullOrEmpty(r.Error))
			{
				_out.Text = "❌ 一肖抓取失败：\n" + r.Error;
				_status.Text = "抓取失败";
				_status.TextColor = Color.FromArgb("#FF3B30");
				await DisplayAlert("一肖抓取失败", r.Error, "好");
				return;
			}

			_ql = r.Period > 0 ? r.Period + "期" : _ql;
			foreach (QFApp.Services.YiXiaoRow row in r.Rows)
			{
				if (string.IsNullOrEmpty(row.Source) || string.IsNullOrEmpty(row.Zodiac)) continue;
				if (_data[1].ContainsKey(row.Source)) continue;
				_data[1][row.Source] = row.Zodiac;
				_idx[1][row.Source] = _idx[1].Count + 1;
			}

			string text = OneStatText();
			_out.Text = text;
			if (r.OkCount == 0)
			{
				_status.Text = "0 条成功（失败 " + r.FailCount + "）";
				_status.TextColor = Color.FromArgb("#FF3B30");
				await DisplayAlert("没有抓到一肖",
					_ql + " 的 " + r.TargetItemCount + " 条「①肖中特」全部解析失败，原因见结果区。", "好");
				return;
			}

			try { await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.SetTextAsync(text); } catch { }

			// 一肖单独一个文件名前缀，和三肖/四肖/五肖的存档混不起来（同目录 XY\三肖统计\）
			string saved = QFApp.Services.Zodiac345Store.Save(_ql, text, "一肖");

			_status.Text = "✓ " + _ql + " 成功 " + r.OkCount + "/" + r.TargetItemCount + " 条";
			if (r.FailCount > 0) _status.Text += "（失败 " + r.FailCount + "）";
			_status.Text += "　已复制";
			if (!string.IsNullOrEmpty(saved)) _status.Text += "　已存档";
			_status.TextColor = r.FailCount > 0 ? Color.FromArgb("#E5A000") : Color.FromArgb("#34C759");

			if (r.FailCount > 0)
			{
				await DisplayAlert("一肖抓取完成（有失败）",
					"成功 " + r.OkCount + " 条，解析失败 " + r.FailCount + " 条。\n失败条目的标题和原因列在结果区（可以上滑看）。", "好");
			}
		}
		catch (OperationCanceledException)
		{
			_status.Text = "已停止";
		}
		catch (Exception ex)
		{
			_out.Text = "❌ 一肖抓取出错：\n" + ex.GetType().Name + "：" + ex.Message;
			_status.Text = "抓取出错";
			_status.TextColor = Color.FromArgb("#FF3B30");
			await DisplayAlert("一肖抓取出错", ex.GetType().Name + "：" + ex.Message, "好");
		}
		finally
		{
			_cts?.Dispose();
			_cts = null;
			_run.IsEnabled = true;
		}
	}

	private async Task Run345Async()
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
