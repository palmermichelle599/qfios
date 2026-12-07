using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

/// <summary>
/// 窗口4 · 号码统计 —— 版式照数据大师：
///   属性输入框（⛶ / ⋮）
///   属性手工选择（可展开）
///   功能选择等（可折叠）：计算方向 ▾ / 期次 ▾ / ☑强制号码
///                        ☑分属性显示 ☑显示码次
///                        功能选择 ▾ / 参数A
///                        参数B / [号码统计] [单属性号码统计] [执行] / [上移] [清除]
///   结果输出框（可展开）
/// </summary>
public class StatsPage : ContentPage
{
	private VerticalStackLayout _root;
	private Border _outBox;
	private static readonly Color PageColor = Color.FromArgb("#F3F5F7");
	private static readonly Color TitleColor = Color.FromArgb("#1F2A36");
	private static readonly Color SubColor = Color.FromArgb("#8A97A5");

	private readonly Editor _input = new Editor { Placeholder = "平五波, 平三波, 平五肖", HeightRequest = 110, FontSize = 13, BackgroundColor = Colors.White };
	private readonly Picker _dir = new Picker { Title = "计算方向", WidthRequest = 110 };
	private readonly Picker _period = new Picker { Title = "期次", WidthRequest = 140 };
	private readonly CheckBox _force = new CheckBox();
	private readonly CheckBox _split = new CheckBox { IsChecked = true };
	private readonly CheckBox _maCi = new CheckBox { IsChecked = true };
	private readonly Picker _func = new Picker { Title = "功能选择", WidthRequest = 150 };
	private readonly Entry _paramA = new Entry { Text = "", Keyboard = Keyboard.Numeric, WidthRequest = 60 };
	private readonly Entry _paramB = new Entry { Keyboard = Keyboard.Numeric, WidthRequest = 60 };
	private readonly Label _out = new Label { FontSize = 12, TextColor = TitleColor, FontFamily = "Menlo", LineHeight = 1.35, LineBreakMode = LineBreakMode.WordWrap };
	private readonly ActivityIndicator _busy = new ActivityIndicator { IsRunning = false, IsVisible = false, Color = Color.FromArgb("#2F6BFF") };
	private readonly ProgressBar _pbar = new ProgressBar { Progress = 0, IsVisible = false, HeightRequest = 4 };
	private readonly Label _hint = new Label { FontSize = 11, TextColor = SubColor };
	private Border _pickPanel;
	private Border _formPanel;

	public StatsPage()
	{
		Title = "号码统计 窗口4";
		BackgroundColor = PageColor;

		VerticalStackLayout root = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(12, 8, 12, 24) };
		

		// 属性输入框
		Border inBox = Card();
		VerticalStackLayout inIn = new VerticalStackLayout { Spacing = 6 };
		Grid inHead = Head("📄 属性输入框", out Button inImp, out Button inEx, out Button inMore);
		inEx.Clicked += delegate { _input.HeightRequest = _input.HeightRequest > 200 ? 110 : 320; };
		inMore.Clicked += delegate { _ = ShowInputMenu(); };
		inImp.Clicked += delegate { _ = LibraryPicker.PickSystemAsync(this, _input, "导入（号码统计）"); };
		inIn.Children.Add(inHead);
		inIn.Children.Add(_input);
		inBox.Content = inIn;
		root.Children.Add(inBox);

		// 属性手工选择
		Border pick = Card();
		VerticalStackLayout pickIn = new VerticalStackLayout { Spacing = 6 };
		Button pickToggle = new Button
		{
			Text = "▦ 属性手工选择   ▾",
			FontSize = 13,
			HeightRequest = 40,
			HorizontalOptions = LayoutOptions.Fill,
			BackgroundColor = Colors.Transparent,
			TextColor = TitleColor
		};
		View pickBody = BuildPickBody();
		pickBody.IsVisible = false;
		pickToggle.Clicked += delegate { pickBody.IsVisible = !pickBody.IsVisible; };
		pickIn.Children.Add(pickToggle);
		pickIn.Children.Add(pickBody);
		pick.Content = pickIn;
		_pickPanel = pick;
		root.Children.Add(pick);

