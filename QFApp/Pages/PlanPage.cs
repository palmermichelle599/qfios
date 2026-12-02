using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

/// <summary>
/// 窗口7 · 方案设计 —— 版式照清风逍遥：
///   方案流程（上面板，未选时提示「从左侧选择方案文件加载」）
///   页签：管理 / 设计 / 信息 / 运算
///   面包屑：方案组 &gt; 各类 &gt; 1公式查询  [文件夹+] [文件+] [刷新]
///   方案文件列表（点一个就加载并显示步骤）
/// </summary>
public class PlanPage : ContentPage
{
	private static readonly Color PageColor = Color.FromArgb("#F3F5F7");
	private static readonly Color TitleColor = Color.FromArgb("#1F2A36");
	private static readonly Color SubColor = Color.FromArgb("#8A97A5");

	private readonly Label _flow = new Label
	{
		Text = "从左侧选择方案文件加载",
		FontSize = 13,
		TextColor = SubColor,
		HorizontalOptions = LayoutOptions.Center,
		VerticalOptions = LayoutOptions.Center,
		HorizontalTextAlignment = TextAlignment.Center
	};
	private readonly VerticalStackLayout _list = new VerticalStackLayout { Spacing = 0 };
	private readonly VerticalStackLayout _ops = new VerticalStackLayout { Spacing = 8 };
	private readonly Label _result = new Label { FontSize = 12, TextColor = TitleColor, FontFamily = "Menlo", LineBreakMode = LineBreakMode.WordWrap };
	private readonly Label _crumb = new Label { Text = "方案组 > 各类 > 1公式查询", FontSize = 12, TextColor = TitleColor, VerticalOptions = LayoutOptions.Center };
	private readonly Button[] _tabs = new Button[4];
	private readonly Picker _opPeriod = new Picker { Title = "期次", WidthRequest = 130 };
	private readonly Entry _opTerms = new Entry { Text = "10", Keyboard = Keyboard.Numeric, WidthRequest = 60 };
	private readonly Picker _opDir = new Picker { Title = "方向", WidthRequest = 100 };
	private readonly Picker _opTongwei = new Picker { Title = "同位" };
	private readonly Picker _opCalc = new Picker { Title = "计算方案" };
	private readonly CheckBox _opDetail = new CheckBox { IsChecked = true };
	private Button _execBtn;
	private readonly ProgressBar _progress = new ProgressBar { Progress = 0, HeightRequest = 4 };
	private readonly ActivityIndicator _busy = new ActivityIndicator { IsRunning = false, IsVisible = false, Color = Color.FromArgb("#2F6BFF") };
	private bool _running;
	private System.Threading.CancellationTokenSource _cts;

	private void StopRun()
	{
		try { _cts?.Cancel(); } catch { }
		_running = false;
		if (_execBtn != null) _execBtn.Text = "执行";
		_busy.IsRunning = false;
		_busy.IsVisible = false;
		_progress.IsVisible = false;
		_result.Text = "已停止。";
	}
	private Label _emptyHint;
	private string _rel = "";
	private string _currentPath;
	private FanFile _current;

	public PlanPage()
	{
		Title = "方案设计 窗口7";
		BackgroundColor = PageColor;

		VerticalStackLayout root = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(12, 8, 12, 24) };
		root.Children.Add(BuildSwitcher(6));

		// 方案流程面板
		Border flowBox = new Border
		{
			BackgroundColor = Colors.White,
			Stroke = Color.FromArgb("#E8ECF1"),
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Padding = new Thickness(10),
			HeightRequest = 190
		};
		VerticalStackLayout flowIn = new VerticalStackLayout { Spacing = 6 };
		flowIn.Children.Add(new Label { Text = "🌳 方案流程", FontSize = 12, TextColor = TitleColor });
		flowIn.Children.Add(new ScrollView { Content = _flow, HeightRequest = 150 });
		flowBox.Content = flowIn;
		root.Children.Add(flowBox);

