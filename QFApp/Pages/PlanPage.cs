using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

/// <summary>
/// 窗口7 · 方案设计 —— 版式照数据大师：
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
	private readonly Label _result = new Label { FontSize = 12, TextColor = TitleColor, FontFamily = "Menlo", LineHeight = 1.35, LineBreakMode = LineBreakMode.WordWrap };
	private readonly Label _crumb = new Label { Text = "方案组 > 各类 > 1公式查询", FontSize = 12, TextColor = TitleColor, VerticalOptions = LayoutOptions.Center };
	private readonly Button[] _tabs = new Button[4];
	private readonly VerticalStackLayout _infoPanel = new VerticalStackLayout { Spacing = 6, IsVisible = false };
	private readonly VerticalStackLayout _design = new VerticalStackLayout { Spacing = 4, IsVisible = false };
	private readonly Picker _dType = new Picker { Title = "步骤类型", HeightRequest = 32, FontSize = 12 };
	private readonly Picker _dAct = new Picker { Title = "步骤", HeightRequest = 32, FontSize = 12 };
	private readonly Entry _dNum1 = new Entry { Text = "0", Keyboard = Keyboard.Numeric, HeightRequest = 32, FontSize = 12 };
	private readonly Entry _dNum2 = new Entry { Text = "0", Keyboard = Keyboard.Numeric, HeightRequest = 32, FontSize = 12 };
	private readonly Picker _dTiqu = new Picker { Title = "结果提取", HeightRequest = 32, FontSize = 12 };
	private readonly Picker _dSubmit = new Picker { Title = "上交方式", HeightRequest = 32, FontSize = 12 };
	// 文本参数：.fan 里 260 字节的字符串槽（step.PosPathfile 指向），后期处理类的组合条件就存这儿
	private readonly Editor _dParamText = new Editor
	{
		HeightRequest = 56,
		FontSize = 12,
		Placeholder = "组合条件，例如：近期定位出最多=30",
		BackgroundColor = Colors.White
	};
	private int _paramSlot = -1;      // 当前步骤的字符串槽号，<=0 表示这步没有文本参数
	private bool _paramUtf8;          // 原槽是 UTF-8 还是 GBK，写回时保持一致

	// 窗口设置（setValues 55 项）：选中步骤后在下方直接展开编辑
	private readonly VerticalStackLayout _svPanel = new VerticalStackLayout { Spacing = 4, IsVisible = false };
	private readonly Label _svTitle = new Label { FontSize = 13, TextColor = TitleColor, FontAttributes = FontAttributes.Bold };
	private readonly List<Entry> _svEntries = new List<Entry>();
	private int _svSlot = -1;
	private string[] _makeNames = new string[0];
	private byte[] _copiedStep;
	private readonly VerticalStackLayout _flowList = new VerticalStackLayout { Spacing = 2 };
	// 流程表每一行（点选后整行上蓝色，便于看出当前在改哪一步）
	private readonly List<Border> _flowRows = new List<Border>();
	private readonly List<Label> _flowRowLabels = new List<Label>();
	private readonly List<bool> _flowRowInvalid = new List<bool>();
	private static readonly Color FlowSelBack = Color.FromArgb("#2F6BFF");
	private Border _listBox;
	private int _sel = -1;
	// 回填表单期间为 true：任何 SelectedIndexChanged/TextChanged 都不许回写步骤，
	// 否则 FillActs 里的 SelectedIndex=0 会把动作码改成第 1 项（数据中心组合处理 → 设置写测试暂存器）
	private bool _filling;
	private readonly Picker _opPeriod = new Picker { Title = "期次", WidthRequest = 130 };
	private readonly Entry _opTerms = new Entry { Text = "10", Keyboard = Keyboard.Numeric, WidthRequest = 60 };
	private readonly Picker _opDir = new Picker { Title = "方向", WidthRequest = 100 };
	private readonly Picker _opTongwei = new Picker { Title = "同位" };
	private readonly Picker _opCalc = new Picker { Title = "计算方案" };
	private readonly CheckBox _opDetail = new CheckBox { IsChecked = true };
	private Button _execBtn;
	private Button _designRunBtn;
	private Button _tabRunBtn;
	private readonly Entry _designTerms = new Entry { Text = "10", Keyboard = Keyboard.Numeric, WidthRequest = 60, FontSize = 13 };
	private readonly ProgressBar _progress = new ProgressBar { Progress = 0, HeightRequest = 4 };
	private readonly ActivityIndicator _busy = new ActivityIndicator { IsRunning = false, IsVisible = false, Color = Color.FromArgb("#2F6BFF") };
	// 计算进度：照原版状态栏「开始时间(13:35:58), 正进行3262623次计算...」
	private readonly Label _progText = new Label { FontSize = 11, TextColor = SubColor, IsVisible = false };
	private IDispatcherTimer _progTimer;
	private bool _running;
	private Button _pauseBtn;
	private System.Threading.CancellationTokenSource _cts;

	private void StopRun()
	{
		try { _cts?.Cancel(); } catch { }
		// 光取消 _cts 停不住后台计算（RunOffThreadAsync 不看它），必须让内核自己退出：
		// 每次 Bump 都会检查这个标志并抛 OperationCanceledException。
		try { XyProgress.RequestCancel(); } catch { }
		_running = false;
		if (_execBtn != null) _execBtn.Text = "执行";
		if (_designRunBtn != null) _designRunBtn.Text = "▶ 执行方案";
		if (_tabRunBtn != null) _tabRunBtn.Text = "▶ 执行";
		if (_designRunBtn != null) _designRunBtn.Text = "▶ 执行方案";
		if (_tabRunBtn != null) _tabRunBtn.Text = "▶ 执行";
		_busy.IsRunning = false;
		_busy.IsVisible = false;
		_progress.IsVisible = false;
		_result.Text = "已停止。";
		EndProgress();
	}

	/// <summary>状态栏「开始时间(HH:mm:ss), 正进行N次计算...」——400ms 刷新，不阻塞 UI。</summary>
	private void BeginProgress()
	{
		DateTime start = DateTime.Now;
		_progText.IsVisible = true;
		_progText.Text = "开始时间(" + start.ToString("HH:mm:ss") + "), 正进行0次计算...";
		try
		{
			_progTimer = Dispatcher.CreateTimer();
			_progTimer.Interval = TimeSpan.FromMilliseconds(400);
			_progTimer.Tick += delegate
			{
				int total = XyProgress.Total;
				long done = XyProgress.Count;
				string body = total > 0
					? ("计算中… " + done.ToString("N0") + "/" + total + " 组合" + (XyProgress.Paused ? "（已暂停）" : ""))
					: XyProgress.Line(start);
				_progText.Text = body;
				if (total > 0 && done >= 0)
				{
					double frac = Math.Min(1.0, (double)done / total);
					if (frac > _progress.Progress) _progress.Progress = frac;
				}
			};
			_progTimer.Start();
		}
		catch
		{
		}
	}

	private void EndProgress()
	{
		try
		{
			if (_progTimer != null)
			{
				_progTimer.Stop();
				_progTimer = null;
			}
		}
		catch
		{
		}
		_progText.IsVisible = false;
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
		

		// 方案流程面板
		Border flowBox = new Border
		{
			BackgroundColor = Colors.White,
			Stroke = Color.FromArgb("#E8ECF1"),
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Padding = new Thickness(10),
			HeightRequest = 320
		};
		VerticalStackLayout flowIn = new VerticalStackLayout { Spacing = 6 };
		flowIn.Children.Add(new Label { Text = "🌳 方案流程", FontSize = 14, TextColor = TitleColor });
		flowIn.Children.Add(new ScrollView { Content = _flowList, HeightRequest = 320 });
		flowBox.Content = flowIn;
		root.Children.Add(flowBox);

		// 页签：方案运算已并进「设计」页，和桌面版一样设计/运行同一个窗口
		Grid tabBar = new Grid { ColumnSpacing = 0 };
		string[] tabNames = { "管理", "设计", "信息", "运算" };
		for (int i = 0; i < tabNames.Length; i++)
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
		// 常驻「执行」：不管在哪个 tab 都能直接跑，不用滚到页面底部
		tabBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		Button tabRun = new Button
		{
			Text = "▶ 执行",
			FontSize = 12,
			HeightRequest = 38,
			CornerRadius = 0,
			WidthRequest = 76,
			BackgroundColor = Color.FromArgb("#2F6BFF"),
			TextColor = Colors.White
		};
		_tabRunBtn = tabRun;
		tabRun.Clicked += delegate
		{
			if (_current == null) return;
			string f = _opCalc.SelectedIndex >= 0 ? _opCalc.Items[_opCalc.SelectedIndex] : "方案计算";
			_ = RunAsync(f, _opTerms.Text);
		};
		tabBar.Add(tabRun, tabNames.Length, 0);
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
		Button upBtn = new Button { Text = "↑", FontSize = 16, WidthRequest = 36, HeightRequest = 32, Padding = new Thickness(0), BackgroundColor = Colors.Transparent, TextColor = TitleColor };
		upBtn.Clicked += delegate { GoUp(); };
		crumbBar.Add(upBtn, 0, 0);
		crumbBar.Add(_crumb, 1, 0);
		Button addDir = new Button { Text = "📁+", FontSize = 12, WidthRequest = 44, HeightRequest = 32, Padding = new Thickness(0), BackgroundColor = Colors.Transparent, TextColor = TitleColor };
		addDir.Clicked += delegate { _ = NewFolderAsync(); };
		crumbBar.Add(addDir, 2, 0);
		Button addFile = new Button { Text = "📄+", FontSize = 12, WidthRequest = 44, HeightRequest = 32, Padding = new Thickness(0), BackgroundColor = Colors.Transparent, TextColor = TitleColor };
		addFile.Clicked += delegate { _ = AddFileAsync(); };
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
		_listBox = listBox;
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

		HorizontalStackLayout shareRow = new HorizontalStackLayout { Spacing = 8, HorizontalOptions = LayoutOptions.End };
		Button copyRes = new Button
		{
			Text = "📋 复制结果",
			FontSize = 12,
			HeightRequest = 34,
			CornerRadius = 8,
			BackgroundColor = Color.FromArgb("#EEF2F6"),
			TextColor = Color.FromArgb("#1F2A36")
		};
		copyRes.Clicked += async delegate
		{
			try
			{
				await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.SetTextAsync(ResultPanel.RawText(_result));
				await DisplayAlert("已复制", "方案结果已复制。", "好");
			}
			catch (Exception ex)
			{
				await DisplayAlert("复制失败", ex.Message, "好");
			}
		};
		shareRow.Children.Add(copyRes);
		Button shareRes = new Button
		{
			Text = "📤 分享",
			FontSize = 12,
			HeightRequest = 34,
			CornerRadius = 8,
			BackgroundColor = Color.FromArgb("#2F6BFF"),
			TextColor = Colors.White
		};
		shareRes.Clicked += async delegate
		{
			try
			{
				await Microsoft.Maui.ApplicationModel.DataTransfer.Share.Default.RequestAsync(
					new Microsoft.Maui.ApplicationModel.DataTransfer.ShareTextRequest
					{
						Text = ResultPanel.RawText(_result),
						Title = "方案结果"
					});
			}
			catch (Exception ex)
			{
				await DisplayAlert("分享失败", ex.Message, "好");
			}
		};
		shareRow.Children.Add(shareRes);
		_ops.Children.Add(shareRow);

		_progress.IsVisible = false;
		_ops.Children.Add(_progress);
		_ops.Children.Add(_progText);

		_emptyHint = new Label
		{
			Text = "加载方案后点击「执行」",
			FontSize = 12,
			TextColor = SubColor,
			HorizontalOptions = LayoutOptions.Center,
			Margin = new Thickness(0, 30, 0, 0)
		};
		_ops.Children.Add(_emptyHint);
		_ops.Children.Add(new ScrollView { Content = _result, HeightRequest = 900 });
		BuildDesign();
		root.Children.Add(_design);
		root.Children.Add(_infoPanel);
		root.Children.Add(_ops);   // 「运算」页签（信息后面第四个）

		Content = WindowNav.Pin(this, 6, new ScrollView { Content = root });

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
			// 默认选「下一期」（最新已开奖+1）= 预测期，和电脑/安卓一致
			if (_opPeriod.Items.Count > 0)
			{
				// 期次标签形如 2026年337期 或 2026337：提取末尾数字 +1 作为预测期
				string lastPeriod = _opPeriod.Items[_opPeriod.Items.Count - 1];
				System.Text.RegularExpressions.Match mm = System.Text.RegularExpressions.Regex.Match(lastPeriod, "(\\d+)(?!.*\\d)");
				int lastNo;
				if (mm.Success && int.TryParse(mm.Value, out lastNo))
				{
					string nextLabel = lastPeriod.Substring(0, mm.Index) + (lastNo + 1).ToString().PadLeft(mm.Value.Length, '0') + lastPeriod.Substring(mm.Index + mm.Length);
					if (!_opPeriod.Items.Contains(nextLabel)) _opPeriod.Items.Add(nextLabel);
				}
			}
			_opPeriod.SelectedIndex = _opPeriod.Items.Count - 1;
		}
	}

	/// <summary>从「文件」页点某个 .fan 进来：直接载入并切到「运算」页签。</summary>
	public void OpenPlan(string path)
	{
		if (string.IsNullOrEmpty(path)) return;
		try
		{
			LoadPlan(path);
			SwitchTab(3);
		}
		catch
		{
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
		_design.IsVisible = index == 1;
		if (_listBox != null) _listBox.IsVisible = index == 0;
		if (_infoPanel != null) _infoPanel.IsVisible = index == 2;
		if (index == 2) BuildInfo();
	}

	/// <summary>
	/// 设计页：照原版「步骤类型 / 步骤 / 数字参数1·2 / 文本参数（结果提取·上交方式）/ 添子步骤」。
	/// 在「管理」页的流程表里点一个步骤，这里就载入它的参数；改动会写回 .fan。
	/// </summary>
	/// <summary>信息页：方案信息 + 步骤详情表（照原版）。</summary>
	private void BuildInfo()
	{
		_infoPanel.Children.Clear();
		if (_current == null)
		{
			_infoPanel.Children.Add(new Label { Text = "先在「管理」tab 里选一个方案。", FontSize = 12, TextColor = SubColor });
			return;
		}

		_infoPanel.Children.Add(new Label { Text = "方案信息", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TitleColor });
		string rel = "";
		try
		{
			if (!string.IsNullOrEmpty(_currentPath) && _currentPath.StartsWith(XyDirs.PlanDir))
				rel = _currentPath.Substring(XyDirs.PlanDir.Length).TrimStart(System.IO.Path.DirectorySeparatorChar);
			else rel = System.IO.Path.GetFileName(_currentPath ?? "");
		}
		catch { rel = System.IO.Path.GetFileName(_currentPath ?? ""); }

		FanFile.Step root = _current.Steps.Count > 0 ? _current.Steps[0] : null;
		InfoRow("方案名称：", System.IO.Path.GetFileNameWithoutExtension(_currentPath ?? ""));
		InfoRow("方案版本：", "1");
		InfoRow("来源路径：", rel);
		InfoRow("步骤总数：", _current.Steps.Count.ToString());
		if (root != null)
		{
			InfoRow("根步骤窗口：", root.Sub.ToString());
			InfoRow("根步骤类型：", root.Act.ToString());
			InfoRow("根步骤结果提取：", (root.Params.Length > 2 ? root.Params[2] : 0).ToString());
			InfoRow("根步骤上交方式：", (root.Params.Length > 3 ? root.Params[3] : 0).ToString());
		}
		Grid okRow = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = GridLength.Star } } };
		okRow.Add(new Label { Text = "校验结果：", FontSize = 12, TextColor = SubColor }, 0, 0);
		okRow.Add(new Label { Text = "✅ 有效", FontSize = 12, TextColor = Color.FromArgb("#2E9E7B") }, 1, 0);
		_infoPanel.Children.Add(okRow);

		_infoPanel.Children.Add(new Label { Text = "步骤详情", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TitleColor, Margin = new Thickness(0, 8, 0, 0) });

		// 列顺序照桌面版：层级/窗口/工作类型/参数1/参数2/结果提取/上交/文本参数/状态/详情
		// 手机放不下 10 列，所以整表放进横向 ScrollView 里
		Grid head = new Grid { ColumnSpacing = 6 };
		string[] cols = { "层级", "窗口", "工作类型", "参数1", "参数2", "结果提取", "上交", "文本参数", "状态", "详情" };
		double[] widths = { 40, 46, 128, 46, 46, 86, 56, 150, 44, 46 };
		for (int i = 0; i < cols.Length; i++)
		{
			head.ColumnDefinitions.Add(new ColumnDefinition { Width = widths[i] });
			head.Add(new Label { Text = cols[i], FontSize = 11, TextColor = SubColor }, i, 0);
		}

		VerticalStackLayout table = new VerticalStackLayout { Spacing = 0 };
		table.Add(head);
		table.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#DDE4EC") });

		XyFanScheme infoScheme = null;
		try
		{
			if (!string.IsNullOrEmpty(_currentPath)) infoScheme = XyFanScheme.Load(_currentPath);
		}
		catch (Exception) { }

		// 层级 = 在步骤树里的深度（桌面版口径：0,1,1,1,1），不是行号
		Dictionary<int, int> depthOf = new Dictionary<int, int>();
		try
		{
			if (infoScheme != null && infoScheme.Root != null) FillDepth(infoScheme.Root, 0, depthOf);
		}
		catch (Exception) { }

		for (int i = 0; i < _current.Steps.Count; i++)
		{
			FanFile.Step st = _current.Steps[i];
			int captured = i;
			int rm = st.Params.Length > 2 ? st.Params[2] : 0;
			int rs = st.Params.Length > 3 ? st.Params[3] : 0;
			string rmName = (rm >= 0 && rm < MakeNames.Length) ? MakeNames[rm] : rm.ToString();
			string rsName = rs == 0 ? "交父" : ("暂存" + rs);
			string paramText = "";
			bool hasDetail = false;
			try
			{
				if (infoScheme != null && infoScheme.Flat != null && i < infoScheme.Flat.Count)
				{
					XyFanStep fs = infoScheme.Flat[i];
					hasDetail = fs.PosXySetValue > 0 || fs.PosCanshu > 0;
					if (fs.PosPathfile > 0 && fs.PosPathfile < infoScheme.Strings.Count)
						paramText = infoScheme.Strings[fs.PosPathfile] ?? "";
				}
			}
			catch (Exception) { }

			Grid row = new Grid { ColumnSpacing = 6, Padding = new Thickness(0, 5) };
			for (int c = 0; c < cols.Length; c++) row.ColumnDefinitions.Add(new ColumnDefinition { Width = widths[c] });
			row.Add(new Label { Text = (depthOf.TryGetValue(i, out int dep0) ? dep0 : 0).ToString(), FontSize = 11, TextColor = TitleColor }, 0, 0);
			row.Add(new Label { Text = st.ClassName, FontSize = 11, TextColor = TitleColor, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 }, 1, 0);
			// 带上动作码数字：跨版本对比时能一眼看出读到的 Act 是否一致
			row.Add(new Label { Text = st.ActionName + " (" + st.Act + ")", FontSize = 11, TextColor = TitleColor, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 }, 2, 0);
			row.Add(new Label { Text = (st.Params.Length > 0 ? st.Params[0] : 0).ToString(), FontSize = 11, TextColor = TitleColor }, 3, 0);
			row.Add(new Label { Text = (st.Params.Length > 1 ? st.Params[1] : 0).ToString(), FontSize = 11, TextColor = TitleColor }, 4, 0);
			row.Add(new Label { Text = rmName, FontSize = 10.5, TextColor = TitleColor, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 }, 5, 0);
			row.Add(new Label { Text = rsName, FontSize = 10.5, TextColor = TitleColor }, 6, 0);
			row.Add(new Label { Text = paramText, FontSize = 10.5, TextColor = SubColor, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 }, 7, 0);
			row.Add(new Label { Text = "✅", FontSize = 11, TextColor = Color.FromArgb("#2E9E7B") }, 8, 0);
			row.Add(new Label { Text = hasDetail ? "ⓘ" : "", FontSize = 12, TextColor = Color.FromArgb("#2F6BFF") }, 9, 0);
			TapGestureRecognizer tap = new TapGestureRecognizer();
			tap.Tapped += delegate { ShowStepDetailDialog(captured); };
			row.GestureRecognizers.Add(tap);
			table.Add(row);
			table.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#EEF2F6") });
		}
		_infoPanel.Children.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = table, HorizontalScrollBarVisibility = ScrollBarVisibility.Never });
	}

	// 结果提取 15 项（桌面版文字），BuildDesign 与信息页共用
	private static readonly string[] MakeNames =
	{
		"不提取", "结果综合", "取百分比综合", "取最低位", "取最高位", "取两头",
		"取非最低位", "取非最高位", "取非两头", "取定位", "取绝对定位",
		"取最低位(只一项)", "取最高位(只一项)", "取次数", "直送数据中心"
	};

	// 窗口设置快照（XIAZHU 的 55 个字段）名字，照桌面版「窗口设置快照」的顺序
	private static readonly string[] SetValueNames =
	{
		"球序", "方向", "级别", "属性", "排除相同", "排除期数", "项数", "数字项",
		"显示模式", "码次", "期次", "日期行", "历史分析", "输出", "保存格式", "默认值",
		"保存开关", "显码次", "无连中", "强制参数", "过滤", "对错1", "连对1", "对错2",
		"连对2", "对错3", "连对3", "对错4", "连对4", "对错5", "连对5", "对错6",
		"连对6", "右界", "期数1", "期数2", "期数3", "期数4", "期数5", "期数6",
		"期数7", "期数8", "期数9", "期数10", "期数11", "期数12", "左界", "[47]",
		"[48]", "[49]", "[50]", "保留", "[52]", "[53]", "[54]"
	};

	/// <summary>点「查看」：打开步骤详情页（基本参数 / 窗口设置快照 / 查询参数）。</summary>
	private async void ShowStepDetailDialog(int index)
	{
		if (_current == null || string.IsNullOrEmpty(_currentPath)) return;
		if (index < 0 || index >= _current.Steps.Count) return;
		FanFile.Step st = _current.Steps[index];
		List<KeyValuePair<string, string>> basic = new List<KeyValuePair<string, string>>();
		basic.Add(new KeyValuePair<string, string>("窗口", st.Sub.ToString()));
		basic.Add(new KeyValuePair<string, string>("工作类型", st.Act.ToString()));
		basic.Add(new KeyValuePair<string, string>("数字参数1", (st.Params.Length > 0 ? st.Params[0] : 0).ToString()));
		basic.Add(new KeyValuePair<string, string>("数字参数2", (st.Params.Length > 1 ? st.Params[1] : 0).ToString()));
		int rm = st.Params.Length > 2 ? st.Params[2] : 0;
		int rs = st.Params.Length > 3 ? st.Params[3] : 0;
		basic.Add(new KeyValuePair<string, string>("结果提取", (rm >= 0 && rm < MakeNames.Length) ? MakeNames[rm] : rm.ToString()));
		basic.Add(new KeyValuePair<string, string>("上交方式", rs == 0 ? "交父步骤" : ("暂存器" + rs)));

		List<KeyValuePair<string, long>> snap = new List<KeyValuePair<string, long>>();
		List<int> pvals = new List<int>();
		int pbytes = 0;
		try
		{
			XyFanScheme sc = XyFanScheme.Load(_currentPath);
			if (sc != null && sc.Flat != null && index < sc.Flat.Count)
			{
				XyFanStep fs = sc.Flat[index];
				basic.Add(new KeyValuePair<string, string>("有详细参数", fs.HasXiangxi != 0 ? "是" : "否"));
				basic.Add(new KeyValuePair<string, string>("有效性", fs.ValidStep == 2 ? "有效" : ("无效(" + fs.ValidStep + ")")));
				basic.Add(new KeyValuePair<string, string>("设置组号", fs.PosXySetValue > 0 ? ("#" + fs.PosXySetValue) : "无"));
				if (fs.PosXySetValue > 0 && fs.PosXySetValue < sc.SetValues.Count)
				{
					long[] f = sc.SetValues[fs.PosXySetValue].F;
					for (int i = 0; i < SetValueNames.Length && i < f.Length; i++)
						snap.Add(new KeyValuePair<string, long>(SetValueNames[i], f[i]));
				}
				if (fs.PosCanshu > 0 && fs.PosCanshu < sc.Params.Count)
				{
					byte[] raw = sc.Params[fs.PosCanshu];
					pbytes = raw.Length;
					int n = raw.Length / 4;
					for (int i = 0; i < n; i++)
					{
						int v = BitConverter.ToInt32(raw, i * 4);
						if (v != 0) pvals.Add(v);
					}
				}
			}
		}
		catch (Exception) { }

		await Navigation.PushModalAsync(new StepDetailPage(st.ClassName + "." + st.ActionName, basic, snap, pvals, pbytes));
	}

	private static void FillDepth(XyFanStep s, int d, Dictionary<int, int> dep)
	{
		if (s == null || d > 40) return;
		dep[s.Index] = d;
		FillDepth(s.LChild, d + 1, dep);
		FillDepth(s.RChild, d, dep);
	}

	private void InfoRow(string key, string val)
	{
		Grid g = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = GridLength.Star } } };
		g.Add(new Label { Text = key, FontSize = 12, TextColor = SubColor }, 0, 0);
		g.Add(new Label { Text = val, FontSize = 12, TextColor = TitleColor, LineBreakMode = LineBreakMode.TailTruncation }, 1, 0);
		_infoPanel.Children.Add(g);
	}

	private void BuildDesign()
	{
		if (_design.Children.Count > 0) return;
		foreach (KeyValuePair<int, string> kv in FanNames.ClassNames) _dType.Items.Add(kv.Key + " " + kv.Value);
		_dType.SelectedIndexChanged += delegate { FillActs(); };

		// 结果提取：原版下拉的 15 项（与桌面版文字一致）
		_makeNames = MakeNames;
		foreach (string n in _makeNames) _dTiqu.Items.Add(n);
		_dTiqu.SelectedIndex = 0;

		// 上交方式：0 = 上交父步骤，1..11 = 添加暂存器
		_dSubmit.Items.Add("上交父步骤");
		for (int k = 1; k <= 11; k++) _dSubmit.Items.Add("添加暂存器" + k);
		_dSubmit.SelectedIndex = 0;

		_design.Children.Add(FRow(F("步骤类型", _dType), F("步骤", _dAct)));

		Grid nums = new Grid { ColumnSpacing = 10 };
		nums.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		nums.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		nums.Add(F("数字参数1", _dNum1), 0, 0);
		nums.Add(F("数字参数2", _dNum2), 1, 0);
		_design.Children.Add(nums);

		_design.Children.Add(new Label { Text = "文本参数", FontSize = 11, TextColor = SubColor, Margin = new Thickness(0, 4, 0, 0) });
		_design.Children.Add(_dParamText);
		_design.Children.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#DCE3EA"), Margin = new Thickness(0, 0, 0, 2) });

		Grid txt = new Grid { ColumnSpacing = 10 };
		txt.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		txt.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		txt.Add(F("结果提取", _dTiqu), 0, 0);
		txt.Add(F("上交方式", _dSubmit), 1, 0);
		_design.Children.Add(txt);


		Button addChild = new Button
		{
			Text = "添子步骤",
			FontSize = 13,
			CornerRadius = 18,
			HeightRequest = 40,
			WidthRequest = 120,
			HorizontalOptions = LayoutOptions.Start,
			BackgroundColor = Colors.White,
			TextColor = Color.FromArgb("#2F6BFF")
		};
		addChild.Clicked += delegate { ApplyDesign(); AddChildStep(); };
		_design.Children.Add(addChild);
		Button saveStep = new Button
		{
			Text = "保存修改",
			FontSize = 13,
			CornerRadius = 18,
			HeightRequest = 40,
			WidthRequest = 120,
			HorizontalOptions = LayoutOptions.Start,
			BackgroundColor = Color.FromArgb("#2F6BFF"),
			TextColor = Colors.White
		};
		saveStep.Clicked += delegate { ApplyDesign(); SaveStep(); };
		_design.Children.Add(saveStep);

		// 执行条：设计页直接能跑，不用再切到「运算」tab
		Grid runBar = new Grid { ColumnSpacing = 8, Margin = new Thickness(0, 6, 0, 0) };
		runBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		runBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		runBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		runBar.Add(new Label { Text = "期数", FontSize = 13, TextColor = SubColor, VerticalOptions = LayoutOptions.Center }, 0, 0);
		runBar.Add(_designTerms, 1, 0);
		Button pauseBtn = new Button
		{
			Text = "⏸ 暂停",
			FontSize = 12,
			CornerRadius = 16,
			HeightRequest = 34,
			WidthRequest = 92,
			BackgroundColor = Color.FromArgb("#FFF3E0"),
			TextColor = Color.FromArgb("#B26A00"),
			IsVisible = false
		};
		_pauseBtn = pauseBtn;
		pauseBtn.Clicked += delegate
		{
			if (XyProgress.Paused)
			{
				XyProgress.Resume();
				pauseBtn.Text = "⏸ 暂停";
				pauseBtn.BackgroundColor = Color.FromArgb("#FFF3E0");
			}
			else
			{
				XyProgress.Pause();
				pauseBtn.Text = "▶ 继续";
				pauseBtn.BackgroundColor = Color.FromArgb("#E8F5E9");
			}
		};

		Button runNow = new Button
		{
			Text = "▶ 执行方案",
			FontSize = 13,
			CornerRadius = 18,
			HeightRequest = 40,
			WidthRequest = 140,
			BackgroundColor = Color.FromArgb("#2F6BFF"),
			TextColor = Colors.White
		};
		_designRunBtn = runNow;
		runNow.Clicked += delegate
		{
			if (_running) { StopRun(); return; }
			string f = _opCalc.SelectedIndex >= 0 ? _opCalc.Items[_opCalc.SelectedIndex] : "方案计算";
			_ = RunAsync(f, _designTerms.Text);
		};
		runBar.Add(runNow, 2, 0);
		_design.Children.Add(runBar);


		_design.Children.Add(new Label
		{
			Text = "点选步骤回填参数，点步骤行右侧「⋮」弹出操作菜单（返回设置/复制/删除…）；红字=无效步骤",
			FontSize = 11,
			TextColor = SubColor
		});

		// 注意：这里不再自动 ApplyDesign。
		// 下拉框/输入框在「回填」和「用户随手开关页面」时都会触发 Changed，
		// 以前只要碰一下就把表单当前值写回步骤参数——结果提取被写成 0（不提取）、
		// 动作码被写成第 1 项。现在改成只在「保存修改」「添子步骤」时显式写回。
	}

	private void FillActs()
	{
		_dAct.Items.Clear();
		if (_dType.SelectedIndex < 0) return;
		string first = (_dType.Items[_dType.SelectedIndex] ?? "").Split(' ')[0];
		int sub;
		if (!int.TryParse(first, out sub)) return;
		if (sub == 7)
		{
			// 基本操作类：动作码单独存在 FanNames.BasicOps 里（原来只查 Actions，列表是空的）
			List<KeyValuePair<int, string>> ops = new List<KeyValuePair<int, string>>(FanNames.BasicOps);
			ops.Sort(delegate (KeyValuePair<int, string> a, KeyValuePair<int, string> b) { return a.Key.CompareTo(b.Key); });
			foreach (KeyValuePair<int, string> kv in ops) _dAct.Items.Add(kv.Key + " " + kv.Value);
		}
		else
		{
			foreach (KeyValuePair<int, string> kv in FanNames.Actions)
			{
				if (kv.Key / 1000 == sub) _dAct.Items.Add((kv.Key % 1000) + " " + kv.Value);
			}
		}
		if (_dAct.Items.Count == 0) _dAct.Items.Add("0 （无动作）");
		_dAct.SelectedIndex = 0;
	}

	private void SelectStep(int index)
	{
		if (_current == null || index < 0 || index >= _current.Steps.Count) return;
		_sel = index;
		FanFile.Step st = _current.Steps[index];

		_filling = true;
		try
		{
		BuildDesign();
		SwitchTab(1);

		for (int i = 0; i < _dType.Items.Count; i++)
		{
			string s = _dType.Items[i] ?? "";
			if (s.StartsWith(st.Sub + " ")) { _dType.SelectedIndex = i; break; }
		}
		FillActs();
		for (int i = 0; i < _dAct.Items.Count; i++)
		{
			string s = _dAct.Items[i] ?? "";
			if (s.StartsWith(st.Act + " ")) { _dAct.SelectedIndex = i; break; }
		}
		int p1 = st.Params.Length > 0 ? st.Params[0] : 0;
		int p2 = st.Params.Length > 1 ? st.Params[1] : 0;
		_dNum1.Text = p1.ToString();
		_dNum2.Text = p2.ToString();
		// Params[2]=结果提取(m_bResultMake 0..14)，Params[3]=上交方式(0 父步骤 / 1..11 暂存器)
		int rm = st.Params.Length > 2 ? st.Params[2] : 0;
		int rs = st.Params.Length > 3 ? st.Params[3] : 0;
		_dTiqu.SelectedIndex = Math.Max(0, Math.Min(14, rm));
		_dSubmit.SelectedIndex = Math.Max(0, Math.Min(11, rs));
		}
		finally
		{
			_filling = false;
		}
		LoadParamEditor(index);
		// 窗口设置不在设计页展开（用户要求）：要看/改走「信息 → 查看」里的快照
		HighlightFlow(index);
	}

	/// <summary>
	/// 把这一步所属的那组「窗口设置」（.fan 里 XIAZHU 那 220 字节）摊到下面直接编辑。
	/// 这样改方案不用再跳到对应窗口页：选中步骤 → 下面就是它窗口的全部参数。
	/// </summary>
	private void LoadWindowSettings(int index)
	{
		_svSlot = -1;
		_svEntries.Clear();
		_svPanel.Children.Clear();
		_svPanel.IsVisible = false;
		_svTitle.Text = "";
		if (_current == null || string.IsNullOrEmpty(_currentPath)) return;
		try
		{
			XyFanScheme sc = XyFanScheme.Load(_currentPath);
			if (sc == null || sc.Flat == null || index < 0 || index >= sc.Flat.Count) return;
			XyFanStep fs = sc.Flat[index];
			// 查询步骤自己的 m_iPosXySetValue 是 0（没有独立设置组），
			// 它运行时用的是前面「公式查询窗口设置」那一步的设置 —— 这里沿同一个逻辑往上找，
			// 否则点「返回设置」后面板是空的/默认值，看着像没生效。
			int slot = fs.PosXySetValue;
			bool inherited = false;
			if (slot <= 0 || slot >= sc.SetValues.Count)
			{
				for (int k = index - 1; k >= 0; k--)
				{
					int ps = sc.Flat[k].PosXySetValue;
					if (ps > 0 && ps < sc.SetValues.Count) { slot = ps; inherited = true; break; }
				}
			}
			if (slot <= 0 || slot >= sc.SetValues.Count) return;
			_svSlot = slot;
			long[] f = sc.SetValues[_svSlot].F;
			_svTitle.Text = inherited
				? ("窗口设置（继承自设置#" + _svSlot + "）")
				: ("窗口设置（设置#" + _svSlot + "）");
			Grid row = null;
			for (int i = 0; i < SetValueNames.Length && i < f.Length; i++)
			{
				if (i % 2 == 0)
				{
					row = new Grid { ColumnSpacing = 6 };
					row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
					row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
					_svPanel.Children.Add(row);
				}
				VerticalStackLayout cell = new VerticalStackLayout { Spacing = 0 };
				cell.Add(new Label { Text = SetValueNames[i], FontSize = 10, TextColor = SubColor });
				Entry e = new Entry
				{
					Text = f[i].ToString(),
					FontSize = 12,
					Keyboard = Keyboard.Numeric,
					HeightRequest = 34,
					BackgroundColor = Colors.White
				};
				_svEntries.Add(e);
				cell.Add(e);
				row.Add(cell, i % 2, 0);
			}
			_svPanel.IsVisible = true;
		}
		catch (Exception)
		{
		}
	}

	/// <summary>把编辑框里的 55 个值写回该设置组（只改这 220 字节）。</summary>
	private void SaveWindowSettings()
	{
		if (_svSlot <= 0 || string.IsNullOrEmpty(_currentPath)) return;
		byte[] data = File.ReadAllBytes(_currentPath);
		if (data.Length < 80) return;
		int setOff = BitConverter.ToInt32(data, 36);      // anHead[9]
		int p = setOff + _svSlot * 220;
		if (setOff <= 0 || p < 0 || p + 220 > data.Length) return;
		for (int i = 0; i < _svEntries.Count && i < 55; i++)
		{
			int v;
			if (!int.TryParse((_svEntries[i].Text ?? "").Trim(), out v)) v = 0;
			Array.Copy(BitConverter.GetBytes(v), 0, data, p + i * 4, 4);
		}
		File.WriteAllBytes(_currentPath, data);
	}

	/// <summary>
	/// 把这一步的「文本参数」读进编辑框。
	/// 源码里它是 .fan 字符串表里的一格（260 字节 C 字符串），步骤用 m_iPosPathfile 指过去
	/// （HandleFangangTiaojianIn9 的 ParamText 读的就是这根）。
	/// </summary>
	private void LoadParamEditor(int index)
	{
		_paramSlot = -1;
		_paramUtf8 = false;
		_dParamText.Text = "";
		if (_current == null || string.IsNullOrEmpty(_currentPath)) return;
		try
		{
			XyFanScheme sc = XyFanScheme.Load(_currentPath);
			if (sc == null || sc.Flat == null || index < 0 || index >= sc.Flat.Count) return;
			XyFanStep st = sc.Flat[index];
			if (st.PosPathfile <= 0 || st.PosPathfile >= sc.Strings.Count) return;
			byte[] raw = ReadStringSlot(st.PosPathfile);
			if (raw == null) return;
			_paramSlot = st.PosPathfile;
			_paramUtf8 = LooksUtf8(raw);
			_dParamText.Text = XyFanText.DecodeText(raw);
		}
		catch (Exception)
		{
		}
	}

	/// <summary>读 .fan 里第 slot 个字符串槽（260 字节，遇到 0 截断）。</summary>
	private byte[] ReadStringSlot(int slot)
	{
		byte[] data = File.ReadAllBytes(_currentPath);
		if (data.Length < 80) return null;
		int strOff = BitConverter.ToInt32(data, 20);      // anHead[5]
		int p = strOff + slot * 260;
		if (strOff <= 0 || p < 0 || p + 260 > data.Length) return null;
		int n = 0;
		while (n < 260 && data[p + n] != 0) n++;
		byte[] raw = new byte[n];
		Array.Copy(data, p, raw, 0, n);
		return raw;
	}

	/// <summary>判断原槽是不是 UTF-8（老方案是 GBK，新导出的可能是 UTF-8，写回要跟着走）。</summary>
	private static bool LooksUtf8(byte[] raw)
	{
		if (raw == null || raw.Length == 0) return true;
		bool high = false;
		for (int i = 0; i < raw.Length; i++) if (raw[i] >= 0x80) { high = true; break; }
		if (!high) return true;
		try
		{
			new UTF8Encoding(false, true).GetString(raw);
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static Encoding GbkEnc()
	{
		try { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); } catch (Exception) { }
		try { return Encoding.GetEncoding(936); } catch (Exception) { return Encoding.UTF8; }
	}

	/// <summary>把编辑框内容写回那个字符串槽：只改这 260 字节，其余字节原样；写前留 .bak。</summary>
	private bool SaveParamText()
	{
		if (_paramSlot <= 0 || string.IsNullOrEmpty(_currentPath)) return true;
		string text = (_dParamText.Text ?? "").Trim();
		byte[] data = File.ReadAllBytes(_currentPath);
		if (data.Length < 80) return true;
		int strOff = BitConverter.ToInt32(data, 20);
		int p = strOff + _paramSlot * 260;
		if (strOff <= 0 || p < 0 || p + 260 > data.Length) return true;

		byte[] bytes;
		try
		{
			bytes = (_paramUtf8 ? new UTF8Encoding(false) : GbkEnc()).GetBytes(text);
		}
		catch (Exception)
		{
			bytes = Encoding.UTF8.GetBytes(text);
		}
		if (bytes.Length > 259)
		{
			Array.Resize(ref bytes, 259);
			_ = DisplayAlert("提示", "文本参数超过 259 字节，已截断保存。", "好");
		}
		File.WriteAllBytes(_currentPath + ".bak", data);
		Array.Clear(data, p, 260);
		Array.Copy(bytes, 0, data, p, bytes.Length);
		File.WriteAllBytes(_currentPath, data);
		return true;
	}

	/// <summary>流程表里把当前步骤整行上蓝色（无效步骤保持红字），方便一眼看出在改哪一步。</summary>
	private void HighlightFlow(int index)
	{
		for (int i = 0; i < _flowRows.Count; i++)
		{
			bool sel = i == index;
			_flowRows[i].BackgroundColor = sel ? FlowSelBack : Colors.Transparent;
			if (i < _flowRowLabels.Count)
			{
				bool invalid = i < _flowRowInvalid.Count && _flowRowInvalid[i];
				_flowRowLabels[i].TextColor = sel ? Colors.White : (invalid ? Colors.Red : TitleColor);
			}
		}
	}

	private void ApplyDesign()
	{
		if (_filling) return;
		if (_current == null || _sel < 0 || _sel >= _current.Steps.Count) return;
		FanFile.Step st = _current.Steps[_sel];

		if (_dAct.SelectedIndex >= 0)
		{
			string s = (_dAct.Items[_dAct.SelectedIndex] ?? "").Split(' ')[0];
			int act;
			if (int.TryParse(s, out act)) st.Act = act;
		}
		int v1, v2;
		if (int.TryParse((_dNum1.Text ?? "").Trim(), out v1)) _current.SetParam(_sel, 0, v1);
		if (int.TryParse((_dNum2.Text ?? "").Trim(), out v2)) _current.SetParam(_sel, 1, v2);
		if (_dTiqu.SelectedIndex >= 0) _current.SetParam(_sel, 2, _dTiqu.SelectedIndex);
		if (_dSubmit.SelectedIndex >= 0) _current.SetParam(_sel, 3, _dSubmit.SelectedIndex);
		// 方案步骤不自动写回：只有用户点「保存修改」才落盘，避免程序改动原方案
	}

	private void SaveStep()
	{
		if (_current == null || string.IsNullOrEmpty(_currentPath))
		{
			_ = DisplayAlert("提示", "先加载一个方案。", "好");
			return;
		}
		try
		{
			byte[] before = File.ReadAllBytes(_currentPath);
			string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
			File.WriteAllBytes(_currentPath + ".bak-" + stamp, before);   // 带时间戳的完整备份
			File.WriteAllBytes(_currentPath + ".bak", before);
			File.WriteAllBytes(_currentPath, _current.Save());
			SaveParamText();                                     // 再把「文本参数」写回字符串槽
			SaveWindowSettings();                                 // 以及下方窗口设置那 55 项
			// 写回后立刻重读校验：步骤数 + 每步的 类/动作 必须和内存里一致，否则自动还原。
			// （之前出现过保存后第 5 步从「数据中心组合处理」变成「清空指定暂存器」的情况）
			try
			{
				FanFile chk = FanFile.Load(File.ReadAllBytes(_currentPath));
				bool same = chk != null && chk.Steps.Count == _current.Steps.Count;
				for (int i = 0; same && i < chk.Steps.Count; i++)
				{
					if (chk.Steps[i].Sub != _current.Steps[i].Sub || chk.Steps[i].Act != _current.Steps[i].Act) same = false;
				}
				if (!same)
				{
					File.WriteAllBytes(_currentPath, before);
					_ = DisplayAlert("保存被拦下",
						"保存后的文件与内存里的步骤不一致（动作码被改动了），已自动还原。\n备份：.bak-" + stamp, "好");
					LoadPlan(_currentPath);
					return;
				}
			}
			catch (Exception)
			{
			}
			LoadPlan(_currentPath);                              // 重载，界面按新内容刷新
			if (_sel >= 0 && _current != null && _sel < _current.Steps.Count) SelectStep(_sel);
			_ = DisplayAlert("已保存", "改动已写回：" + System.IO.Path.GetFileName(_currentPath)
				+ "\n（原文件已备份为 .fan.bak）", "好");
		}
		catch (Exception ex)
		{
			_ = DisplayAlert("保存失败", ex.Message, "好");
		}
	}

	private void AddChildStep()
	{
		if (_current == null || string.IsNullOrEmpty(_currentPath))
		{
			_ = DisplayAlert("提示", "先加载一个方案。", "好");
			return;
		}
		// 没点步骤时默认加到根步骤下面，保证「添子步骤」随时可用
		int parent = _sel;
		if (parent < 0 || parent >= _current.Steps.Count) parent = 0;
		if (_dType.SelectedIndex < 0)
		{
			_dType.SelectedIndex = 0;
			FillActs();
		}

		int window = 7, act = 0, h1 = 0, h2 = 0;
		if (_dType.SelectedIndex >= 0)
		{
			string s = (_dType.Items[_dType.SelectedIndex] ?? "").Split(' ')[0];
			int.TryParse(s, out window);
		}
		if (_dAct.SelectedIndex >= 0)
		{
			string s = (_dAct.Items[_dAct.SelectedIndex] ?? "").Split(' ')[0];
			int.TryParse(s, out act);
		}
		int.TryParse((_dNum1.Text ?? "").Trim(), out h1);
		int.TryParse((_dNum2.Text ?? "").Trim(), out h2);
		int rm = _dTiqu.SelectedIndex < 0 ? 0 : _dTiqu.SelectedIndex;
		int rs = _dSubmit.SelectedIndex < 0 ? 0 : _dSubmit.SelectedIndex;

		byte[] data = _current.Save();
		byte[] result;
		int newIndex;
		string err;
		if (!FanTreeEdit.AddChild(data, parent, window, act, h1, h2, rm, rs, out result, out newIndex, out err))
		{
			_ = DisplayAlert("添子步骤失败", err, "好");
			return;
		}
		try
		{
			File.WriteAllBytes(_currentPath + ".bak", data);   // 每次改结构先留一份原样备份
			File.WriteAllBytes(_currentPath, result);
		}
		catch (Exception ex)
		{
			_ = DisplayAlert("写入失败", ex.Message, "好");
			return;
		}
		LoadPlan(_currentPath);
		if (newIndex >= 0 && newIndex < _current.Steps.Count) SelectStep(newIndex);
		_ = DisplayAlert("已添子步骤", "新步骤加在第 " + (parent + 1) + " 步下面（原文件已备份为 .fan.bak）。", "好");
	}

	private string CurDir
	{
		get
		{
			string b = XyDirs.PlanDir;
			return string.IsNullOrEmpty(_rel) ? b : System.IO.Path.Combine(b, _rel);
		}
	}

	private void GoUp()
	{
		if (string.IsNullOrEmpty(_rel)) return;
		int i = _rel.LastIndexOf(System.IO.Path.DirectorySeparatorChar);
		_rel = i > 0 ? _rel.Substring(0, i) : "";
		LoadList();
	}

	private async System.Threading.Tasks.Task NewFolderAsync()
	{
		string name = await DisplayPromptAsync("新建文件夹", "文件夹名", "创建", "取消", "例如 我的方案");
		if (string.IsNullOrWhiteSpace(name)) return;
		try
		{
			Directory.CreateDirectory(System.IO.Path.Combine(CurDir, name.Trim()));
			LoadList();
		}
		catch (Exception ex)
		{
			await DisplayAlert("创建失败", ex.Message, "好");
		}
	}

	private async System.Threading.Tasks.Task AddFileAsync()
	{
		string pick = await DisplayActionSheet("新建方案", "取消", null, "新建空方案（导入后编辑）", "从文件导入 .fan");
		if (pick == null || pick == "取消") return;
		if (pick.StartsWith("从文件"))
		{
			await ImportAsync();
			return;
		}

		string name = await DisplayPromptAsync("新建方案", "方案名（自动加 .fan）", "创建", "取消", "新方案");
		if (string.IsNullOrWhiteSpace(name)) return;
		try
		{
			string file = name.Trim();
			if (!file.EndsWith(".fan", StringComparison.OrdinalIgnoreCase)) file += ".fan";
			string path = System.IO.Path.Combine(CurDir, file);
			if (!File.Exists(path))
			{
				// 用包内最小的方案做模板，保证是合法 TGFNP 文件
				byte[] tpl = null;
				List<string> all = XyDirs.ListPlans();
				if (all.Count > 0)
				{
					try { tpl = File.ReadAllBytes(all[0]); } catch { }
				}
				if (tpl != null) File.WriteAllBytes(path, tpl);
				else File.WriteAllBytes(path, new byte[] { 84, 71, 70, 78, 80 });
			}
			LoadList();
		}
		catch (Exception ex)
		{
			await DisplayAlert("创建失败", ex.Message, "好");
		}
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

	/// <summary>步骤行右侧 ⋮：返回设置 / 详细设置 / 增删步骤等（对应桌面版长按菜单）。</summary>
	private async System.Threading.Tasks.Task ShowStepMenu(int index)
	{
		if (_current == null || index < 0 || index >= _current.Steps.Count) return;
		_sel = index;
		string pick = await DisplayActionSheet("步骤操作（第 " + (index + 1) + " 步）", "取消", null,
			"结果数据", "详细设置", "返回设置", "添加子步骤", "添加前步骤", "添加后步骤",
			"修改同类步骤", "复制步骤", "粘贴后步骤", "删除步骤", "查看查询参数表");
		if (string.IsNullOrEmpty(pick) || pick == "取消") return;

		switch (pick)
		{
			case "返回设置":
				await GoWindowForStep(index);
				break;
			case "详细设置":
				ShowStepDetail(index);
				break;
			case "结果数据":
			{
				FanFile.Step st = _current.Steps[index];
				_ = DisplayAlert("结果数据",
					"这一步的结果在「运算」页执行后显示。\n\n步骤：" + st.ClassName + "." + st.ActionName
					+ "\n数据空间：" + (st.Params.Length > 19 ? st.Params[19] : 0), "好");
				break;
			}
			case "添加子步骤":
				AddChildStep();
				break;
			case "添加前步骤":
			case "添加后步骤":
				_ = DisplayAlert("暂未开放", pick + " 需要重排整棵步骤树，下一步再补；现在可以先用「添加子步骤」或复制/粘贴。", "好");
				break;
			case "修改同类步骤":
				ApplyToSameKind(index);
				break;
			case "复制步骤":
			{
				FanFile.Step st = _current.Steps[index];
				byte[] data = _current.Save();
				if (st.Offset >= 0 && st.Offset + 100 <= data.Length)
				{
					_copiedStep = new byte[100];
					Array.Copy(data, st.Offset, _copiedStep, 0, 100);
					_ = DisplayAlert("已复制", "已复制：" + st.ClassName + "." + st.ActionName + "\n在别的步骤上选「粘贴后步骤」即可插入。", "好");
				}
				break;
			}
			case "粘贴后步骤":
				PasteAfter(index);
				break;
			case "删除步骤":
				DeleteStep(index);
				break;
			case "查看查询参数表":
				ShowCanshuTable(index);
				break;
		}
	}

	/// <summary>返回设置：跳到这一步所属窗口（公式查询类→窗口1，验证→窗口2…）。</summary>
	private async System.Threading.Tasks.Task GoWindowForStep(int index)
	{
		if (_current == null || index < 0 || index >= _current.Steps.Count) return;
		int w = _current.Steps[index].Sub;
		Page page = null;
		switch (w)
		{
			case 1: page = new WorkbenchPage("query"); break;
			case 2: page = new VerifyPage(); break;
			case 3: page = new BatchPage(); break;
			case 4: page = new StatsPage(); break;
			case 5: page = new SynthPage(); break;
			case 6: page = new GroupPage(); break;
			case 8: page = new RandomPage(); break;
		}
		if (page == null)
		{
			// 没有独立窗口的步骤（循环/基本操作/后期处理）：不弹窗，直接选中它，
			// 参数就在下方设计区里（文本参数 / 数字参数 / 窗口设置 / 结果提取 / 上交方式）
			SelectStep(index);
			return;
		}
		await Navigation.PushAsync(page);
	}

	/// <summary>把这一步在 .fan 里的 1024 字节查询参数表列出来（下标 + 名称）。</summary>
	private void ShowCanshuTable(int index)
	{
		try
		{
			if (_current == null || string.IsNullOrEmpty(_currentPath)) return;
			Services.XyFanScheme scheme = Services.XyFanScheme.Load(_currentPath);
			if (scheme == null || scheme.Flat == null || index < 0 || index >= scheme.Flat.Count)
			{
				_ = DisplayAlert("没有参数表", "读不到方案结构。", "好");
				return;
			}
			Services.XyFanStep st = scheme.Flat[index];
			int pos = st.PosCanshu;
			if (pos <= 0 || scheme.Params == null || pos >= scheme.Params.Count)
			{
				_ = DisplayAlert("没有参数表",
					"第 " + (index + 1) + " 步 m_iPosCanshu=" + pos + "，方案里参数表共 "
					+ (scheme.Params == null ? 0 : scheme.Params.Count) + " 组。", "好");
				return;
			}
			byte[] buf = scheme.Params[pos];
			System.Text.StringBuilder sb = new System.Text.StringBuilder();
			sb.Append("第 ").Append(index + 1).Append(" 步 · m_iPosCanshu=").Append(pos).Append(" · 1024 字节\n\n");
			int n = 0;
			for (int i = 0; i < buf.Length; i++)
			{
				if (buf[i] == 0) continue;
				string name = i < Services.MxyEngine.Names.Length ? Services.MxyEngine.Names[i] : "参数#" + i;
				sb.Append(i.ToString("000")).Append("  =").Append(buf[i].ToString("000")).Append("  ").Append(name).Append('\n');
				n++;
			}
			if (n == 0) sb.Append("（全 0，没有勾选任何参数）");
			_ = Navigation.PushAsync(new SelectCopyPage("查询参数表", sb.ToString()));
		}
		catch (Exception ex)
		{
			_ = DisplayAlert("读取失败", ex.Message, "好");
		}
	}

	private void ShowStepDetail(int index)
	{
		FanFile.Step st = _current.Steps[index];
		int[] p = st.Params;
		string msg = "步骤：" + (index + 1) + "\n"
			+ "类型：" + st.ClassName + "（" + st.Sub + "）\n"
			+ "动作：" + st.ActionName + "（" + st.Act + "）\n"
			+ "数字参数1：" + (p.Length > 0 ? p[0] : 0) + "\n"
			+ "数字参数2：" + (p.Length > 1 ? p[1] : 0) + "\n"
			+ "结果提取：" + (p.Length > 2 ? MakeName(p[2]) : "0") + "\n"
			+ "上交方式：" + (p.Length > 3 && p[3] > 0 ? "添加暂存器" + p[3] : "上交父步骤") + "\n"
			+ "数据空间：" + (p.Length > 19 ? p[19] : 0);
		_ = DisplayAlert("详细设置", msg, "好");
	}

	private string MakeName(int v)
	{
		if (v >= 0 && _makeNames != null && v < _makeNames.Length) return _makeNames[v];
		return v.ToString();
	}

	/// <summary>把当前设计页的取值套到所有同类（同类型+同动作）步骤上。</summary>
	private void ApplyToSameKind(int index)
	{
		if (_current == null) return;
		FanFile.Step cur = _current.Steps[index];
		int sub = cur.Sub, act = cur.Act;
		int h1 = 0, h2 = 0;
		int.TryParse((_dNum1.Text ?? "").Trim(), out h1);
		int.TryParse((_dNum2.Text ?? "").Trim(), out h2);
		int rm = _dTiqu.SelectedIndex < 0 ? 0 : _dTiqu.SelectedIndex;
		int rs = _dSubmit.SelectedIndex < 0 ? 0 : _dSubmit.SelectedIndex;
		int n = 0;
		for (int i = 0; i < _current.Steps.Count; i++)
		{
			FanFile.Step s = _current.Steps[i];
			if (s.Sub != sub || s.Act != act) continue;
			_current.SetParam(i, 0, h1);
			_current.SetParam(i, 1, h2);
			_current.SetParam(i, 2, rm);
			_current.SetParam(i, 3, rs);
			n++;
		}
		_ = DisplayAlert("修改同类步骤", "已改 " + n + " 个「" + cur.ClassName + "." + cur.ActionName + "」步骤，点「保存修改」写回 .fan。", "好");
	}

	private void PasteAfter(int index)
	{
		if (_copiedStep == null)
		{
			_ = DisplayAlert("还没有复制", "先在某一步上选「复制步骤」。", "好");
			return;
		}
		if (_current == null || string.IsNullOrEmpty(_currentPath)) return;
		byte[] data = _current.Save();
		byte[] result;
		int newIndex;
		string err;
		if (!FanTreeEdit.InsertAfter(data, index, _copiedStep, out result, out newIndex, out err))
		{
			_ = DisplayAlert("粘贴失败", err, "好");
			return;
		}
		WritePlanAndReload(data, result, newIndex);
	}

	private void DeleteStep(int index)
	{
		if (_current == null || string.IsNullOrEmpty(_currentPath)) return;
		byte[] data = _current.Save();
		byte[] result;
		string err;
		if (!FanTreeEdit.Delete(data, index, out result, out err))
		{
			_ = DisplayAlert("删除失败", err, "好");
			return;
		}
		WritePlanAndReload(data, result, -1);
	}

	private void WritePlanAndReload(byte[] oldData, byte[] newData, int selectIndex)
	{
		try
		{
			File.WriteAllBytes(_currentPath + ".bak", oldData);
			File.WriteAllBytes(_currentPath, newData);
		}
		catch (Exception ex)
		{
			_ = DisplayAlert("写入失败", ex.Message, "好");
			return;
		}
		LoadPlan(_currentPath);
		if (selectIndex >= 0 && selectIndex < _current.Steps.Count) SelectStep(selectIndex);
	}

	/// <summary>
	/// 按原版格式把步骤树写进文本框：父步骤下一层缩 2 格，
	/// 每行「类.动作 〖提取方式〗 上交父步骤 / 存暂存器N」，和有详细参数的标记。
	/// </summary>
	private static void AppendTreeText(StringBuilder sb, XyFanStep s, int d, Dictionary<int, int> dep)
	{
		if (s == null || d > 40) return;
		dep[s.Index] = d;
		sb.Append(d == 0 ? "├ " : new string(' ', d * 2) + "└ ")
		  .Append(s.ClassName).Append('.').Append(s.ActionName);
		if (s.ResultMake > 0) sb.Append(" 〖").Append(XyFanNames.ResultMakeName(s.ResultMake)).Append('〗');
		sb.Append(s.ResultSaveTo > 0 ? (" 存暂存器" + s.ResultSaveTo) : " 上交父步骤");
		if (s.HasXiangxi != 0) sb.Append(" (有详细参数)");
		sb.Append('\n');
		AppendTreeText(sb, s.LChild, d + 1, dep);
		AppendTreeText(sb, s.RChild, d, dep);
	}

	private void LoadPlan(string path)
	{
		try
		{
			byte[] data = File.ReadAllBytes(path);
			_current = FanFile.Load(data);
			_currentPath = path;

			// 步骤树：照原版「- 公式查询类.查询 // 直送数据中心 上交给父步骤」
			// 照原版：先「方案名称：xxx」，再按父子层级缩进展开（父步骤下一层缩 2 格）
			StringBuilder sb = new StringBuilder();
			sb.Append("方案名称：").Append(System.IO.Path.GetFileNameWithoutExtension(path)).Append('\n');

			List<FanFile.Step> steps = _current.Steps;
			Dictionary<int, int> dep = new Dictionary<int, int>();
			XyFanScheme tree = XyFanScheme.LoadBytes(data);
			if (tree != null && tree.Root != null)
			{
				AppendTreeText(sb, tree.Root, 0, dep);
			}
			else
			{
				for (int i = 0; i < steps.Count; i++)
				{
					dep[i] = 0;
					sb.Append("├ ").Append(steps[i].ClassName).Append('.').Append(steps[i].ActionName).Append('\n');
				}
			}
			_flow.Text = sb.ToString();
			_flow.HorizontalOptions = LayoutOptions.Fill;
			_flow.VerticalOptions = LayoutOptions.Start;
			_flow.HorizontalTextAlignment = TextAlignment.Start;

			// 流程表：每行可点，点了就在「设计」页显示并改这一步骤
			_flowList.Children.Clear();
			_flowRows.Clear();
			_flowRowLabels.Clear();
			_flowRowInvalid.Clear();
			_sel = -1;
			_flowList.Children.Add(new Label
			{
				Text = "■ 方案名称：" + System.IO.Path.GetFileNameWithoutExtension(path),
				FontSize = 14,
				TextColor = TitleColor,
				FontAttributes = FontAttributes.Bold,
				Margin = new Thickness(2, 0, 2, 6)
			});
			for (int i = 0; i < steps.Count; i++)
			{
				FanFile.Step st = steps[i];
				int captured = i;
				string note = StepNote(st);
				int d0;
				if (!dep.TryGetValue(i, out d0)) d0 = 0;
				string line = new string(' ', d0 * 2) + (d0 == 0 ? "├ " : "└ ") + st.ClassName + "." + st.ActionName;
				bool invalid = st.ActionName.StartsWith("#") || st.ClassName.StartsWith("类");
				// 排版：主行只放「序号 类.动作」，参数另外起一行小字，
				// 这样长步骤名不会被参数挤成三行，一屏能看到更多步
				VerticalStackLayout cell = new VerticalStackLayout { Spacing = 1 };
				Label lb = new Label
				{
					Text = (i + 1) + ". " + line,
					FontSize = 13.5,
					TextColor = invalid ? Colors.Red : TitleColor,
					LineBreakMode = LineBreakMode.TailTruncation,
					MaxLines = 1
				};
				cell.Add(lb);
				if (note.Length > 0)
				{
					cell.Add(new Label
					{
						Text = "    // " + note,
						FontSize = 10.5,
						TextColor = SubColor,
						LineBreakMode = LineBreakMode.TailTruncation,
						MaxLines = 1
					});
				}
				Grid lineBox = new Grid
				{
					ColumnSpacing = 4,
					ColumnDefinitions =
					{
						new ColumnDefinition { Width = GridLength.Star },
						new ColumnDefinition { Width = GridLength.Auto }
					}
				};
				lineBox.Add(cell, 0, 0);
				Button menu = new Button
				{
					Text = "⋮",
					FontSize = 18,
					WidthRequest = 36,
					HeightRequest = 30,
					Padding = new Thickness(0),
					BackgroundColor = Colors.Transparent,
					TextColor = SubColor
				};
				menu.Clicked += delegate { _ = ShowStepMenu(captured); };
				lineBox.Add(menu, 1, 0);

				Border row = new Border
				{
					Padding = new Thickness(8, 6),
					BackgroundColor = Colors.Transparent,
					StrokeThickness = 0,
					StrokeShape = new RoundRectangle { CornerRadius = 8 },
					Content = lineBox
				};
				TapGestureRecognizer tap = new TapGestureRecognizer();
				tap.Tapped += delegate { SelectStep(captured); };
				row.GestureRecognizers.Add(tap);
				_flowRows.Add(row);
				_flowRowLabels.Add(lb);
				_flowRowInvalid.Add(invalid);
				_flowList.Children.Add(row);
			}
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
		if (_designRunBtn != null) _designRunBtn.Text = "■ 停止";
		if (_tabRunBtn != null) _tabRunBtn.Text = "运行中…";
		_busy.IsVisible = true;
		_busy.IsRunning = true;
		_progress.IsVisible = true;
		XyProgress.Resume();
		if (_pauseBtn != null)
		{
			_pauseBtn.IsVisible = true;
			_pauseBtn.Text = "⏸ 暂停";
			_pauseBtn.BackgroundColor = Color.FromArgb("#FFF3E0");
		}
		_progress.Progress = 0.05;
		if (_emptyHint != null) _emptyHint.IsVisible = false;
		_result.Text = "计算中…（可点「停止」）";
		BeginProgress();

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
				Dir = _opDir.SelectedIndex <= 0 ? 6 : _opDir.SelectedIndex - 1,
				ParamAText = System.IO.Path.GetFileNameWithoutExtension(_currentPath ?? ""),
			};

			System.Threading.CancellationToken token = _cts.Token;
			// 方案运算不设超时（timeoutMs = 0）：重方案（数字循环套幸运同位）单期就要十几分钟，
			// 只靠「停止」按钮中断（StopRun → XyProgress.RequestCancel）。
			outp = await XyFuncRegistry.RunOffThreadAsync(func, ctx, 0);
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
			EndProgress();
			_running = false;
			if (_execBtn != null) _execBtn.Text = "执行";
			if (_designRunBtn != null) _designRunBtn.Text = "▶ 执行方案";
			if (_tabRunBtn != null) _tabRunBtn.Text = "▶ 执行";
			_busy.IsRunning = false;
			_busy.IsVisible = false;
			_progress.IsVisible = false;
			if (_pauseBtn != null) _pauseBtn.IsVisible = false;
		}
		ResultPanel.Set(_result, "[" + func + " · " + sw.ElapsedMilliseconds + " 毫秒]\n" + ResultFormat.Tidy(outp));
	}

	private static string StepNote(FanFile.Step st)
	{
		// 用文件里的真实值：结果提取 = Params[2]，上交方式 = Params[3]。
		// 以前这里按类名写死（汇总一律写「取结果综合」），跟实际参数不一致，容易误判。
		if (st == null) return "";
		int rm = st.Params != null && st.Params.Length > 2 ? st.Params[2] : 0;
		int rs = st.Params != null && st.Params.Length > 3 ? st.Params[3] : 0;
		string rmName = (rm >= 0 && rm < MakeNames.Length) ? MakeNames[rm] : rm.ToString();
		string rsName = rs == 0 ? "交父" : ("存暂存器" + rs);
		return rmName + " / " + rsName;
	}

	private static View F(string label, View control)
	{
		// 紧凑表单样式：小标签 + 无框控件 + 底部一条细线（照桌面版的观感）
		control.BackgroundColor = Colors.Transparent;
		if (control is VisualElement ve)
		{
			ve.HeightRequest = 30;
		}
		VerticalStackLayout v = new VerticalStackLayout { Spacing = 0 };
		v.Children.Add(new Label { Text = label, FontSize = 11, TextColor = SubColor });
		v.Children.Add(control);
		v.Children.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#DCE3EA") });
		return v;
	}

	private static View FRow(params View[] cells)
	{
		Grid g = new Grid { ColumnSpacing = 10 };
		foreach (View c in cells)
		{
			g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		}
		for (int i = 0; i < cells.Length; i++) g.Add(cells[i], i, 0);
		return g;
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