		// 功能选择等
		Border form = Card();
		VerticalStackLayout formIn = new VerticalStackLayout { Spacing = 8 };
		Button formToggle = new Button
		{
			Text = "🎛 功能选择等   ▴",
			FontSize = 13,
			HeightRequest = 36,
			HorizontalOptions = LayoutOptions.Fill,
			BackgroundColor = Colors.Transparent,
			TextColor = TitleColor
		};
		VerticalStackLayout formBody = new VerticalStackLayout { Spacing = 8 };

		Grid r1 = new Grid { ColumnSpacing = 6 };
		r1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		r1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		r1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		r1.Add(F("计算方向", _dir), 0, 0);
		r1.Add(F("期次", _period), 1, 0);
		r1.Add(Cb("强制号码", _force), 2, 0);
		formBody.Children.Add(r1);

		Grid r2 = new Grid { ColumnSpacing = 6 };
		r2.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		r2.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		r2.Add(Cb("分属性显示", _split), 0, 0);
		r2.Add(Cb("显示码次", _maCi), 1, 0);
		formBody.Children.Add(r2);

		Grid r3 = new Grid { ColumnSpacing = 6 };
		r3.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		r3.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		r3.Add(F("功能选择", _func), 0, 0);
		r3.Add(F("参数A", _paramA), 1, 0);
		formBody.Children.Add(r3);

		Grid r4 = new Grid { ColumnSpacing = 6 };
		r4.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		r4.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		r4.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		r4.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		r4.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		r4.Add(F("参数B", _paramB), 0, 0);
		r4.Add(Btn("号码统计", false, delegate { _ = RunNamedAsync("不规则号码统计"); }), 1, 0);
		r4.Add(Btn("单属性号码统计", false, delegate { _ = RunNamedAsync("不规则号码统计"); }), 2, 0);
		r4.Add(Btn("执行", true, delegate { _ = ExecuteAsync(); }), 3, 0);
		PageStop.Attach(this, r4);
		formBody.Children.Add(r4);

		HorizontalStackLayout ops = new HorizontalStackLayout { Spacing = 8 };
		ops.Children.Add(Btn("上移", false, delegate { _input.Text = ""; }));
		ops.Children.Add(Btn("清除", false, delegate { _input.Text = ""; _out.Text = ""; _hint.Text = ""; }));
		formBody.Children.Add(ops);

		formToggle.Clicked += delegate { formBody.IsVisible = !formBody.IsVisible; };
		formIn.Children.Add(formToggle);
		formIn.Children.Add(formBody);
		form.Content = formIn;
		_formPanel = form;
		root.Children.Add(form);

		// 结果输出框
		Border outBox = Card();
		VerticalStackLayout outIn = new VerticalStackLayout { Spacing = 6 };
		Grid outHead = Head("🧾 结果输出框", out Button outEx, out Button outMore);
		outEx.Clicked += delegate { ResultPanel.ToggleFullscreen(_root, _outBox); };
		outMore.Clicked += delegate { _ = ShowResultMenu(); };
		outIn.Children.Add(outHead);
		outIn.Children.Add(_busy);
		outIn.Children.Add(_pbar);
		outIn.Children.Add(_hint);
		outIn.Children.Add(_out);
		outBox.Content = outIn;
		_outBox = outBox;
		root.Children.Add(outBox);

		_root = root;
		Content = WindowNav.Pin(this, 3, new ScrollView { Content = root });