		// 页签
		Grid tabBar = new Grid { ColumnSpacing = 0 };
		string[] tabNames = { "管理", "设计", "信息", "运算" };
		for (int i = 0; i < 4; i++)
		{
			tabBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
			int captured = i;
			Button b = new Button
			{
				Text = tabNames[i],
				FontSize = 13,
				HeightRequest = 38,
				CornerRadius = 0,
				BackgroundColor = i == 0 ? Colors.White : Color.FromArgb("#EEF2F6"),
				TextColor = i == 0 ? Color.FromArgb("#2F6BFF") : TitleColor
			};
			b.Clicked += delegate { SwitchTab(captured); };
			_tabs[i] = b;
			tabBar.Add(b, i, 0);
		}
		root.Children.Add(tabBar);

		// 管理：面包屑 + 图标
		Grid crumbBar = new Grid
		{
			ColumnDefinitions =
			{
				new ColumnDefinition { Width = GridLength.Auto },
				new ColumnDefinition { Width = GridLength.Star },
				new ColumnDefinition { Width = GridLength.Auto },
				new ColumnDefinition { Width = GridLength.Auto },
				new ColumnDefinition { Width = GridLength.Auto }
			}
		};
		crumbBar.Add(new Label { Text = "↑", FontSize = 16, TextColor = TitleColor, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(4, 0) }, 0, 0);
		crumbBar.Add(_crumb, 1, 0);
		Button addDir = new Button { Text = "📁+", FontSize = 12, WidthRequest = 44, HeightRequest = 32, Padding = new Thickness(0), BackgroundColor = Colors.Transparent, TextColor = TitleColor };
		addDir.Clicked += delegate { _ = DisplayAlert("新建文件夹", "本版方案目录固定为 XY/方案组。", "好"); };
		crumbBar.Add(addDir, 2, 0);
		Button addFile = new Button { Text = "📄+", FontSize = 12, WidthRequest = 44, HeightRequest = 32, Padding = new Thickness(0), BackgroundColor = Colors.Transparent, TextColor = TitleColor };
		addFile.Clicked += delegate { _ = ImportAsync(); };
		crumbBar.Add(addFile, 3, 0);
		Button refresh = new Button { Text = "⟳", FontSize = 14, WidthRequest = 40, HeightRequest = 32, Padding = new Thickness(0), BackgroundColor = Colors.Transparent, TextColor = TitleColor };
		refresh.Clicked += delegate { LoadList(); };
		crumbBar.Add(refresh, 4, 0);
		root.Children.Add(crumbBar);

		// 方案列表
		Border listBox = new Border
		{
			BackgroundColor = Colors.White,
			Stroke = Color.FromArgb("#E8ECF1"),
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Padding = new Thickness(0)
		};
		listBox.Content = new ScrollView { Content = _list, HeightRequest = 420 };
		root.Children.Add(listBox);

		// 运算页（照图：期次/连算N期/方向/同位/计算方案/详细内容/执行/清除）
		_ops.IsVisible = false;
		Grid op1 = new Grid { ColumnSpacing = 6 };
		for (int i = 0; i < 3; i++) op1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		op1.Add(F("期次", _opPeriod), 0, 0);
		op1.Add(F("连算N期", _opTerms), 1, 0);
		op1.Add(F("方向", _opDir), 2, 0);
		_ops.Children.Add(op1);

		Grid op2 = new Grid { ColumnSpacing = 6 };
		for (int i = 0; i < 2; i++) op2.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		op2.Add(F("同位", _opTongwei), 0, 0);
		op2.Add(F("计算方案", _opCalc), 1, 0);
		_ops.Children.Add(op2);

