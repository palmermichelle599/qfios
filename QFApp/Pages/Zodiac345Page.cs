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
	private readonly Label _headLabel = new() { Text = "🐲 三/四/五肖统计", FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#1F2A36"), VerticalOptions = LayoutOptions.Center };
	private readonly Editor _out = new() { IsReadOnly = true, FontSize = 11, FontFamily = "Menlo", BackgroundColor = Colors.White, HeightRequest = 420 };
	private readonly Picker _kind = new() { Title = "肖数" };
	/// <summary>统计类型：三/四/五肖（ar_list 全量）、一肖（多源）、七尾（多源），以及抓取源里自定义的任意类型。</summary>
	private readonly Picker _mode = new() { Title = "统计类型" };
	/// <summary>类型下拉的取值（和 Items 一一对应；空串 = 三/四/五肖）。</summary>
	private readonly List<string> _modeKinds = new() { "", "一肖", "七尾" };
	private bool _rebuildingModes;
	/// <summary>「来源」按钮：展开/收起多选；多源模式下才显示。</summary>
	private readonly Button _srcBtn = new() { Text = "来源：", FontSize = 11, CornerRadius = 8, HeightRequest = 32, BackgroundColor = Color.FromArgb("#EEF2F6"), TextColor = Color.FromArgb("#1F2A36") };
	/// <summary>「⚙ 抓取源」：打开管理页（新增/编辑/测试/AI 配规则）。</summary>
	private readonly Button _srcMgrBtn = new() { Text = "⚙ 抓取源", FontSize = 11, CornerRadius = 8, HeightRequest = 32, BackgroundColor = Color.FromArgb("#EAF1FF"), TextColor = Color.FromArgb("#1B3A8B") };
	private readonly VerticalStackLayout _srcPanel = new() { Spacing = 2, IsVisible = false };
	private readonly List<(ScrapeRule rule, CheckBox box)> _srcChecks = new();
	private Grid _delRow;
	private readonly Entry _delNo = new() { Placeholder = "删编号，如 1,3,5", FontSize = 12 };
	private readonly Button _run;
	/// <summary>
	/// 抓取进度卡（手动模式）：三肖/四肖/五肖按「第 N/40 页」，一肖/七尾按「第 i/n 个来源」。
	/// 和查询/统计/方案用同一张 CalcProgressCard，暂停靠 XyProgress.Paused + 循环里的
	/// XyProgress.Checkpoint() 真的停，中断靠 CTS + Checkpoint 抛异常真的断。
	/// </summary>
	private CalcProgressCard _calcCard;
	private int _pageNo;
	/// <summary>三四五肖列表页上限：源码列表地址 /p/{0}.html 从 1 翻到 40。</summary>
	private const int MaxListPages = 40;
	private int _srcDone;
	private int _srcTotal;
	/// <summary>多源（一肖/七尾）最近一次的结果，重绘统计时要用。</summary>
	private MultiStatResult _last;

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

	private VerticalStackLayout _advPanel;

	public Zodiac345Page()
	{
		Title = "在线抓取统计";
		BackgroundColor = Color.FromArgb("#EEF4FF");

		VerticalStackLayout root = new() { Spacing = 8, Padding = new Thickness(10) };
		// 标题行：左边文字，右边挂当年生肖图标（随年份变）
		Grid headRow = new() { ColumnSpacing = 8 };
		headRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		headRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		headRow.Add(_headLabel, 0, 0);		try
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
		_mode.Items.Add("一肖（多源）");
		_mode.Items.Add("七尾（多源）");
		_mode.SelectedIndex = 0;
		modeRow.Add(_mode, 1, 0);
		root.Children.Add(modeRow);

		// 多源模式：来源多选（勾选要合并统计的站点/专栏）+ 抓取源管理入口
		_srcBtn.Clicked += delegate { _srcPanel.IsVisible = !_srcPanel.IsVisible; };
		_srcMgrBtn.Clicked += async delegate { await OpenSourceManagerAsync(); };
		Grid srcRow = new() { ColumnSpacing = 6 };
		srcRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		srcRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		srcRow.Add(_srcBtn, 0, 0);
		srcRow.Add(_srcMgrBtn, 1, 0);
		root.Children.Add(srcRow);
		root.Children.Add(_srcPanel);

		root.Children.Add(_url);

		Grid row = new() { ColumnSpacing = 8 };
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = 60 });
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		row.Add(new Label { Text = "期数", FontSize = 12, VerticalOptions = LayoutOptions.Center }, 0, 0);
		row.Add(_qi, 1, 0);
		root.Children.Add(row);
		Button run = new() { Text = "▶ 开始抓取（在线）", FontSize = 15, FontAttributes = FontAttributes.Bold, CornerRadius = 10, HeightRequest = 46, BackgroundColor = Color.FromArgb("#5856D6"), TextColor = Colors.White };
		run.Clicked += async delegate { await RunAsync(); };
		_run = run;
		root.Children.Add(run);

		// 高级 / 手动（默认收起）：手动网址、抓取源管理、删除号码都在这里
		Button advToggle = new() { Text = "⚙ 高级 / 手动 ▾", FontSize = 11, CornerRadius = 8, HeightRequest = 30, HorizontalOptions = LayoutOptions.Start, BackgroundColor = Color.FromArgb("#EEF2F6"), TextColor = Color.FromArgb("#1F2A36") };
		VerticalStackLayout advPanel = new() { Spacing = 6, IsVisible = false };
		advToggle.Clicked += delegate
		{
			advPanel.IsVisible = !advPanel.IsVisible;
			advToggle.Text = advPanel.IsVisible ? "⚙ 高级 / 手动 ▴" : "⚙ 高级 / 手动 ▾";
		};
		advPanel.Children.Add(new Label { Text = "手动网址（可选；默认用抓取源里的网址）", FontSize = 10.5F, TextColor = Color.FromArgb("#8A97A5") });
		advPanel.Children.Add(_url);
		advPanel.Children.Add(_srcMgrBtn);
		_advPanel = advPanel;
		root.Children.Add(advToggle);
		root.Children.Add(advPanel);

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

		// 抓取进度（和查询/统计/方案同一张卡）：进度条 + 暂停/继续 + 中断；
		// 中断后结果区固定写「已中断：已抓 N/M 页」（三四五肖）或「已中断：已抓 i/n 个来源」（一肖/七尾）。
		_calcCard = new CalcProgressCard();
		_calcCard.Interrupted += delegate { try { _cts?.Cancel(); } catch { } };
		root.Children.Add(_calcCard);

		// 历史统计（含开奖特肖对照）
		Button hist = new() { Text = "📜 历史统计（看特肖有没有中）", FontSize = 12, CornerRadius = 8, HeightRequest = 32, BackgroundColor = Color.FromArgb("#EEF2F6"), TextColor = Color.FromArgb("#1F2A36") };
		hist.Clicked += async delegate
		{
			try { await Navigation.PushAsync(new Zodiac345HistoryPage()); }
			catch
			{
				try { await Navigation.PushModalAsync(QFApp.Services.UiPerf.Modal(new NavigationPage(new Zodiac345HistoryPage()))); } catch { }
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
		_delRow = del;
		if (_advPanel != null) _advPanel.Children.Add(del); else root.Children.Add(del);

		root.Children.Add(_out);
		Content = new ScrollView { Content = root };

		_mode.SelectedIndexChanged += delegate { if (!_rebuildingModes) ApplyMode(); };
		ApplyMode();
	}

	/// <summary>当前类型：空 = 三/四/五肖；其它 = 抓取源里定义的 Kind（一肖 / 七尾 / 自定义）。</summary>
	private string CurrentKind
	{
		get
		{
			int i = _mode.SelectedIndex;
			return i >= 0 && i < _modeKinds.Count ? _modeKinds[i] : "";
		}
	}

	private bool IsMultiMode => CurrentKind.Length > 0;

	/// <summary>
	/// 按抓取源里现有的 Kind 重建类型下拉（内置固定 一肖/七尾，自定义类型追加在后面），
	/// 尽量保持当前选择。抓取源管理页保存后返回这里就会刷新。
	/// </summary>
	/// <summary>统计类型：后台读 ScrapeRuleStore（可能读盘），回主线程只重建 Picker。</summary>
	private void RefreshModeList()
	{
		string keep = CurrentKind;
		_ = System.Threading.Tasks.Task.Run(delegate
		{
			List<string> kinds = new List<string> { "", "一肖", "七尾" };
			try
			{
				foreach (ScrapeRule r in ScrapeRuleStore.Current)
				{
					if (r == null || string.IsNullOrEmpty(r.Kind)) continue;
					if (!kinds.Contains(r.Kind)) kinds.Add(r.Kind);
				}
			}
			catch { }
			Dispatcher.DispatchSafe("生肖345页·统计类型", delegate { ApplyModeKinds(kinds, keep); });
		});
	}

	/// <summary>主线程：只做 Picker 重建（数据已由 RefreshModeList 后台算好）。</summary>
	private void ApplyModeKinds(List<string> kinds, string keep)
	{
		int oldIndex = _mode.SelectedIndex;
		_rebuildingModes = true;
		try
		{
			_modeKinds.Clear();
			_modeKinds.AddRange(kinds);
			_mode.Items.Clear();
			foreach (string k in kinds)
				_mode.Items.Add(k.Length == 0 ? "三/四/五肖（ar_list）" : k + "（多源）");
			int idx = kinds.IndexOf(keep);
			_mode.SelectedIndex = idx >= 0 ? idx : 0;
		}
		finally
		{
			_rebuildingModes = false;
		}
		if (_mode.SelectedIndex != oldIndex) ApplyMode();
	}

	private async Task OpenSourceManagerAsync()
	{
		try
		{
			await Navigation.PushAsync(new ScrapeSourcePage());
		}
		catch
		{
			try { await Navigation.PushModalAsync(QFApp.Services.UiPerf.Modal(new NavigationPage(new ScrapeSourcePage()))); } catch { }
		}
	}

	protected override void OnAppearing()
	{
		long __uiT = QFApp.Services.UiPerf.Begin();
		base.OnAppearing();
		try
		{
			RefreshModeList();
			if (IsMultiMode) RebuildSources();
		}
		catch
		{
		}
		QFApp.Services.UiPerf.End("生肖345页", __uiT);
	}

	/// <summary>切换类型：换数据源、换来源清单、换删除行可见性，清空旧结果。</summary>
	private void ApplyMode()
	{
		bool multi = IsMultiMode;
		// 换类型/清空时收起上一次的进度卡，并清掉可能残留的暂停/中断标记
		try
		{
			XyProgress.ResetCancel();
			XyProgress.SetPaused(false);
		}
		catch
		{
		}
		if (_calcCard != null) _calcCard.Hide();
		try
		{
			_kind.IsEnabled = !multi;
			_kind.SelectedIndex = 0;
			_url.IsVisible = !multi;
			_qi.Placeholder = multi ? "期号，如 343（留空=各源最新一期）" : "留空=抓到底";
			_delRow.IsVisible = !multi;
		}
		catch
		{
		}

		if (!multi)
		{
			Title = "三/四/五肖统计";
			_headLabel.Text = "🐲 三/四/五肖统计";
			_url.Text = Default345Url;
			_srcBtn.IsVisible = false;
			_srcPanel.IsVisible = false;
			_status.Text = "准备就绪";
			_status.TextColor = Color.FromArgb("#8A97A5");
			_out.Text = "";
			return;
		}

		RebuildSources();
		string kind = CurrentKind;
		if (kind == "一肖")
		{
			Title = "一肖统计（多源）";
			_headLabel.Text = "🎯 一肖统计（多源）";
		}
		else if (kind == "七尾")
		{
			Title = "尾数统计（七尾·多源）";
			_headLabel.Text = "🔢 尾数统计（七尾·多源）";
		}
		else
		{
			// 自定义类型：标题跟 Kind 走，结果按 (?<value>) 抓到的文本分组计数
			Title = kind + "统计（多源）";
			_headLabel.Text = "📊 " + kind + "统计（多源）";
		}
		_status.Text = "来源：" + SourceScraper.RulesOf(kind).Count + " 个（可多选）";
		_status.TextColor = Color.FromArgb("#8A97A5");
		_out.Text = kind + "模式：先选来源（默认全部），再填期号（留空=各源最新一期），点「开始抓取」。\n"
			+ "只统计框里填的那一期；结果按来源分组显示每条来源贡献多少条。";
	}

	/// <summary>按当前类型重建来源勾选清单（全部默认勾选）。</summary>
	/// <summary>来源清单：后台读 ScrapeRuleStore/SourceScraper（可能读盘），回主线程只重建控件。</summary>
	private void RebuildSources()
	{
		string kind = CurrentKind;
		if (kind.Length == 0)
		{
			_srcChecks.Clear();
			_srcPanel.Children.Clear();
			_srcBtn.IsVisible = false;
			_srcPanel.IsVisible = false;
			return;
		}
		_ = System.Threading.Tasks.Task.Run(delegate
		{
			List<ScrapeRule> rules = null;
			try { rules = SourceScraper.RulesOf(kind); } catch { }
			Dispatcher.DispatchSafe("生肖345页·来源清单", delegate
			{
				try { BuildSourcesFrom(kind, rules ?? new List<ScrapeRule>()); } catch { }
			});
		});
	}

	/// <summary>主线程：只建来源勾选控件（rules 已由 RebuildSources 后台取好）。</summary>
	private void BuildSourcesFrom(string kind, List<ScrapeRule> rules)
	{
		_srcChecks.Clear();
		_srcPanel.Children.Clear();

		if (kind.Length == 0)
		{
			_srcBtn.IsVisible = false;
			_srcPanel.IsVisible = false;
			return;
		}
		_srcBtn.IsVisible = true;
		_srcPanel.IsVisible = false;

		Grid tools = new() { ColumnSpacing = 6 };
		tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		tools.Add(new Label { Text = kind + "来源（勾选后合并统计）", FontSize = 10.5F, TextColor = Color.FromArgb("#8A97A5"), VerticalOptions = LayoutOptions.Center }, 0, 0);
		Button all = new() { Text = "全选", FontSize = 10.5F, HeightRequest = 28, Padding = new Thickness(8, 0), CornerRadius = 6, BackgroundColor = Color.FromArgb("#EAF1FF"), TextColor = Color.FromArgb("#1B3A8B") };
		Button none = new() { Text = "全不选", FontSize = 10.5F, HeightRequest = 28, Padding = new Thickness(8, 0), CornerRadius = 6, BackgroundColor = Color.FromArgb("#F1F3F5"), TextColor = Color.FromArgb("#6B7A8A") };
		tools.Add(all, 1, 0);
		tools.Add(none, 2, 0);
		_srcPanel.Children.Add(tools);


		foreach (ScrapeRule rule in rules)
		{
			CheckBox cb = new() { IsChecked = true, VerticalOptions = LayoutOptions.Center };
			cb.CheckedChanged += delegate { UpdateSrcButton(); };
			HorizontalStackLayout row = new() { Spacing = 4 };
			row.Children.Add(cb);
			row.Children.Add(new Label { Text = rule.Name, FontSize = 11, TextColor = Color.FromArgb("#1F2A36"), VerticalOptions = LayoutOptions.Center });
			_srcPanel.Children.Add(row);
			_srcChecks.Add((rule, cb));
		}
		all.Clicked += delegate
		{
			foreach (var it in _srcChecks) it.box.IsChecked = true;
			UpdateSrcButton();
		};
		none.Clicked += delegate
		{
			foreach (var it in _srcChecks) it.box.IsChecked = false;
			UpdateSrcButton();
		};
		UpdateSrcButton();
	}

	private void UpdateSrcButton()
	{
		int total = _srcChecks.Count;
		int sel = _srcChecks.Count(x => x.box.IsChecked);
		_srcBtn.Text = "来源：已选 " + sel + "/" + total + (sel == total && total > 0 ? "（全部）" : "") + " ▾";
	}

	/// <summary>
	/// 期号输入：接受 343 / 343期 / 第343期 / 2026-343 / 2026年343期。
	/// 返回 343（1~999）；有 20xx 年份时带出 year。留空返回 0（=各源最新一期）。
	/// </summary>
	private static int ParsePeriodInput(string text, out int year)
	{
		year = 0;
		if (string.IsNullOrEmpty(text)) return 0;
		MatchCollection ms = Regex.Matches(text, @"\d+");
		if (ms.Count == 0) return 0;
		int period = 0;
		foreach (Match m in ms)
		{
			string s = m.Value;
			if (s.Length >= 4 && s.StartsWith("20", StringComparison.Ordinal))
			{
				if (int.TryParse(s.Substring(0, 4), out int y) && y >= 2000 && y <= 2099)
				{
					year = y;
					s = s.Length > 4 ? s.Substring(4) : "";
				}
			}
			if (s.Length == 0) continue;
			if (int.TryParse(s, out int p) && p > 0)
			{
				if (p > 999) p = p % 1000;
				if (p > 0) period = p;
			}
		}
		return period;
	}

	private static string PeriodLabel(int period, int year)
	{
		if (period <= 0) return "最新";
		return (year > 0 ? year + "年" : "") + period + "期";
	}

	/// <summary>解析 SourceScraper 的进度行「来源 3/8：xxx」→ (3, 8)，给进度卡算 i/n。</summary>
	private static bool TryParseSourceProgress(string s, out int i, out int n)
	{
		i = 0;
		n = 0;
		if (string.IsNullOrEmpty(s)) return false;
		Match m = Regex.Match(s, @"来源\s*(\d+)\s*/\s*(\d+)");
		if (!m.Success) return false;
		int.TryParse(m.Groups[1].Value, out i);
		int.TryParse(m.Groups[2].Value, out n);
		return i > 0 && n > 0;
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
		if (IsMultiMode)
		{
			_out.Text = MultiStatText();
			return;
		}
		List<string> parts = new();
		foreach (int cnt in new[] { 3, 4, 5 }) parts.Add(StatText(cnt));
		_out.Text = string.Join("\n\n", parts);
	}

	/// <summary>多源（一肖/七尾）结果：只保留统计与一行汇总，由 SourceStatsFormat 统一排版。</summary>
	private string MultiStatText()
	{
		return _last == null ? "" : SourceStatsFormat.Build(_last);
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
		if (IsMultiMode) await RunMultiAsync();
		else await Run345Async();
	}

	/// <summary>
	/// 多源模式（一肖 / 七尾）：勾选的来源逐个抓，合并统计；
	/// 期号只认框里填的那一期（留空时才用各源最新一期，并在结果里写明）。
	/// </summary>
	private async Task RunMultiAsync()
	{
		if (_cts != null) return;
		string kind = CurrentKind;
		int year;
		int period = ParsePeriodInput(_qi.Text, out year);
		_ql = PeriodLabel(period, year);

		List<ScrapeRule> rules = _srcChecks.Where(x => x.box.IsChecked).Select(x => x.rule).ToList();
		if (rules.Count == 0)
		{
			await DisplayAlert("提示", "先在「来源」里勾选至少一个来源", "好");
			return;
		}

		_cts = new CancellationTokenSource();
		_run.IsEnabled = false;
		_last = null;
		_out.Text = _ql + " " + kind + "：开始抓取（" + rules.Count + " 个来源）…";
		_status.TextColor = Color.FromArgb("#8A97A5");

		// 进度卡：手动模式，总数 = 勾选的来源数（进度行是「来源 i/n」，抓到哪儿一目了然）
		_srcTotal = rules.Count;
		_srcDone = 0;
		_calcCard.StartManual(kind + "抓取");
		_calcCard.SetManual("已抓 0/" + _srcTotal + " 个来源", 0);

		try
		{
			Progress<string> progress = new(delegate (string s)
			{
				try
				{
					_status.Text = s;
					int i, n;
					if (TryParseSourceProgress(s, out i, out n))
					{
						_srcTotal = n;
						if (i - 1 > _srcDone) _srcDone = i - 1;
					}
					_calcCard.SetManual("已抓 " + _srcDone + "/" + _srcTotal + " 个来源 · " + (s ?? "").Trim(),
						_srcTotal > 0 ? _srcDone / (double)_srcTotal : -1);
				}
				catch
				{
				}
			});
			MultiStatResult r = await SourceScraper.FetchAsync(rules, period, progress, _cts.Token);
			_last = r;
			_srcDone = _srcTotal;

			if (!string.IsNullOrEmpty(r.Error))
			{
				_out.Text = "❌ " + kind + "抓取失败：\n" + r.Error;
				_status.Text = "抓取失败";
				_status.TextColor = Color.FromArgb("#FF3B30");
				_calcCard.Finish("抓取失败 · 已抓 " + _srcDone + "/" + _srcTotal + " 个来源");
				await DisplayAlert(kind + "抓取失败", r.Error, "好");
				return;
			}

			_ql = r.PeriodLabel.Length > 0 ? r.PeriodLabel : _ql;
			string text = MultiStatText();
			_out.Text = text;

			int rows = r.RowCount(r.Period);
			int fails = r.FailCount(r.Period);
			if (rows == 0)
			{
				if (fails > 0)
				{
					_status.Text = "0 条成功（解析失败 " + fails + " 条）";
					_status.TextColor = Color.FromArgb("#FF3B30");
					await DisplayAlert("没有抓到" + kind,
						_ql + " 的 " + kind + " 全部解析失败（" + fails + " 个），结果区只保留失败条数。", "好");
				}
				else
				{
					// 这一期还没发布：归到「没有第 N 期」，不是失败
					_status.Text = "没有第 " + r.Period + " 期";
					_status.TextColor = Color.FromArgb("#FF3B30");
					await DisplayAlert("没有第 " + r.Period + " 期",
						string.IsNullOrEmpty(r.MissingPeriodNote) ? "这些来源里没有第 " + r.Period + " 期。" : r.MissingPeriodNote, "好");
				}
				_calcCard.Finish("抓取结束 · 已抓 " + _srcDone + "/" + _srcTotal + " 个来源");
				return;
			}

			try { await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.SetTextAsync(text); } catch { }

			// 一肖/七尾各自一个文件名前缀，和三肖/四肖/五肖的存档混不起来（同目录 XY\三肖统计\）
			string saved = Zodiac345Store.Save(_ql, text, kind);

			_status.Text = "✓ " + _ql + " " + kind + " " + rows + " 条";
			if (fails > 0) _status.Text += "（失败 " + fails + "）";
			int brokenCount = r.Sources.Count(x => !string.IsNullOrEmpty(x.Error));
			if (brokenCount > 0) _status.Text += "（" + brokenCount + " 个源打不开）";
			_status.Text += "　已复制";
			if (!string.IsNullOrEmpty(saved)) _status.Text += "　已存档";
			_status.TextColor = fails > 0 ? Color.FromArgb("#E5A000") : Color.FromArgb("#34C759");
			_calcCard.Finish("抓取完成 · 已抓 " + _srcDone + "/" + _srcTotal + " 个来源 · " + rows + " 条");

			if (fails > 0)
			{
				await DisplayAlert(kind + "抓取完成（有失败）",
					"成功 " + rows + " 条，解析失败 " + fails + " 个。", "好");
			}
			else
			{
				List<SourceResult> broken = r.Sources.Where(x => !string.IsNullOrEmpty(x.Error)).ToList();
				if (broken.Count > 0)
				{
					List<string> msg = new();
					foreach (SourceResult s in broken) msg.Add(s.Name + "：" + s.Error + "\n地址：" + s.Url);
					await DisplayAlert("有 " + broken.Count + " 个来源没打开", string.Join("\n\n", msg), "好");
				}
			}
		}
		catch (OperationCanceledException)
		{
			_status.Text = "已中断";
			_status.TextColor = Color.FromArgb("#E5A000");
			_calcCard.SetManual("已抓 " + _srcDone + "/" + _srcTotal + " 个来源",
				_srcTotal > 0 ? _srcDone / (double)_srcTotal : 0);
			_calcCard.MarkInterrupted();
			_out.Text = _calcCard.StatusText;
		}
		catch (Exception ex)
		{
			_out.Text = "❌ " + kind + "抓取出错：\n" + ex.GetType().Name + "：" + ex.Message;
			_status.Text = "抓取出错";
			_status.TextColor = Color.FromArgb("#FF3B30");
			_calcCard.Finish("抓取出错");
			await DisplayAlert(kind + "抓取出错", ex.GetType().Name + "：" + ex.Message, "好");
		}
		finally
		{
			if (_calcCard.IsWorking) _calcCard.Finish("抓取结束");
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

		int qiYear;
		int qi = ParsePeriodInput(_qi.Text, out qiYear);
		_ql = qi > 0 ? PeriodLabel(qi, qiYear) : "本期";

		_cts = new CancellationTokenSource();
		_run.IsEnabled = false;
		_out.Text = _ql + " 统计中…";
		foreach (int c in new[] { 3, 4, 5 }) { _data[c].Clear(); _idx[c].Clear(); _deleted[c].Clear(); }

		// 进度卡：手动模式，总数 = 列表页上限 40（源码列表地址 /p/{0}.html 从 1 翻到 40）
		_pageNo = 0;
		_calcCard.StartManual("三/四/五肖抓取");
		_calcCard.SetManual("第 0/" + MaxListPages + " 页", 0);

		try
		{
			string tpl = Regex.IsMatch(start, "/p/\\d+\\.html")
				? Regex.Replace(start, "/p/\\d+\\.html", "/p/{0}.html")
				: start.Replace(".html", "/p/{0}.html");

			HashSet<string> seen = new();
			int empty = 0;
			for (int page = 1; page <= MaxListPages; page++)
			{
				XyProgress.Checkpoint();   // 暂停：停在这里等；中断：抛 OperationCanceledException
				_pageNo = page;
				string listUrl = tpl.Replace("{0}", page.ToString());
				_status.Text = _ql + "｜第 " + page + " 页…";
				_calcCard.SetManual("第 " + page + "/" + MaxListPages + " 页 · 三" + _data[3].Count
					+ "/四" + _data[4].Count + "/五" + _data[5].Count, (page - 1) / (double)MaxListPages);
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
					XyProgress.Checkpoint();   // 每篇文章之间也检查（暂停/中断在这里停）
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
					_calcCard.SetManual("第 " + page + "/" + MaxListPages + " 页 · 三" + _data[3].Count
						+ "/四" + _data[4].Count + "/五" + _data[5].Count, (page - 1) / (double)MaxListPages);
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
				_calcCard.Finish("抓取结束 · 无数据");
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
			_calcCard.Finish("抓取完成 · 已抓 " + _pageNo + "/" + MaxListPages + " 页 · 三"
				+ _data[3].Count + "/四" + _data[4].Count + "/五" + _data[5].Count);
		}
		catch (OperationCanceledException)
		{
			// 暂停中点中断 / 点中断：内核不再往下抓，结果区固定写「已中断：已抓 N/M 页」
			_status.Text = "已中断";
			_status.TextColor = Color.FromArgb("#E5A000");
			_calcCard.SetManual("已抓 " + _pageNo + "/" + MaxListPages + " 页 · 三" + _data[3].Count
				+ "/四" + _data[4].Count + "/五" + _data[5].Count, _pageNo / (double)MaxListPages);
			_calcCard.MarkInterrupted();
			_out.Text = _calcCard.StatusText;
		}
		catch (Exception ex)
		{
			_out.Text = "出错：" + ex;
		}
		finally
		{
			if (_calcCard.IsWorking) _calcCard.Finish("抓取结束");
			_cts?.Dispose();
			_cts = null;
			_run.IsEnabled = true;
		}
	}
}