		_dir.Items.Add("特别号");
		for (int i = 1; i <= 6; i++) _dir.Items.Add("平码" + "一二三四五六"[i - 1]);
		// 原版计算方向共 9 项：特别号(6)、平码一~六(0~5)、纯平码(7)、平特码(8)
		_dir.Items.Add("纯平码");
		_dir.Items.Add("平特码");
		_dir.SelectedIndex = 0;
		foreach (string f in WindowSpecs.Of("stats").Funcs) _func.Items.Add(f);
		_func.SelectedIndex = 0;
	}

	/// <summary>
	/// 属性手工选择：上半是原版那套「25 个类 → 属性值名 → 点一下追加到属性输入框」的选择器；
	/// 下半把 81 个基础参数名（原来的那些按钮）收进一个可展开的抽屉，老用法不受影响。
	/// </summary>
	private View BuildPickBody()
	{
		VerticalStackLayout v = new VerticalStackLayout { Spacing = 8 };
		v.Children.Add(AttrPickerView.Build(this, _input, 0));

		View paramBody = BuildParamBody();
		paramBody.IsVisible = false;
		Button paramToggle = new Button
		{
			Text = "＋ 基础参数名（81 项）",
			FontSize = 12,
			HeightRequest = 32,
			HorizontalOptions = LayoutOptions.Fill,
			BackgroundColor = Colors.Transparent,
			TextColor = SubColor
		};
		paramToggle.Clicked += delegate
		{
			paramBody.IsVisible = !paramBody.IsVisible;
			paramToggle.Text = paramBody.IsVisible ? "－ 基础参数名（81 项）" : "＋ 基础参数名（81 项）";
		};
		v.Children.Add(paramToggle);
		v.Children.Add(paramBody);
		return v;
	}

	/// <summary>81 个基础参数名（平码一…期数合），点击同样追加到输入框。</summary>
	private View BuildParamBody()
	{
		VerticalStackLayout v = new VerticalStackLayout { Spacing = 4 };
		HorizontalStackLayout row = new HorizontalStackLayout { Spacing = 4 };
		int col = 0;
		foreach (string n in MxyEngine.Names)
		{
			Button b = new Button
			{
				Text = n,
				FontSize = 11,
				HeightRequest = 28,
				Padding = new Thickness(6, 0),
				CornerRadius = 6,
				BackgroundColor = Color.FromArgb("#EEF2F6"),
				TextColor = TitleColor
			};
			string captured = n;
			b.Clicked += delegate
			{
				string cur = _input.Text ?? "";
				_input.Text = cur.Length == 0 ? captured : cur.TrimEnd() + ", " + captured;
			};
			row.Children.Add(b);
			if (++col % 3 == 0) { v.Children.Add(row); row = new HorizontalStackLayout { Spacing = 4 }; }
		}
		if (row.Children.Count > 0) v.Children.Add(row);
		return v;
	}

	private View BuildSwitcher(int cur)
	{
		Picker win = new Picker { Title = "切换窗口", FontSize = 13 };
		string[] modes = { "query", "verify", "batch", "stats", "synth", "group", "fangan", "random", "lua" };
		string[] names =
		{
			"公式查询 窗口1", "公式验证 窗口2", "批量计算 窗口3", "号码统计 窗口4",
			"结果综合 窗口5", "分组功能 窗口6", "方案设计 窗口7", "随机公式 窗口8", "方案脚本 窗口9"
		};
		foreach (string n in names) win.Items.Add(n);
		win.SelectedIndex = cur;
		win.SelectedIndexChanged += delegate
		{
			int i = win.SelectedIndex;
			if (i < 0 || i == cur) return;
			if (i == 1) { _ = Navigation.PushAsync(new VerifyPage()); return; }
			if (i == 2) { _ = Navigation.PushAsync(new BatchPage()); return; }
			if (i == 6) { _ = Navigation.PushAsync(new PlanPage()); return; }
			_ = Navigation.PushAsync(new WorkbenchPage(modes[i]));
		};
		return win;
	}

	private static Border Card()
	{
		return new Border
		{
			BackgroundColor = Colors.White,
			Stroke = Color.FromArgb("#E8ECF1"),
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Padding = new Thickness(10)
		};
	}

	private static Grid Head(string title, out Button expand, out Button more)
	{
		Button imp;
		Grid g = Head(title, out imp, out expand, out more);
		imp.IsVisible = false;   // 结果框不需要导入
		return g;
	}

	private static Grid Head(string title, out Button import, out Button expand, out Button more)
	{
		Grid g = new Grid
		{
			ColumnDefinitions =
			{
				new ColumnDefinition { Width = GridLength.Star },
				new ColumnDefinition { Width = GridLength.Auto },
				new ColumnDefinition { Width = GridLength.Auto },
				new ColumnDefinition { Width = GridLength.Auto }
			}
		};
		g.Add(new Label { Text = title, FontSize = 12, TextColor = TitleColor, VerticalOptions = LayoutOptions.Center }, 0, 0);
		import = new Button { Text = "📥导入", FontSize = 12, WidthRequest = 66, HeightRequest = 30, Padding = new Thickness(0), BackgroundColor = Color.FromArgb("#EEF4FF"), TextColor = Color.FromArgb("#1E4FD8"), CornerRadius = 8 };
		expand = new Button { ImageSource = Microsoft.Maui.Controls.ImageSource.FromFile("expand.png"), WidthRequest = 34, HeightRequest = 30, Padding = new Thickness(0), BackgroundColor = Colors.Transparent };
		more = new Button { Text = "⋮", FontSize = 18, WidthRequest = 32, HeightRequest = 30, Padding = new Thickness(0), BackgroundColor = Colors.Transparent, TextColor = TitleColor };
		g.Add(import, 1, 0);
		g.Add(expand, 2, 0);
		g.Add(more, 3, 0);
		return g;
	}

	private static View F(string label, View control)
	{
		VerticalStackLayout v = new VerticalStackLayout { Spacing = 2 };
		v.Children.Add(new Label { Text = label, FontSize = 11, TextColor = SubColor });
		v.Children.Add(control);
		return v;
	}

	private static View Cb(string text, CheckBox box)
	{
		HorizontalStackLayout h = new HorizontalStackLayout { Spacing = 4 };
		h.Children.Add(box);
		h.Children.Add(new Label { Text = text, FontSize = 12, TextColor = TitleColor, VerticalOptions = LayoutOptions.Center });
		return h;
	}

	private static Button Btn(string text, bool primary, EventHandler handler)
	{
		Button b = new Button
		{
			Text = text,
			FontSize = 12,
			CornerRadius = 10,
			HeightRequest = 36,
			VerticalOptions = LayoutOptions.End,
			Padding = new Thickness(10, 0),
			BackgroundColor = primary ? Color.FromArgb("#2F6BFF") : Color.FromArgb("#EEF2F6"),
			TextColor = primary ? Colors.White : TitleColor
		};
		b.Clicked += handler;
		return b;
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		if (DrawStore.Rows.Count == 0 || DrawStore.LoadedType != DrawRepo.Current) await DrawStore.LoadAsync(true);
		_period.Items.Clear();
		List<Draw> rows = DrawStore.Rows;
		if (rows.Count > 0)
		{
			int from = Math.Max(0, rows.Count - 60);
			for (int i = from; i < rows.Count; i++)
			{
				_period.Items.Add(rows[i].Date.Substring(0, 4) + "年" + rows[i].Period.ToString("000") + "期");
			}
			// 末尾加「下一期」并默认选中（最新已开奖 + 1）
			if (_period.Items.Count > 0)
			{
				string lastP = _period.Items[_period.Items.Count - 1];
				System.Text.RegularExpressions.Match mm = System.Text.RegularExpressions.Regex.Match(lastP, "(\\d+)(?!.*\\d)");
				int lastNo;
				if (mm.Success && int.TryParse(mm.Value, out lastNo))
				{
					string nextP = lastP.Substring(0, mm.Index) + (lastNo + 1).ToString().PadLeft(mm.Value.Length, '0') + lastP.Substring(mm.Index + mm.Length);
					if (!_period.Items.Contains(nextP)) _period.Items.Add(nextP);
				}
			}
			_period.SelectedIndex = _period.Items.Count - 1;
		}
	}

	private async System.Threading.Tasks.Task ExecuteAsync()
	{
		string func = _func.SelectedIndex >= 0 ? _func.Items[_func.SelectedIndex] : "";
		if (string.IsNullOrEmpty(func)) { await DisplayAlert("提示", "先选功能。", "好"); return; }
		await RunNamedAsync(func);
	}

	private async System.Threading.Tasks.Task RunNamedAsync(string func)
	{
		if (DrawStore.Rows.Count == 0) { await DisplayAlert("提示", "开奖记录还没载入。", "好"); return; }
		int total = DrawStore.Rows.Count;
		int baseFrom = Math.Max(0, total - 60);
		int end = _period.SelectedIndex >= 0 ? Math.Min(total - 1, baseFrom + _period.SelectedIndex) : total - 1;

		List<XyVerify.Row> rows = new List<XyVerify.Row>(total);
		foreach (Draw d in DrawStore.Rows)
		{
			int y;
			int.TryParse(d.Date.Substring(0, 4), out y);
			rows.Add(new XyVerify.Row { Year = y, Period = d.Period, Balls = d.Balls });
		}

		XyFuncContext ctx = new XyFuncContext
		{
			Input = _input.Text ?? "",
			Rows = rows,
			EndIndex = end,
			Terms = 10,
			Dir = _dir.SelectedIndex <= 0 ? 6 : (_dir.SelectedIndex <= 6 ? _dir.SelectedIndex - 1 : _dir.SelectedIndex),
			ParamA = ParseInt(_paramA.Text, 0),
			ParamB = ParseInt(_paramB.Text, 0),
			ParamAText = (_split.IsChecked ? "分属性;" : "") + (_maCi.IsChecked ? "显码次;" : "") + (_force.IsChecked ? "强制号码;" : ""),
			ParamBText = "",
		};

		Stopwatch sw = Stopwatch.StartNew();
		string outp;
		try
		{
			_busy.IsVisible = true; _busy.IsRunning = true; _pbar.IsVisible = true; _pbar.Progress = 0.15;
			outp = await XyFuncRegistry.RunOffThreadAsync(func.Replace("(1)", "").Replace("(2)", ""), ctx);
			if (string.IsNullOrEmpty(outp)) outp = "该功能没有输出。";
		}
		catch (Exception ex) { outp = "执行出错：" + ex.Message; }
		sw.Stop();
		_busy.IsRunning = false; _busy.IsVisible = false; _pbar.IsVisible = false;
		_hint.Text = func + " · 耗时 " + sw.ElapsedMilliseconds + " 毫秒";
		ResultPanel.Set(_out, ResultFormat.Tidy(outp));
	}

	private async System.Threading.Tasks.Task ShowInputMenu()
	{
		string pick = await DisplayActionSheet("属性输入框", "取消", null,
			"从 App 文件列表选文件", "导入（文件夹）", "粘贴", "清空");
		if (pick == "清空") _input.Text = "";
		else if (pick == "从 App 文件列表选文件") await LibraryPicker.PickSystemAsync(this, _input, "从公式库导入（号码统计）");
		else if (pick == "导入（文件夹）") await LibraryPicker.PickFolderAsync(this, _input, "从公式库文件夹导入（号码统计）");
		else if (pick == "用 Filza 打开公式库") await LibraryPicker.OpenFilzaAsync(this, _input);
		else if (pick == "粘贴")
		{
			try
			{
				string clip = await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.GetTextAsync();
				if (!string.IsNullOrEmpty(clip)) _input.Text = (_input.Text ?? "") + clip;
			}
			catch { }
		}
	}

	private async System.Threading.Tasks.Task ShowResultMenu()
	{
		await ResultPanel.ShowMenuAsync(this, Title, _out, _hint, "Stats");
	}

	private static int ParseInt(string s, int def)
	{
		int v;
		return int.TryParse((s ?? "").Trim(), out v) ? v : def;
	}
}