		Grid op3 = new Grid { ColumnSpacing = 6 };
		op3.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		op3.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		op3.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		HorizontalStackLayout detail = new HorizontalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center };
		detail.Children.Add(_opDetail);
		detail.Children.Add(new Label { Text = "详细内容", FontSize = 12, TextColor = TitleColor, VerticalOptions = LayoutOptions.Center });
		op3.Add(detail, 0, 0);
		Button exec = new Button { Text = "执行", BackgroundColor = Color.FromArgb("#2F6BFF"), TextColor = Colors.White, CornerRadius = 10, HeightRequest = 38, WidthRequest = 90, VerticalOptions = LayoutOptions.Center };
		_execBtn = exec;
		exec.Clicked += delegate
		{
			if (_running)
			{
				StopRun();
				return;
			}
			string f = _opCalc.SelectedIndex >= 0 ? _opCalc.Items[_opCalc.SelectedIndex] : "方案计算";
			_ = RunAsync(f, _opTerms.Text);
		};
		op3.Add(exec, 1, 0);
		Button clear = new Button { Text = "清除", BackgroundColor = Color.FromArgb("#EEF2F6"), TextColor = TitleColor, CornerRadius = 10, HeightRequest = 38, WidthRequest = 90, VerticalOptions = LayoutOptions.Center };
		clear.Clicked += delegate { _result.Text = ""; };
		op3.Add(clear, 2, 0);
		_ops.Children.Add(op3);

		_progress.IsVisible = false;
		_ops.Children.Add(_progress);

		_emptyHint = new Label
		{
			Text = "加载方案后点击「执行」",
			FontSize = 12,
			TextColor = SubColor,
			HorizontalOptions = LayoutOptions.Center,
			Margin = new Thickness(0, 30, 0, 0)
		};
		_ops.Children.Add(_emptyHint);
		_ops.Children.Add(new ScrollView { Content = _result, HeightRequest = 300 });
		root.Children.Add(_ops);

		Content = new ScrollView { Content = root };

		// 运算页的选项
		_opDir.Items.Add("特别号");
		for (int i = 1; i <= 6; i++) _opDir.Items.Add("平码" + "一二三四五六"[i - 1]);
		_opDir.SelectedIndex = 0;
		_opTongwei.Items.Add("同位");
		_opTongwei.Items.Add("绝对同位");
		_opTongwei.Items.Add("最高同位");
		_opTongwei.Items.Add("最低同位");
		_opTongwei.SelectedIndex = 0;
		_opCalc.Items.Add("方案计算");
		_opCalc.Items.Add("自动方案计算");
		_opCalc.Items.Add("目录连算");
		_opCalc.Items.Add("方案结果提取");
		_opCalc.Items.Add("送数据中心");
		_opCalc.SelectedIndex = 0;

		LoadList();
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		if (DrawStore.Rows.Count == 0) await DrawStore.LoadAsync(false);
		_opPeriod.Items.Clear();
		List<Draw> rows = DrawStore.Rows;
		if (rows.Count > 0)
		{
			int from = Math.Max(0, rows.Count - 60);
			for (int i = from; i < rows.Count; i++)
			{
				_opPeriod.Items.Add(rows[i].Date.Substring(0, 4) + "年" + rows[i].Period.ToString("000") + "期");
			}
			_opPeriod.SelectedIndex = _opPeriod.Items.Count - 1;
		}
	}

	private void SwitchTab(int index)
	{
		for (int i = 0; i < _tabs.Length; i++)
		{
			_tabs[i].BackgroundColor = i == index ? Colors.White : Color.FromArgb("#EEF2F6");
			_tabs[i].TextColor = i == index ? Color.FromArgb("#2F6BFF") : TitleColor;
		}
		_ops.IsVisible = index == 3;
		if (index == 2) _flow.Text = _current == null ? "还没有加载方案。" : ("方案：" + System.IO.Path.GetFileName(_currentPath) + "\n步骤数：" + _current.Steps.Count);
	}

	private async System.Threading.Tasks.Task ReimportAsync()
	{
		int n = await XyDirs.ReimportAsync();
		LoadList();
		await DisplayAlert("重新导入", "方案组现在有 " + n + " 个 .fan", "好");
	}

	private async System.Threading.Tasks.Task ImportAsync()
	{
		string msg = await XyDirs.ImportFanAsync();
		LoadList();
		await DisplayAlert("导入方案", msg, "好");
	}

	private void LoadList()
	{
		_list.Children.Clear();
		XyDirs.Ensure();

		string baseDir = XyDirs.PlanDir;
		string dir = string.IsNullOrEmpty(_rel) ? baseDir : System.IO.Path.Combine(baseDir, _rel);

		// 面包屑：方案组 > 各类 > 1公式查询
		string crumb = "方案组";
		if (!string.IsNullOrEmpty(_rel))
		{
			crumb += " > " + _rel.Replace(System.IO.Path.DirectorySeparatorChar, '>').Replace(">", " > ");
		}
		_crumb.Text = crumb;

		string[] dirs = new string[0];
		string[] files = new string[0];
		try
		{
			if (Directory.Exists(dir))
			{
				dirs = Directory.GetDirectories(dir);
				files = Directory.GetFiles(dir, "*.fan");
			}
		}
		catch
		{
		}
		Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
		Array.Sort(files, StringComparer.OrdinalIgnoreCase);

		foreach (string d in dirs)
		{
			string name = System.IO.Path.GetFileName(d);
			string capturedDir = d;
			Grid row = Row("📁", name, "", Color.FromArgb("#2F6BFF"), delegate
			{
				_rel = string.IsNullOrEmpty(_rel) ? name : System.IO.Path.Combine(_rel, name);
				LoadList();
			});
			_list.Children.Add(row);
			_list.Children.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#EEF2F6") });
		}

		foreach (string f in files)
		{
			string path = f;
			string name = System.IO.Path.GetFileNameWithoutExtension(f);
			long kb = 0;
			try { kb = new FileInfo(f).Length / 1024; } catch { }
			Grid row = Row("▮", name, kb > 0 ? kb + " KB" : "", Color.FromArgb("#2E9E7B"), delegate { LoadPlan(path); });
			_list.Children.Add(row);
			_list.Children.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#EEF2F6") });
		}

		if (dirs.Length == 0 && files.Length == 0)
		{
			VerticalStackLayout empty = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(12) };
			empty.Children.Add(new Label { Text = "这个目录里没有 .fan 文件。", FontSize = 12, TextColor = SubColor });
			empty.Children.Add(new Label { Text = "状态：" + (XyDirs.LastImportInfo ?? ""), FontSize = 11, TextColor = SubColor });
			empty.Children.Add(new Label { Text = dir, FontSize = 10, TextColor = SubColor });
			Button again = new Button { Text = "重新导入自带方案", FontSize = 12, HeightRequest = 36, CornerRadius = 8, BackgroundColor = Color.FromArgb("#2F6BFF"), TextColor = Colors.White };
			again.Clicked += delegate { _ = ReimportAsync(); };
			empty.Children.Add(again);
			Button imp = new Button { Text = "从文件导入 .fan", FontSize = 12, HeightRequest = 36, CornerRadius = 8, BackgroundColor = Color.FromArgb("#EEF2F6"), TextColor = TitleColor };
			imp.Clicked += delegate { _ = ImportAsync(); };
			empty.Children.Add(imp);
			_list.Children.Add(empty);
		}
	}

	private Grid Row(string icon, string name, string size, Color iconColor, Action onTap)
	{
		Grid row = new Grid
		{
			Padding = new Thickness(12, 10),
			ColumnDefinitions =
			{
				new ColumnDefinition { Width = 28 },
				new ColumnDefinition { Width = GridLength.Star },
				new ColumnDefinition { Width = GridLength.Auto }
			}
		};
		row.Add(new Label { Text = icon, FontSize = 14, TextColor = iconColor, VerticalOptions = LayoutOptions.Center }, 0, 0);
		row.Add(new Label { Text = name, FontSize = 13, TextColor = TitleColor, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation }, 1, 0);
		if (!string.IsNullOrEmpty(size))
		{
			row.Add(new Label { Text = size, FontSize = 10, TextColor = SubColor, VerticalOptions = LayoutOptions.Center }, 2, 0);
		}
		if (onTap != null)
		{
			TapGestureRecognizer tap = new TapGestureRecognizer();
			tap.Tapped += delegate { onTap(); };
			row.GestureRecognizers.Add(tap);
		}
		return row;
	}

	private void LoadPlan(string path)
	{
		try
		{
			byte[] data = File.ReadAllBytes(path);
			_current = FanFile.Load(data);
			_currentPath = path;

			// 步骤树：照原版「- 公式查询类.查询 // 直送数据中心 上交给父步骤」
			// 照原版：先「方案名称：xxx」，再 ├ └ 树形展开步骤
			StringBuilder sb = new StringBuilder();
			sb.Append("方案名称：").Append(System.IO.Path.GetFileNameWithoutExtension(path)).Append('\n');

			List<FanFile.Step> steps = _current.Steps;
			for (int i = 0; i < steps.Count; i++)
			{
				FanFile.Step st = steps[i];
				bool last = i == steps.Count - 1;
				string branch = i == 0 ? "├ " : (last ? "└ " : "├ ");
				string indent = i == 0 ? "" : "│  ├--";

				sb.Append(i == 0 ? "├ " : indent)
				  .Append(st.ClassName).Append('.').Append(st.ActionName);

				bool hasParam = false;
				foreach (int v in st.Params) { if (v != 0) { hasParam = true; break; } }
				if (hasParam) sb.Append(" (有详细参数)");

				string note = StepNote(st);
				if (note.Length > 0) sb.Append(" // ").Append(note);
				sb.Append('\n');
			}
			_flow.Text = sb.ToString();
			_flow.HorizontalOptions = LayoutOptions.Fill;
			_flow.VerticalOptions = LayoutOptions.Start;
			_flow.HorizontalTextAlignment = TextAlignment.Start;
		}
		catch (Exception ex)
		{
			_flow.Text = "读取失败：" + ex.Message;
		}
	}

	private async System.Threading.Tasks.Task RunAsync(string func, string termsText)
	{
		if (_running) return;
		_running = true;
		_cts = new System.Threading.CancellationTokenSource();
		if (_execBtn != null) _execBtn.Text = "停止";
		_busy.IsVisible = true;
		_busy.IsRunning = true;
		_progress.IsVisible = true;
		_progress.Progress = 0.05;
		if (_emptyHint != null) _emptyHint.IsVisible = false;
		_result.Text = "计算中…（可点「停止」）";

		Stopwatch sw = Stopwatch.StartNew();
		string outp = "";
		try
		{
			if (DrawStore.Rows.Count == 0) await DrawStore.LoadAsync(false);
			_progress.Progress = 0.2;
			await System.Threading.Tasks.Task.Yield();

			int terms;
			if (!int.TryParse((termsText ?? "").Trim(), out terms) || terms < 1) terms = 10;

			int total = DrawStore.Rows.Count;
			List<XyVerify.Row> rows = new List<XyVerify.Row>(total);
			foreach (Draw d in DrawStore.Rows)
			{
				int y;
				int.TryParse(d.Date.Substring(0, 4), out y);
				rows.Add(new XyVerify.Row { Year = y, Period = d.Period, Balls = d.Balls });
			}
			_progress.Progress = 0.4;

			XyFuncContext ctx = new XyFuncContext
			{
				Input = _currentPath ?? "",
				Rows = rows,
				EndIndex = Math.Max(0, total - 1),
				Terms = terms,
				Dir = 6,
				ParamAText = System.IO.Path.GetFileNameWithoutExtension(_currentPath ?? ""),
			};

			System.Threading.CancellationToken token = _cts.Token;
			outp = await XyFuncRegistry.RunOffThreadAsync(func, ctx);
			if (token.IsCancellationRequested) outp = "已停止。";
			_progress.Progress = 1.0;
		}
		catch (OperationCanceledException)
		{
			outp = "已停止。";
		}
		catch (Exception ex)
		{
			outp = "执行出错：" + ex.Message;
		}
		finally
		{
			sw.Stop();
			_running = false;
			if (_execBtn != null) _execBtn.Text = "执行";
			_busy.IsRunning = false;
			_busy.IsVisible = false;
			_progress.IsVisible = false;
		}
		_result.Text = "[" + func + " · " + sw.ElapsedMilliseconds + " 毫秒]\n" + outp;
	}

	private static string StepNote(FanFile.Step st)
	{
		string cls = st.ClassName ?? "";
		if (cls.Contains("查询")) return st.ActionName != null && st.ActionName.Contains("查询") ? "直送数据中心 上交给父步骤" : "";
		if (cls.Contains("汇总")) return "取结果综合 上交给父步骤";
		if (cls.Contains("数据中心")) return "取结果综合 上交给父步骤";
		if (cls.Contains("循环")) return "上交给父步骤";
		return "";
	}

	private static View F(string label, View control)
	{
		VerticalStackLayout v = new VerticalStackLayout { Spacing = 2 };
		v.Children.Add(new Label { Text = label, FontSize = 11, TextColor = SubColor });
		v.Children.Add(control);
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
			if (i == 3) { _ = Navigation.PushAsync(new StatsPage()); return; }
			if (i == 4) { _ = Navigation.PushAsync(new SynthPage()); return; }
			if (i == 5) { _ = Navigation.PushAsync(new GroupPage()); return; }
			_ = Navigation.PushAsync(new WorkbenchPage(modes[i]));
		};
		return win;
	}
}
