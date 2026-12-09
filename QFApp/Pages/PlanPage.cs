using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using CommunityToolkit.Maui.Behaviors;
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
	private readonly VerticalStackLayout _design = new VerticalStackLayout { Spacing = 8, IsVisible = false };
	private readonly Picker _dType = new Picker { Title = "步骤类型" };
	private readonly Picker _dAct = new Picker { Title = "步骤" };
	private readonly Entry _dNum1 = new Entry { Text = "0", Keyboard = Keyboard.Numeric };
	private readonly Entry _dNum2 = new Entry { Text = "0", Keyboard = Keyboard.Numeric };
	private readonly Picker _dTiqu = new Picker { Title = "结果提取" };
	// 步骤的文本参数（路径/目录）：桌面版「设置当前循环默认目录」这类就靠它
	private readonly Entry _dText = new Entry { Placeholder = "这个步骤的文本参数（可选目录）", FontSize = 12 };
	private string _dTextLoaded = "";
	private readonly Picker _dSubmit = new Picker { Title = "上交方式" };
	private string[] _makeNames = new string[0];
	private byte[] _copiedStep;
	private readonly VerticalStackLayout _flowList = new VerticalStackLayout { Spacing = 2 };
	// 流程表每一行（点选后整行上蓝色，便于看出当前在改哪一步）
	private readonly List<Border> _flowRows = new List<Border>();
	private readonly List<Label> _flowRowLabels = new List<Label>();
	private readonly List<bool> _flowRowInvalid = new List<bool>();
	private readonly List<bool> _flowRowWarn = new List<bool>();
	// 每次 LoadPlan 时算一遍的逐步校验结果（流程表、信息页、详细设置共用）
	private List<StepCheckResult> _stepChecks = new List<StepCheckResult>();
	// 当前方案的步骤树（填动作名模板里的 %d/%s 时取 m_nWorkHelp1/2 和文本参数）
	private XyFanScheme _tree;
	private static readonly Color FlowSelBack = Color.FromArgb("#2F6BFF");
	private static readonly Color WarnColor = Color.FromArgb("#B26A00");
	// 流程树格式（照逍遥原版截图）：
	//   [-]-■ 方案名称：…        根（方案名称）
	//   [-]-● 类.动作            有子步骤的节点
	//   ├-类.动作                叶子（叶子不加 [-]-）
	// 缩进：每层固定 +2 空格（子步骤在父步骤右边两个字符），一眼看出父子关系。
	// 注意：别用 ⊟（U+229F）—— iOS 中文字体没有这个字形，真机上显示成「日」；
	// 用 ASCII 拼一个方框减号 [-]，任何字体都有。
	private const string TreeNodeMark = "[-]-";
	private const int TreeIndentFirst = 2;   // 第 1 层（根步骤）缩进
	private const int TreeIndentStep = 2;    // 每深一层多缩进的空格
	private Border _listBox;
	private int _sel = -1;
	private readonly Picker _opPeriod = new Picker { Title = "期次", WidthRequest = 130 };
	private readonly Entry _opTerms = new Entry { Text = "100", Keyboard = Keyboard.Numeric, WidthRequest = 60 };
	private readonly Picker _opDir = new Picker { Title = "方向", WidthRequest = 100 };
	private readonly Picker _opTongwei = new Picker { Title = "同位" };
	private readonly Picker _opCalc = new Picker { Title = "计算方案" };
	private readonly CheckBox _opDetail = new CheckBox { IsChecked = true };
	private Button _execBtn;
	private readonly ProgressBar _progress = new ProgressBar { Progress = 0, HeightRequest = 4 };
	private readonly ActivityIndicator _busy = new ActivityIndicator { IsRunning = false, IsVisible = false, Color = Color.FromArgb("#2F6BFF") };
	// 计算进度：照原版状态栏「开始时间(13:35:58), 正进行3262623次计算...」
	private readonly Label _progText = new Label { FontSize = 11, TextColor = SubColor, IsVisible = false };
	private IDispatcherTimer _progTimer;
	private bool _running;
	private System.Threading.CancellationTokenSource _cts;

	// ---------------------------------------------------------------- 设置记忆
	// 只记「用户看得见、下次还想沿用」的选项（键统一 plan_ui_ 前缀），
	// 不记选中的步骤索引、剪贴板这类内部状态。
	private const string UiPrefPrefix = "plan_ui_";
	private const string PrefPeriod = UiPrefPrefix + "period";     // 期次（存标签文本，如 2026年342期）
	private const string PrefRounds = UiPrefPrefix + "rounds";     // 连算N期
	private const string PrefDir = UiPrefPrefix + "dir";           // 方向（SelectedIndex）
	private const string PrefTongwei = UiPrefPrefix + "tongwei";   // 同位（SelectedIndex）
	private const string PrefCalc = UiPrefPrefix + "calc";         // 计算方案（SelectedIndex）
	private const string PrefTiqu = UiPrefPrefix + "tiqu";         // 结果提取/提取方式（SelectedIndex）
	private const string PrefDetail = UiPrefPrefix + "detail";     // 详细内容勾选
	private bool _restoringPrefs;   // 正在按 Preferences 恢复：这期间的选择变化不写回，免得把默认值盖掉

	// ---------------------------------------------------------------- 步骤弹出菜单
	// 贴在按下的那一行旁边的小菜单（页面级浮层），点空白处关闭
	private AbsoluteLayout _menuLayer;
	private Border _menuCard;
	private VerticalStackLayout _menuList;
	private ScrollView _pageScroll;
	private Border _flowPanelBox;
	private ScrollView _flowPanelScroll;
	private Label _flowPanelHeader;

	private void StopRun()
	{
		try { _cts?.Cancel(); } catch { }
		// 光取消 _cts 停不住后台计算（RunOffThreadAsync 不看它），必须让内核自己退出：
		// 每次 Bump 都会检查这个标志并抛 OperationCanceledException。
		try { XyProgress.RequestCancel(); } catch { }
		_running = false;
		if (_execBtn != null) _execBtn.Text = "执行";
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
			_progTimer.Tick += delegate { _progText.Text = XyProgress.Line(start); };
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
		Label flowHeader = new Label { Text = "🌳 方案流程（点按选中，长按弹出步骤菜单）", FontSize = 14, TextColor = TitleColor };
		_flowPanelHeader = flowHeader;
		flowIn.Children.Add(flowHeader);
		ScrollView flowScroll = new ScrollView { Content = _flowList, HeightRequest = 270 };
		_flowPanelScroll = flowScroll;
		flowIn.Children.Add(flowScroll);
		flowBox.Content = flowIn;
		_flowPanelBox = flowBox;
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
		op1.Add(F("连算N期（最多100）", _opTerms), 1, 0);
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
		_ops.Children.Add(new ScrollView { Content = _result, HeightRequest = 460 });
		BuildDesign();
		root.Children.Add(_design);
		root.Children.Add(_infoPanel);
		root.Children.Add(_ops);   // 「运算」页签（信息后面第四个）

		// 页面级浮层：方案流程里长按步骤时，小菜单贴在那行旁边弹出；点空白关闭。
		// （MAUI 的 FlyoutBase.ContextFlyout 只在 Mac Catalyst/Windows 生效，iOS 不会弹，
		//   所以这里自己做一个同样形态的小菜单，iOS/Android 都能用。）
		_pageScroll = new ScrollView { Content = root };
		Grid pageHost = new Grid();
		pageHost.Add(_pageScroll);
		_menuLayer = new AbsoluteLayout { IsVisible = false };
		BoxView scrim = new BoxView { Color = Color.FromArgb("#22000000") };
		AbsoluteLayout.SetLayoutBounds(scrim, new Rect(0, 0, 1, 1));
		AbsoluteLayout.SetLayoutFlags(scrim, Microsoft.Maui.Layouts.AbsoluteLayoutFlags.All);
		TapGestureRecognizer closeMenu = new TapGestureRecognizer();
		closeMenu.Tapped += delegate { HideStepMenuPopup(); };
		scrim.GestureRecognizers.Add(closeMenu);
		_menuLayer.Children.Add(scrim);
		_menuList = new VerticalStackLayout { Spacing = 0 };
		_menuCard = new Border
		{
			BackgroundColor = Colors.White,
			Stroke = Color.FromArgb("#D5DBE3"),
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 10 },
			Padding = new Thickness(4),
			Content = _menuList
		};
		_menuLayer.Children.Add(_menuCard);
		pageHost.Add(_menuLayer);
		Content = WindowNav.Pin(this, 6, pageHost);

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

		// 上面是「没存过」时的默认值；存过就用上次的，再挂上「一改就存」的监听
		// 连算期数默认/上限都是 100 期（超过就夹回 100；输入时立刻纠正）
		_opTerms.TextChanged += delegate
		{
			int v;
			if (int.TryParse((_opTerms.Text ?? "").Trim(), out v) && v > 100) _opTerms.Text = "100";
		};
		RestoreUiPrefs();
		HookUiPrefs();

		LoadList();
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		if (DrawStore.Rows.Count == 0 || DrawStore.LoadedType != DrawRepo.Current) await DrawStore.LoadAsync(true);
		// 重建期次列表不算「用户改设置」，这段里不写 Preferences，免得把上次选的期次盖掉
		_restoringPrefs = true;
		try
		{
			_opPeriod.Items.Clear();
			List<Draw> rows = DrawStore.Rows;
			if (rows.Count > 0)
			{
				int from = Math.Max(0, rows.Count - 60);
				for (int i = from; i < rows.Count; i++)
				{
					_opPeriod.Items.Add(rows[i].Date.Substring(0, 4) + "年" + DrawText.Period(rows[i]) + "期");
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
				// 上次选过的期次还在列表里就恢复它；被新开奖挤出 60 期窗口才退回默认的「下一期」
				string savedPeriod = PrefText(PrefPeriod, "");
				int savedIdx = savedPeriod.Length > 0 ? _opPeriod.Items.IndexOf(savedPeriod) : -1;
				_opPeriod.SelectedIndex = savedIdx >= 0 ? savedIdx : _opPeriod.Items.Count - 1;
			}
		}
		finally
		{
			_restoringPrefs = false;
		}
	}

	protected override void OnDisappearing()
	{
		HideStepMenuPopup();
		base.OnDisappearing();
	}

	private static string PrefText(string key, string def)
	{
		try { return Microsoft.Maui.Storage.Preferences.Get(key, def) ?? def; } catch { return def; }
	}

	private static int PrefInt(string key, int def)
	{
		try { return Microsoft.Maui.Storage.Preferences.Get(key, def); } catch { return def; }
	}

	private static bool PrefFlag(string key, bool def)
	{
		try { return Microsoft.Maui.Storage.Preferences.Get(key, def); } catch { return def; }
	}

	private static int PrefIndex(string key, int def, int count)
	{
		if (count <= 0) return -1;
		return Math.Max(0, Math.Min(PrefInt(key, def), count - 1));
	}

	private void SavePref(string key, string value)
	{
		if (_restoringPrefs) return;
		try { Microsoft.Maui.Storage.Preferences.Set(key, value ?? ""); } catch { }
	}

	private void SavePref(string key, int value)
	{
		if (_restoringPrefs) return;
		try { Microsoft.Maui.Storage.Preferences.Set(key, value); } catch { }
	}

	private void SavePref(string key, bool value)
	{
		if (_restoringPrefs) return;
		try { Microsoft.Maui.Storage.Preferences.Set(key, value); } catch { }
	}

	/// <summary>按上次保存的选择恢复「运算/设计」页的控件；没存过就保持构造函数里的默认值。</summary>
	private void RestoreUiPrefs()
	{
		_restoringPrefs = true;
		try
		{
			_opTerms.Text = PrefText(PrefRounds, "100");
			_opDir.SelectedIndex = PrefIndex(PrefDir, 0, _opDir.Items.Count);
			_opTongwei.SelectedIndex = PrefIndex(PrefTongwei, 0, _opTongwei.Items.Count);
			_opCalc.SelectedIndex = PrefIndex(PrefCalc, 0, _opCalc.Items.Count);
			_dTiqu.SelectedIndex = PrefIndex(PrefTiqu, 0, _dTiqu.Items.Count);
			_opDetail.IsChecked = PrefFlag(PrefDetail, true);
			// 期次要等 OnAppearing 建好列表再按标签恢复
		}
		finally
		{
			_restoringPrefs = false;
		}
	}

	/// <summary>用户改哪项就记哪项（恢复阶段被 _restoringPrefs 挡住）。</summary>
	private void HookUiPrefs()
	{
		_opTerms.TextChanged += delegate { SavePref(PrefRounds, _opTerms.Text ?? ""); };
		_opDir.SelectedIndexChanged += delegate { if (_opDir.SelectedIndex >= 0) SavePref(PrefDir, _opDir.SelectedIndex); };
		_opTongwei.SelectedIndexChanged += delegate { if (_opTongwei.SelectedIndex >= 0) SavePref(PrefTongwei, _opTongwei.SelectedIndex); };
		_opCalc.SelectedIndexChanged += delegate { if (_opCalc.SelectedIndex >= 0) SavePref(PrefCalc, _opCalc.SelectedIndex); };
		_dTiqu.SelectedIndexChanged += delegate { if (_dTiqu.SelectedIndex >= 0) SavePref(PrefTiqu, _dTiqu.SelectedIndex); };
		_opDetail.CheckedChanged += delegate { SavePref(PrefDetail, _opDetail.IsChecked); };
		_opPeriod.SelectedIndexChanged += delegate
		{
			if (_opPeriod.SelectedIndex >= 0 && _opPeriod.SelectedIndex < _opPeriod.Items.Count)
				SavePref(PrefPeriod, _opPeriod.Items[_opPeriod.SelectedIndex] ?? "");
		};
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
		HideStepMenuPopup();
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
		// 校验结果：全部步骤都通过才算「有效」；有硬性违规就是无效；
		// 有规则没实现/无法判定时明确写「未校验」，不冒充有效（见下方校验明细）。
		int badSteps = 0, gapSteps = 0;
		for (int i = 0; i < _stepChecks.Count; i++)
		{
			if (_stepChecks[i].State == StepCheckState.Invalid) badSteps++;
			else if (_stepChecks[i].State == StepCheckState.Unchecked) gapSteps++;
		}
		// 结构没读全（校验结果比步骤少）时，缺的那些也按「未校验」算，不能显示成有效
		if (_stepChecks.Count < _current.Steps.Count) gapSteps += _current.Steps.Count - _stepChecks.Count;
		string vtext;
		Color vcolor;
		if (badSteps > 0)
		{
			vtext = "❌ 无效（" + badSteps + " 个步骤无效" + (gapSteps > 0 ? "，" + gapSteps + " 个未校验" : "") + "；整个方案无效）";
			vcolor = Colors.Red;
		}
		else if (gapSteps > 0)
		{
			vtext = "⚠ " + gapSteps + " 个步骤未校验（其余有效）";
			vcolor = WarnColor;
		}
		else
		{
			vtext = "✅ 有效";
			vcolor = Color.FromArgb("#2E9E7B");
		}
		Grid okRow = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = GridLength.Star } } };
		okRow.Add(new Label { Text = "校验结果：", FontSize = 12, TextColor = SubColor }, 0, 0);
		okRow.Add(new Label { Text = vtext, FontSize = 12, TextColor = vcolor, LineBreakMode = LineBreakMode.WordWrap }, 1, 0);
		_infoPanel.Children.Add(okRow);
		_infoPanel.Children.Add(new Label
		{
			Text = "规则来源：FanganXy.cpp:709 按窗口分发到 BaseData.cpp 39366~40126 的 JudgeValidBuzou*；任一步骤无效则整个方案无效。",
			FontSize = 10,
			TextColor = SubColor,
			LineBreakMode = LineBreakMode.WordWrap
		});

		_infoPanel.Children.Add(new Label { Text = "步骤详情", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TitleColor, Margin = new Thickness(0, 8, 0, 0) });

		Grid head = new Grid { ColumnSpacing = 6 };
		string[] cols = { "层级", "窗口", "工作类型", "参数1", "参数2" };
		double[] widths = { 46, 96, 130, 52, 52 };
		for (int i = 0; i < cols.Length; i++)
		{
			head.ColumnDefinitions.Add(new ColumnDefinition { Width = widths[i] });
			head.Add(new Label { Text = cols[i], FontSize = 11, TextColor = SubColor }, i, 0);
		}
		_infoPanel.Children.Add(head);

		for (int i = 0; i < _current.Steps.Count; i++)
		{
			FanFile.Step st = _current.Steps[i];
			Grid row = new Grid { ColumnSpacing = 6 };
			for (int c = 0; c < cols.Length; c++) row.ColumnDefinitions.Add(new ColumnDefinition { Width = widths[c] });
			row.Add(new Label { Text = i.ToString(), FontSize = 11, TextColor = TitleColor }, 0, 0);
			row.Add(new Label { Text = st.Sub.ToString(), FontSize = 11, TextColor = TitleColor }, 1, 0);
			row.Add(new Label { Text = ActionText(i), FontSize = 11, TextColor = TitleColor, LineBreakMode = LineBreakMode.TailTruncation }, 2, 0);
			row.Add(new Label { Text = (st.Params.Length > 0 ? st.Params[0] : 0).ToString(), FontSize = 11, TextColor = TitleColor }, 3, 0);
			row.Add(new Label { Text = (st.Params.Length > 1 ? st.Params[1] : 0).ToString(), FontSize = 11, TextColor = TitleColor }, 4, 0);
			_infoPanel.Children.Add(row);
			_infoPanel.Children.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#EEF2F6") });
		}

		// 校验明细：把每一步「为什么无效 / 哪条规则没校验」列出来，
		// 未实现的规则必须在这里和流程表里看得见，不允许静默当有效。
		if (badSteps > 0 || gapSteps > 0)
		{
			_infoPanel.Children.Add(new Label { Text = "校验明细", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TitleColor, Margin = new Thickness(0, 10, 0, 0) });
			for (int i = 0; i < _stepChecks.Count && i < _current.Steps.Count; i++)
			{
				StepCheckResult cr = _stepChecks[i];
				if (cr.State == StepCheckState.Valid)
				{
					if (cr.Notes.Count == 0) continue;
					string stepName0 = "第 " + (i + 1) + " 步 " + _current.Steps[i].ClassName + "." + ActionText(i);
					_infoPanel.Children.Add(new Label { Text = "· " + stepName0 + "（有效，有说明）", FontSize = 10, TextColor = SubColor, LineBreakMode = LineBreakMode.WordWrap });
					foreach (string n in cr.Notes)
						_infoPanel.Children.Add(new Label { Text = "    · " + n, FontSize = 10, TextColor = SubColor, LineBreakMode = LineBreakMode.WordWrap });
					continue;
				}
				string stepName = "第 " + (i + 1) + " 步 " + _current.Steps[i].ClassName + "." + ActionText(i);
				if (cr.State == StepCheckState.Invalid)
				{
					_infoPanel.Children.Add(new Label { Text = "✗ " + stepName + "（无效）", FontSize = 11, TextColor = Colors.Red, LineBreakMode = LineBreakMode.WordWrap });
					foreach (string w in cr.Why)
						_infoPanel.Children.Add(new Label { Text = "    · " + w, FontSize = 10, TextColor = Colors.Red, LineBreakMode = LineBreakMode.WordWrap });
				}
				else
				{
					_infoPanel.Children.Add(new Label { Text = "? " + stepName + "（未校验）", FontSize = 11, TextColor = WarnColor, LineBreakMode = LineBreakMode.WordWrap });
					foreach (string g in cr.Gaps)
						_infoPanel.Children.Add(new Label { Text = "    · " + g, FontSize = 10, TextColor = WarnColor, LineBreakMode = LineBreakMode.WordWrap });
				}
			}
		}
		_infoPanel.Children.Add(new Label
		{
			Text = "未实现的规则（这些步骤一律显示「未校验」，不当作有效）：① GetValidXyWindowtext(19057) 要读运行时窗口 12~82 的文本框内容，.fan 不保存；② 开奖记录未加载时，依赖 g_nTxRecordTotal 的期次上界/对错期数分段；③ 文本参数（m_iPosPathfile）为空或本机目录不存在——逍遥运行时会从窗口/默认值取，.fan 里读不到。属性/参数下标按内置 81 个参数判，超出的当自定参数处理、只记说明不算无效。",
			FontSize = 10,
			TextColor = SubColor,
			LineBreakMode = LineBreakMode.WordWrap,
			Margin = new Thickness(0, 10, 0, 0)
		});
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
		_makeNames = new[]
		{
			"不提取", "结果综合", "取百分比综合", "取最低位", "取最高位", "取两头",
			"取非最低位", "取非最高位", "取非两头", "取定位", "取绝对定位",
			"取最低位(只一项)", "取最高位(只一项)", "取次数", "直送数据中心"
		};
		foreach (string n in _makeNames) _dTiqu.Items.Add(n);
		_dTiqu.SelectedIndex = 0;

		// 上交方式：0 = 上交父步骤，1..11 = 添加暂存器
		_dSubmit.Items.Add("上交父步骤");
		for (int k = 1; k <= 11; k++) _dSubmit.Items.Add("添加暂存器" + k);
		_dSubmit.SelectedIndex = 0;

		_design.Children.Add(F("步骤类型", _dType));
		_design.Children.Add(F("步骤", _dAct));

		Grid nums = new Grid { ColumnSpacing = 6 };
		nums.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		nums.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		nums.Add(F("数字参数1", _dNum1), 0, 0);
		nums.Add(F("数字参数2", _dNum2), 1, 0);
		_design.Children.Add(nums);

		_design.Children.Add(new Label { Text = "文本参数", FontSize = 14, TextColor = TitleColor, Margin = new Thickness(0, 6, 0, 0) });

		Grid txt = new Grid { ColumnSpacing = 6 };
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
		addChild.Clicked += delegate { AddChildStep(); };
		_design.Children.Add(addChild);
		Grid textRow = new Grid { ColumnSpacing = 8, Margin = new Thickness(0, 6, 0, 0) };
		textRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		textRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		textRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		textRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		textRow.Add(new Label { Text = "目录/文本参数", FontSize = 12, TextColor = Color.FromArgb("#8A97A5"), VerticalOptions = LayoutOptions.Center }, 0, 0);
		textRow.Add(_dText, 1, 0);
		Button pickDir = new Button { Text = "选择目录", FontSize = 12, HeightRequest = 34, Padding = new Thickness(10, 0), CornerRadius = 8, BackgroundColor = Color.FromArgb("#EEF2F6"), TextColor = Color.FromArgb("#1F2A36") };
		pickDir.Clicked += async delegate
		{
			// 走 App 内的文件管理器选目录（不用 iOS 文档选择器），选完直接回填
			string dir = await Pages.FilesPage.PickFolderAsync(this, "选择步骤目录");
			if (!string.IsNullOrEmpty(dir)) _dText.Text = dir;
		};
		textRow.Add(pickDir, 2, 0);
		Button pickFile = new Button { Text = "选择文件", FontSize = 12, HeightRequest = 34, Padding = new Thickness(10, 0), CornerRadius = 8, BackgroundColor = Color.FromArgb("#EEF2F6"), TextColor = Color.FromArgb("#1F2A36") };
		pickFile.Clicked += async delegate
		{
			// 有些步骤（如公式挑选）参数是一个 txt 公式文件
			string file = await Pages.FilesPage.PickAsync(this, "选择步骤参数文件", ".txt|.xyk|.nq|.csv");
			if (!string.IsNullOrEmpty(file)) _dText.Text = file;
		};
		textRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		textRow.Add(pickFile, 3, 0);
		textRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		Button clearDir = new Button { Text = "清空", FontSize = 12, HeightRequest = 34, Padding = new Thickness(10, 0), CornerRadius = 8, BackgroundColor = Color.FromArgb("#EEF2F6"), TextColor = Color.FromArgb("#1F2A36") };
		clearDir.Clicked += delegate { _dText.Text = ""; };
		textRow.Add(clearDir, 4, 0);
		_design.Children.Add(textRow);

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
		saveStep.Clicked += delegate { SaveStep(); };
		_design.Children.Add(saveStep);

		_design.Children.Add(new Label
		{
			Text = "点按步骤选中并回填参数，长按步骤弹出操作菜单（返回设置/复制/删除…）；红字=无效步骤",
			FontSize = 11,
			TextColor = SubColor
		});

		_dAct.SelectedIndexChanged += delegate { ApplyDesign(); };
		_dNum1.TextChanged += delegate { ApplyDesign(); };
		_dNum2.TextChanged += delegate { ApplyDesign(); };
		_dTiqu.SelectedIndexChanged += delegate { ApplyDesign(); };
		_dSubmit.SelectedIndexChanged += delegate { ApplyDesign(); };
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
				if (kv.Key / 1000 == sub) _dAct.Items.Add((kv.Key % 1000) + " " + TmplPreview(kv.Value));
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
		// 历史分析期数（窗口1 动作37）：空/0 时按默认 100 期回显（不点保存不会落盘）
		if (st.Sub == 1 && st.Act == 37 && p1 <= 0) p1 = 100;
		_dNum1.Text = p1.ToString();
		_dNum2.Text = p2.ToString();
		// Params[2]=结果提取(m_bResultMake 0..14)，Params[3]=上交方式(0 父步骤 / 1..11 暂存器)
		int rm = st.Params.Length > 2 ? st.Params[2] : 0;
		int rs = st.Params.Length > 3 ? st.Params[3] : 0;
		_dTiqu.SelectedIndex = Math.Max(0, Math.Min(14, rm));
		_dSubmit.SelectedIndex = Math.Max(0, Math.Min(11, rs));
		// 回显这个步骤自己的文本参数（目录/路径），下次点进来还能看到上次设的目录
		try
		{
			string cur = QFApp.Services.FanParamEdit.GetText(_current, st);
			_dText.Text = cur;
			_dTextLoaded = cur;
		}
		catch
		{
			_dText.Text = "";
			_dTextLoaded = "";
		}
		HighlightFlow(index);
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
				bool warn = i < _flowRowWarn.Count && _flowRowWarn[i];
				_flowRowLabels[i].TextColor = sel ? Colors.White : (invalid ? Colors.Red : (warn ? WarnColor : TitleColor));
			}
		}
	}

	private void ApplyDesign()
	{
		if (_current == null || _sel < 0 || _sel >= _current.Steps.Count) return;
		FanFile.Step st = _current.Steps[_sel];

		if (_dAct.SelectedIndex >= 0)
		{
			string s = (_dAct.Items[_dAct.SelectedIndex] ?? "").Split(' ')[0];
			int act;
			if (int.TryParse(s, out act)) st.Act = act;
		}
		int v1, v2;
		if (int.TryParse((_dNum1.Text ?? "").Trim(), out v1))
		{
			// 历史分析期数（窗口1 动作37）：上限 100 期；超过就夹到 100 并回显
			if (st.Sub == 1 && st.Act == 37 && v1 > 100)
			{
				v1 = 100;
				if ((_dNum1.Text ?? "").Trim() != "100") _dNum1.Text = "100";
			}
			_current.SetParam(_sel, 0, v1);
		}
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
			// 文本参数（目录/路径）改动也一起写回 .fan
			try
			{
				if (_sel >= 0 && _sel < _current.Steps.Count)
				{
					string now = _dText.Text ?? "";
					if (!string.Equals(now, _dTextLoaded, StringComparison.Ordinal))
					{
						if (QFApp.Services.FanParamEdit.SetText(_current, _current.Steps[_sel], now))
							_dTextLoaded = now;
					}
				}
			}
			catch
			{
			}
			File.WriteAllBytes(_currentPath, _current.Save());
			_ = DisplayAlert("已保存", "改动已写回：" + System.IO.Path.GetFileName(_currentPath), "好");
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
		// 历史分析期数（窗口1 动作37）：界面上默认/上限都按 100 期
		if (window == 1 && act == 37)
		{
			if (h1 <= 0) h1 = 100;
			if (h1 > 100) h1 = 100;
		}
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
		string pick = await Pickers.Choose(this, "新建方案", new string[] { "新建空方案（导入后编辑）", "从文件导入 .fan" });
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

	/// <summary>步骤菜单（全屏列表版，保留给别处用）：长按现在走 ShowStepMenuPopup 的行旁小菜单。</summary>
	private async System.Threading.Tasks.Task ShowStepMenu(int index)
	{
		if (_current == null || index < 0 || index >= _current.Steps.Count) return;
		_sel = index;
		string pick = await Pickers.Choose(this, "步骤操作（第 " + (index + 1) + " 步）", StepMenuItems);
		if (string.IsNullOrEmpty(pick) || pick == "取消") return;
		RunStepMenu(index, pick);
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
			// 循环类（窗口0）、基本操作类（窗口7）、方案后期处理类（窗口9）没有独立页面：
			// 给它们弹一个按动作定制的设置窗口（字段照着源码 m_nWorkHelp1/2 和文本参数来）。
			await ShowStepParamEditor(index);
			return;
		}
		await Navigation.PushAsync(page);
	}

	/// <summary>步骤参数编辑窗口的一个字段。</summary>
	private sealed class StepField
	{
		public string Label;
		public string Kind;        // int / pick / text
		public string[] Options;   // pick 用
		public int ParamIndex;     // 0 = m_nWorkHelp1，1 = m_nWorkHelp2
		public int Offset;         // pick：写入值 = SelectedIndex + Offset
		public int Min, Max;
		public int Value;
		public string Text;
		public string Hint;
		public Entry Entry;
		public Picker Picker;
	}

	private static StepField IntField(string label, int paramIndex, int value, int min, int max, string hint = "")
	{
		return new StepField { Label = label, Kind = "int", ParamIndex = paramIndex, Value = value, Min = min, Max = max, Hint = hint ?? "" };
	}

	private static StepField PickField(string label, int paramIndex, int value, string[] options, int offset, string hint = "")
	{
		return new StepField { Label = label, Kind = "pick", ParamIndex = paramIndex, Value = value, Options = options, Offset = offset, Hint = hint ?? "" };
	}

	private static StepField TextField(string label, string text, string hint = "")
	{
		return new StepField { Label = label, Kind = "text", Text = text ?? "", Hint = hint ?? "" };
	}

	/// <summary>按「窗口 + 动作码」列这一步真正需要的参数（照 ChuliFanganWindowN / m_nWorkHelp1/2）。</summary>
	private static List<StepField> BuildStepFields(FanFile.Step st)
	{
		List<StepField> f = new List<StepField>();
		if (st == null) return f;
		int h1 = st.Params != null && st.Params.Length > 0 ? st.Params[0] : 0;
		int h2 = st.Params != null && st.Params.Length > 1 ? st.Params[1] : 0;
		string[] tongwei = { "同位", "最高同位", "最低同位", "绝对同位", "最高绝对同位", "最低绝对同位" };
		switch (st.Sub)
		{
			case 0:   // 目录循环类
				switch (st.Act)
				{
					case 1:   // 数字循环
						f.Add(IntField("起始数", 0, h1, 1, 100000, "从起始数开始，每次 +1"));
						f.Add(IntField("结束数", 1, h2, 1, 100000, "到结束数为止；起始 > 结束时倒着数"));
						break;
					case 3:   // 默认目录的名称循环
						f.Add(PickField("用库", 0, h1, new[] { "通用库 (.txt)", "专用库 (.xyk)" }, 0, "按扩展名挑文件"));
						break;
					case 5:   // 同位循环
						f.Add(IntField("判断期数", 0, h1, 1, 99, "往前看几期的同位"));
						f.Add(PickField("同位模式", 1, h2, tongwei, 1, "对应 m_nWorkHelp2 = 1..6"));
						break;
					case 6:   // 多期计算直送数据中心
						f.Add(IntField("期数", 0, h1, 2, 99, "最近 N 期整批送数据中心"));
						break;
				}
				break;

			case 7:   // 基本操作类
				switch (st.Act)
				{
					case 21:  // 修改当前循环的计算方向
						f.Add(IntField("计算方向", 0, h1, 1, 9, "1..6 平码一~六，7 特别号"));
						break;
					case 22:  // 增减当前循环的期次位置
						f.Add(IntField("增减期次", 0, h1, -1000, 1000, "负数为往前调"));
						break;
					case 23:  // 当前循环数字 → 默认名称
					case 24:  // 默认名称 → 默认目录
					case 27:  // 清空所有文本框
						break;
					case 25:  // 设置当前循环默认目录（文本参数在下面统一加）
					case 26:  // 设置当前循环默认名称
						break;
					case 13:  // 文本框内容添到另一文本框
					case 14:  // 文本框内容替换另一文本框
						f.Add(IntField("源文本框号", 0, h1, 12, 82, "12..82"));
						f.Add(IntField("目标文本框号", 1, h2, 12, 82, "12..82"));
						break;
					case 15:  // 保存到指定文本文件
					case 28:  // 添加到指定文本文件
					case 16:  // 指定文本文件替换文本框
					case 29:  // 指定文本文件添加文本框
						f.Add(IntField("文本框号", 0, h1, 12, 82, "12..82"));
						break;
					default:  // 其余都是「文本框号」
						f.Add(IntField("文本框号", 0, h1, 12, 82, "12..82（原版文本框编号）"));
						break;
				}
				break;

			case 9:   // 方案后期处理类
				switch (st.Act)
				{
					case 1:   // 设置写测试暂存器
						f.Add(PickField("写测试暂存器", 0, h1, new[] { "不允许", "允许" }, 0, "源码固定写 11 号测试暂存器；0=不允许、1=允许"));
						break;
					case 2:   // 默认方案结果的组合提取（组合条件在下面统一加）
						f.Add(IntField("分析期数", 0, h1, 1, 99, ""));
						break;
					case 4:   // 默认方案结果的同位
						f.Add(IntField("判断期数", 0, h1, 1, 99, ""));
						f.Add(PickField("同位模式", 1, h2, tongwei, 1, "对应 m_nWorkHelp2 = 1..6"));
						break;
					case 6:   // 清空指定暂存器
						f.Add(IntField("暂存器号", 0, h1, 1, 11, "1..11"));
						break;
					case 7:   // 暂存器替换文本框
					case 8:   // 暂存器添加文本框
						f.Add(IntField("暂存器号", 0, h1, 1, 11, "1..11"));
						f.Add(IntField("文本框号", 1, h2, 12, 82, "12..82"));
						break;
					case 9:   // 数据中心组合处理（组合条件在下面统一加）
					case 10:  // 数据中心带次数组合处理
						break;
					case 11:  // 默认方案结果送数据中心
						f.Add(IntField("期数", 0, h1, 1, 99, "最近 N 期方案结果送数据中心"));
						break;
					case 12:  // 数据中心显示到文本框
						f.Add(IntField("文本框号", 0, h1, 12, 82, "12..82"));
						break;
				}
				break;
		}
		return f;
	}

	/// <summary>这一步要不要文本参数（目录/名称/文件路径/组合条件）。</summary>
	private static bool StepNeedsText(FanFile.Step st)
	{
		if (st == null) return false;
		if (st.Sub == 7) return st.Act == 25 || st.Act == 26 || st.Act == 15 || st.Act == 16 || st.Act == 28 || st.Act == 29;
		if (st.Sub == 9) return st.Act == 2 || st.Act == 9 || st.Act == 10;
		return false;
	}

	/// <summary>窗口0/7/9 的步骤设置窗口：按动作给出字段，改完写回 h1/h2/文本参数并重载方案（流程树跟着变）。</summary>
	private async System.Threading.Tasks.Task ShowStepParamEditor(int index)
	{
		if (_current == null || index < 0 || index >= _current.Steps.Count) return;
		FanFile.Step st = _current.Steps[index];
		int rm = st.Params != null && st.Params.Length > 2 ? st.Params[2] : 0;
		int save = st.Params != null && st.Params.Length > 3 ? st.Params[3] : 0;
		string oldText = "";
		bool hasTextSlot = false;
		try
		{
			oldText = FanParamEdit.GetText(_current, st);
			hasTextSlot = FanParamEdit.StringIndex(_current, st) > 0;
		}
		catch
		{
		}

		List<StepField> fields = BuildStepFields(st);
		bool wantsText = StepNeedsText(st);
		if (fields.Count == 0 && !(wantsText && hasTextSlot) && rm == 0 && save == 0)
		{
			await DisplayAlert("该步骤没有可编辑参数",
				"「" + st.ClassName + "." + ActionText(index) + "」这一步没有需要填写的参数"
				+ (wantsText ? "（原方案里也没有它的文本参数槽）" : "") + "。",
				"好");
			return;
		}

		ContentPage page = new ContentPage { Title = "步骤设置", BackgroundColor = PageColor };
		VerticalStackLayout root = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(14, 12, 14, 24) };
		root.Children.Add(new Label
		{
			Text = "第 " + (index + 1) + " 步  " + st.ClassName + "." + ActionText(index),
			FontSize = 15,
			TextColor = TitleColor,
			FontAttributes = FontAttributes.Bold,
			LineBreakMode = LineBreakMode.WordWrap
		});
		root.Children.Add(new Label
		{
			Text = "字段照逍遥源码这一步真正用的参数（m_nWorkHelp1/2、文本参数）。保存后写回方案，流程树会立刻更新。",
			FontSize = 11,
			TextColor = SubColor,
			LineBreakMode = LineBreakMode.WordWrap
		});

		foreach (StepField f in fields)
		{
			if (f.Kind == "int")
			{
				f.Entry = new Entry { Text = f.Value.ToString(), Keyboard = Keyboard.Numeric, FontSize = 14 };
				root.Children.Add(F(f.Label + "（" + f.Min + ".." + f.Max + "）", f.Entry));
			}
			else if (f.Kind == "pick")
			{
				f.Picker = new Picker { Title = f.Label, FontSize = 14 };
				foreach (string o in f.Options) f.Picker.Items.Add(o);
				f.Picker.SelectedIndex = Math.Max(0, Math.Min(f.Options.Length - 1, f.Value - f.Offset));
				root.Children.Add(F(f.Label, f.Picker));
			}
			else
			{
				f.Entry = new Entry { Text = f.Text ?? "", FontSize = 14 };
				root.Children.Add(F(f.Label, f.Entry));
			}
			if (!string.IsNullOrEmpty(f.Hint))
				root.Children.Add(new Label { Text = f.Hint, FontSize = 10, TextColor = SubColor, LineBreakMode = LineBreakMode.WordWrap });
		}

		StepField textField = null;
		if (wantsText)
		{
			if (hasTextSlot)
			{
				textField = TextField("文本参数", oldText, "目录 / 名称 / 文件路径 / 组合条件");
				textField.Entry = new Entry { Text = oldText ?? "", FontSize = 14 };
				root.Children.Add(F("文本参数", textField.Entry));
				root.Children.Add(new Label { Text = "目录 / 名称 / 文件路径 / 组合条件", FontSize = 10, TextColor = SubColor });
			}
			else
			{
				root.Children.Add(new Label
				{
					Text = "这一步在原方案里没有文本参数槽，这里改不了文本参数。",
					FontSize = 10,
					TextColor = WarnColor,
					LineBreakMode = LineBreakMode.WordWrap
				});
			}
		}

		Picker tiqu = new Picker { Title = "结果提取", FontSize = 14 };
		string[] makes = (_makeNames != null && _makeNames.Length > 0)
			? _makeNames
			: new[] { "不提取", "结果综合", "取最低位", "取最高位", "取次数", "直送数据中心" };
		foreach (string m in makes) tiqu.Items.Add(m);
		tiqu.SelectedIndex = Math.Max(0, Math.Min(makes.Length - 1, rm));
		root.Children.Add(F("结果提取", tiqu));

		Picker submit = new Picker { Title = "上交方式", FontSize = 14 };
		submit.Items.Add("上交父步骤");
		for (int k = 1; k <= 11; k++) submit.Items.Add("添加暂存器" + k);
		submit.SelectedIndex = Math.Max(0, Math.Min(11, save));
		root.Children.Add(F("上交方式", submit));

		Button saveBtn = new Button
		{
			Text = "保存到方案",
			FontSize = 13,
			CornerRadius = 18,
			HeightRequest = 42,
			BackgroundColor = Color.FromArgb("#2F6BFF"),
			TextColor = Colors.White
		};
		Button cancelBtn = new Button
		{
			Text = "取消",
			FontSize = 13,
			CornerRadius = 18,
			HeightRequest = 42,
			BackgroundColor = Color.FromArgb("#EEF2F6"),
			TextColor = TitleColor
		};
		HorizontalStackLayout btns = new HorizontalStackLayout { Spacing = 8, Margin = new Thickness(0, 6, 0, 0) };
		btns.Children.Add(saveBtn);
		btns.Children.Add(cancelBtn);
		root.Children.Add(btns);
		page.Content = new ScrollView { Content = root };
		cancelBtn.Clicked += delegate { _ = Navigation.PopAsync(); };

		saveBtn.Clicked += delegate
		{
			byte[] oldData = _current.Save();
			foreach (StepField f in fields)
			{
				if (f.Kind == "int")
				{
					int v;
					if (!int.TryParse((f.Entry.Text ?? "").Trim(), out v))
					{
						_ = DisplayAlert("参数无效", f.Label + " 要填数字。", "好");
						return;
					}
					if (v < f.Min) v = f.Min;
					if (v > f.Max) v = f.Max;
					_current.SetParam(index, f.ParamIndex, v);
				}
				else if (f.Kind == "pick")
				{
					if (f.Picker.SelectedIndex < 0)
					{
						_ = DisplayAlert("参数无效", "请选择「" + f.Label + "」。", "好");
						return;
					}
					_current.SetParam(index, f.ParamIndex, f.Picker.SelectedIndex + f.Offset);
				}
			}
			if (textField != null && textField.Entry != null)
				FanParamEdit.SetText(_current, st, textField.Entry.Text ?? "");
			if (tiqu.SelectedIndex >= 0) _current.SetParam(index, 2, tiqu.SelectedIndex);
			if (submit.SelectedIndex >= 0) _current.SetParam(index, 3, submit.SelectedIndex);
			byte[] newData = _current.Save();
			WritePlanAndReload(oldData, newData, -1);   // 写 .bak + 方案文件并重载，流程树文字跟着变
			SwitchTab(0);                               // 回到「管理」页，直接看到流程树的新参数
			_ = Navigation.PopAsync();
		};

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
			+ "动作：" + ActionText(index) + "（" + st.Act + "）\n"
			+ "数字参数1：" + (p.Length > 0 ? p[0] : 0) + "\n"
			+ "数字参数2：" + (p.Length > 1 ? p[1] : 0) + "\n"
			+ "结果提取：" + (p.Length > 2 ? MakeName(p[2]) : "0") + "\n"
			+ "上交方式：" + (p.Length > 3 && p[3] > 0 ? "添加暂存器" + p[3] : "上交父步骤") + "\n"
			+ "数据空间：" + (p.Length > 19 ? p[19] : 0);
		if (index >= 0 && index < _stepChecks.Count)
		{
			StepCheckResult cr = _stepChecks[index];
			if (cr.State == StepCheckState.Invalid)
				msg += "\n\n校验：✗ 无效（整个方案无效）\n  · " + string.Join("\n  · ", cr.Why.ToArray());
			else if (cr.State == StepCheckState.Unchecked)
				msg += "\n\n校验：? 未校验（规则暂未实现/无法判定，不当作有效）\n  · " + string.Join("\n  · ", cr.Gaps.ToArray());
			else
				msg += "\n\n校验：✅ 有效";
		}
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
		// 历史分析期数（窗口1 动作37）：上限 100 期，超过夹到 100 并回显
		if (sub == 1 && act == 37 && h1 > 100)
		{
			h1 = 100;
			if ((_dNum1.Text ?? "").Trim() != "100") _dNum1.Text = "100";
		}
		int rm = _dTiqu.SelectedIndex < 0 ? 0 : _dTiqu.SelectedIndex;
		int rs = _dSubmit.SelectedIndex < 0 ? 0 : _dSubmit.SelectedIndex;
		int n = 0;
		for (int i = 0; i < _current.Steps.Count; i++)
		{
			FanFile.Step s = _current.Steps[i];
			// 源码 XiaoYaoDlg.cpp: 修改步骤只比较窗口号 m_bWindow，
			// 同窗口可以换成别的动作，跨窗口一律「步骤类型不同,不能修改」。
			if (s.Sub != cur.Sub) continue;
			int _unused_act = act;
			_current.SetParam(i, 0, h1);
			_current.SetParam(i, 1, h2);
			_current.SetParam(i, 2, rm);
			_current.SetParam(i, 3, rs);
			n++;
		}
		_ = DisplayAlert("修改同类步骤", "已改 " + n + " 个「" + cur.ClassName + "." + ActionText(index) + "」步骤，点「保存修改」写回 .fan。", "好");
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
	private static void AppendTreeText(StringBuilder sb, XyFanStep s, int d, Dictionary<int, int> dep, XyFanScheme sc)
	{
		if (s == null || d > 40) return;
		dep[s.Index] = d;
		sb.Append(d == 0 ? "├ " : new string(' ', d * 2) + "└ ")
		  .Append(s.ClassName).Append('.').Append(StepActionText(sc, s, null));
		if (s.ResultMake > 0) sb.Append(" 〖").Append(XyFanNames.ResultMakeName(s.ResultMake)).Append('〗');
		sb.Append(s.ResultSaveTo > 0 ? (" 存暂存器" + s.ResultSaveTo) : " 上交父步骤");
		if (s.HasXiangxi != 0) sb.Append(" (有详细参数)");
		sb.Append('\n');
		AppendTreeText(sb, s.LChild, d + 1, dep, sc);
		AppendTreeText(sb, s.RChild, d, dep, sc);
	}

	private bool _flowHasInvalid;

	// ======================================================================
	// 步骤动作名里的 C 风格模板占位符（%d / %s）
	//
	// FanNames.Actions 是从桌面版资源里抄来的模板串，例如
	//   「.数字循环 从%d开始到%d结束共%d次」「.设置第N级对错期数 第%d级设为%d期」
	//   「.分组提取(%s)」「.默认方案结果的同位 %d期%s」
	// 原来流程行/信息页直接拼 ActionName，界面上就露出 %d / %s。这里按步骤实际参数填好：
	//   %d 依次取 m_nWorkHelp1(+20)、m_nWorkHelp2(+24)；
	//      数字循环（窗口0/动作1）的第三个 %d 是「共几次」= |h2-h1|+1 ——
	//      跟 XyFanStepExec 里 for(n=a;n<=b;n++) / for(n=a;n>=b;n--) 的循环次数一致（闭区间，可正可反）。
	//   %s 按各动作在 XyFanStepExec 里的实际用法取：
	//      同位循环 / 默认方案结果的同位 → TongweiModeName(h2-1)（源码 mode = m_nWorkHelp2-1）；
	//      各种「(%s)」条件（公式挑选/分组提取/数据中心组合处理）、幸运同位、文件分公式 → m_iPosPathfile 文本参数；
	//      设置写测试暂存器 %s允许 → h1!=0 显示「允许」、h1==0 显示「不允许」；
	//      暂存器替换/添加文本框 暂存器%d -> %s → 「文本框N」（N=m_nWorkHelp2）；
	//      数据中心显示到文本框 %s → 「文本框N」（N=m_nWorkHelp1）；
	//      默认文件级别挑选 %s用库 → 「通用库(.txt)」/「专用库(.xyk)」，照 DefaultFile(zhuanyong) 的取法。
	//   数值取不到填「?」；文本取不到就整段省略（再收掉空的 ()、空逗号、重复空格）。
	//   认不出的 % 序列（如「.设置结果带%号」里的 %号）原样保留 —— 不走 string.Format，免得抛异常。
	// ======================================================================

	/// <summary>把步骤动作模板填成实际参数再显示；结果里不会再出现 %d / %s。</summary>
	private static string StepActionText(XyFanScheme sc, XyFanStep fs, FanFile.Step st)
	{
		int win = fs != null ? fs.Window : (st != null ? st.Sub : -1);
		int act = fs != null ? fs.WorkType : (st != null ? st.Act : -1);
		string tpl = fs != null ? fs.ActionName : (st != null ? st.ActionName : "");
		// XyFanStep.ActionName 带前导「.」（FanFile.Step 的已 TrimStart），这里统一去掉，
		// 免得拼成「目录循环类..数字循环」
		tpl = (tpl ?? "").TrimStart('.');
		if (string.IsNullOrEmpty(tpl) || tpl.IndexOf('%') < 0) return tpl.Trim();
		int h1 = fs != null ? fs.WorkHelp1 : (st != null && st.Params != null && st.Params.Length > 0 ? st.Params[0] : 0);
		int h2 = fs != null ? fs.WorkHelp2 : (st != null && st.Params != null && st.Params.Length > 1 ? st.Params[1] : 0);
		string text = sc != null && fs != null ? StepTextOf(sc, fs) : "";

		List<int> nums = new List<int>(3);
		nums.Add(h1);
		nums.Add(h2);
		if (win == 0 && act == 1) nums.Add(Math.Abs(h2 - h1) + 1);   // 数字循环的「共%d次」

		List<string> strs = new List<string>(2);
		switch (win * 1000 + act)
		{
			case 5:      // .同位循环 %d期%s
			case 9004:   // 默认方案结果的同位 %d期%s
				strs.Add(TongweiName(h2));
				break;
			case 9001:   // 设置写测试暂存器 %s允许（XyFanStepExec: AllowWriteTemp11 = WorkHelp1 != 0）
				strs.Add(h1 != 0 ? "" : "不");
				break;
			case 9007:   // 暂存器替换文本框 暂存器%d -> %s
			case 9008:   // 暂存器添加文本框 暂存器%d -> %s
				strs.Add(h2 > 0 ? "文本框" + h2 : "");
				break;
			case 9012:   // 数据中心显示到文本框 %s
				strs.Add(h1 > 0 ? "文本框" + h1 : "");
				break;
			case 1046:   // 默认文件级别挑选 %s用库（DefaultFile(false) → .txt 通用库）
				strs.Add("通");
				break;
			case 1047:   // 默认文件球模级别挑选（DefaultFile(true) → .xyk 专用库）
			case 1048:   // 默认文件区域级别挑选
				strs.Add("专");
				break;
			default:
				if (!string.IsNullOrEmpty(text)) strs.Add(text);
				break;
		}

		StringBuilder o = new StringBuilder(tpl.Length + 24);
		int ni = 0, si = 0;
		for (int i = 0; i < tpl.Length; i++)
		{
			char c = tpl[i];
			if (c != '%' || i + 1 >= tpl.Length)
			{
				o.Append(c);
				continue;
			}
			int j = i + 1;
			int width = 0;
			while (j < tpl.Length && tpl[j] >= '0' && tpl[j] <= '9')
			{
				width = width * 10 + (tpl[j] - '0');
				j++;
			}
			if (j >= tpl.Length)
			{
				o.Append(c);
				continue;
			}
			char conv = tpl[j];
			if (conv == 'd' || conv == 'i' || conv == 'u')
			{
				string v = ni < nums.Count ? nums[ni].ToString() : "?";
				ni++;
				while (v.Length < width) v = "0" + v;   // %04d 这类补零
				o.Append(v);
				i = j;
			}
			else if (conv == 's')
			{
				if (si < strs.Count) o.Append(strs[si] ?? "");
				si++;
				i = j;
			}
			else
			{
				o.Append(c);   // 「设置结果带%号」的 %号：不是占位符
			}
		}
		string result = o.ToString();
		result = result.Replace("()", "").Replace("（）", "")
			.Replace(",)", ")").Replace("，)", ")")
			.Replace("(,", "(").Replace("(，", "(");
		while (result.IndexOf("  ") >= 0) result = result.Replace("  ", " ");
		return result.Trim();
	}

	/// <summary>同位模式名：源码 mode = m_nWorkHelp2 - 1（1..6）。</summary>
	private static string TongweiName(int h2)
	{
		int mode = h2 - 1;
		if (mode < 0 || mode > 5) return "?";
		return XyFanStepExec.TongweiModeName(mode);
	}

	/// <summary>动作选择列表里的模板预览：%d/%s 换成 #/…，别让模板占位符原样露出来。</summary>
	private static string TmplPreview(string tpl)
	{
		if (string.IsNullOrEmpty(tpl) || tpl.IndexOf('%') < 0) return tpl ?? "";
		StringBuilder o = new StringBuilder(tpl.Length);
		for (int i = 0; i < tpl.Length; i++)
		{
			if (tpl[i] == '%' && i + 1 < tpl.Length)
			{
				int j = i + 1;
				while (j < tpl.Length && tpl[j] >= '0' && tpl[j] <= '9') j++;
				if (j < tpl.Length && (tpl[j] == 'd' || tpl[j] == 'i' || tpl[j] == 'u')) { o.Append('#'); i = j; continue; }
				if (j < tpl.Length && tpl[j] == 's') { o.Append('…'); i = j; continue; }
			}
			o.Append(tpl[i]);
		}
		return o.ToString();
	}

	/// <summary>按步骤序号取已格式化好的动作名（信息页、弹窗、复制提示共用）。</summary>
	private string ActionText(int index)
	{
		if (_current == null || index < 0 || index >= _current.Steps.Count) return "";
		XyFanStep fs = (_tree != null && index < _tree.Flat.Count) ? _tree.Flat[index] : null;
		return StepActionText(_tree, fs, _current.Steps[index]);
	}

	// ======================================================================
	// 方案/步骤有效性校验（界面上原来的 ✗ 和「（无效）」只有「参数勾选数=0」一条，
	// 这里按源码补齐）
	//
	// 源码：FanganXy.cpp:709 JudgeCanshuValid 按 m_bWindow 分发到 BaseData.cpp
	// 39366~40126 的 JudgeValidBuzou*；函数返回 0 就把该步骤 m_bValidStep=0，
	// 整个方案 m_nValidFangan=0（FanganXy.cpp:745「只要有一个条件无效,那么整个方案无效」）。
	// 下面 CheckStep 逐条照抄那些 if(参数不在范围) return 0;，不认识的窗口/动作一律判无效。
	//
	// 数据来源（.fan 每步 100 字节 STEPOFFANGAN，由 XyFanScheme 读出）：
	//   m_bWindow(+17) m_iWorkType(+18) m_nWorkHelp1(+20) m_nWorkHelp2(+24)
	//   m_iPosXySetValue(+92 窗口设置 XIAZHU) m_iPosPathfile(+94 文本参数)
	//   m_iPosCanshu(+96 1024 字节查询参数表)
	//
	// **明确未实现 / 无法判定**（记「未校验」，不能当成有效放行）：
	//   1) GetValidXyWindowtext(BaseData.cpp:19057)：要判断运行中的窗口 12~82 文本框
	//      里有没有内容，.fan 不保存这个运行时状态，只能判「窗口号不合法 → 无效」；
	//   2) 开奖记录没加载（DrawStore.Rows.Count==0）时，依赖 g_nTxRecordTotal 的
	//      期次上界、对错期数分段无法判断；
	//   3) 属性/参数下标超过内置 81 个参数时，可能是「自定参数/自定属性」——
	//      按原口径不判无效、只记一句说明（不走「未校验」）；
	//   4) 文本参数（m_iPosPathfile）为空：.fan 里常常是 0/读不到，逍遥运行时会从
	//      窗口或默认值取，所以只记未校验、不判无效（见 NeedText）；
	//   5) 目录存在性：路径属于用户机器，换台机器结论就不同 → 只记未校验。
	// ======================================================================

	private enum StepCheckState
	{
		Valid,
		Invalid,
		Unchecked
	}

	/// <summary>一个步骤的校验结果；有硬性违规就是 Invalid，否则看有没有没实现的规则。</summary>
	private sealed class StepCheckResult
	{
		public StepCheckState State = StepCheckState.Valid;
		public List<string> Why = new List<string>();   // 判成无效的原因
		public List<string> Gaps = new List<string>();  // 没实现/无法判定的规则
		public List<string> Notes = new List<string>(); // 说明（不影响有效/无效）
		public void Bad(string s) { Why.Add(s); }
		public void Gap(string s) { Gaps.Add(s); }
		public void Note(string s) { Notes.Add(s); }
		public void Finish()
		{
			State = Why.Count > 0 ? StepCheckState.Invalid
				: (Gaps.Count > 0 ? StepCheckState.Unchecked : StepCheckState.Valid);
		}
	}

	private static bool InRange(long v, long lo, long hi) { return v >= lo && v <= hi; }

	/// <summary>内置参数池上限（MxyEngine.Names 的 81 项）；按原口径用它判属性/参数下标。</summary>
	private const int ParamLimit81 = 81;

	private static void Need(StepCheckResult r, bool ok, string why) { if (!ok) r.Bad(why); }

	/// <summary>
	/// 文本参数（m_iPosPathfile）为空：只记「未校验」，不能判无效。
	/// .fan 里这一步常常是 0 或读不到，逍遥运行时会从窗口/默认值取（用户真机反馈：
	/// 「默认方案结果的组合提取」就是因为这条被误判成（无效））。
	/// </summary>
	private static void NeedText(StepCheckResult r, string text, string what)
	{
		if (string.IsNullOrEmpty(text))
			r.Gap(what + "：文本参数为空（.fan 里没存/逍遥运行时会从窗口或默认值取，无法判定）");
	}

	private static string Shorten(string s, int n)
	{
		if (string.IsNullOrEmpty(s)) return "";
		return s.Length <= n ? s : s.Substring(0, n) + "…";
	}

	/// <summary>源码 GetValidXyWindowtext(19057)：工作参数1 → 文本框窗口号；非法返回 0。</summary>
	private static int XyWindowNo(int h)
	{
		switch (h)
		{
			case 11:
			case 12: return 12;
			case 21: return 21;
			case 22: return 22;
			case 31: return 31;
			case 32: return 32;
			case 41: return 41;
			case 42: return 42;
			case 51: return 51;
			case 52: return 52;
			case 61: return 61;
			case 62: return 62;
			case 71:
			case 72: return 72;
			default: return 0;
		}
	}

	/// <summary>CheckTypeShuxingXy(43232)：文本必须正好是属性类别名。
	/// 返回 1=内置 25 类之一，0=空（肯定无效），-1=不认识（可能是自定属性.sh5 的自定义类）。</summary>
	private static int ShuxingNameState(string s)
	{
		if (string.IsNullOrEmpty(s)) return 0;
		foreach (Attr206.Cls c in Attr206.Classes)
		{
			if (string.Equals(c.Name, s, StringComparison.Ordinal)) return 1;
		}
		return -1;
	}

	/// <summary>
	/// 属性类下标：源码判 `0 &lt;= v &lt; g_nTypeCountXiazhu`。
	/// 我们的参数池是 81 个（MxyEngine.Names），超出 81 的下标只可能是「自定参数/自定属性」，
	/// 本地判不了——按原口径**不判无效、不标未校验**，只在执行说明里记一句。
	/// </summary>
	private static void TypeIndexRule(string what, long v, StepCheckResult r)
	{
		if (v < 0) r.Bad(what + "不能是负数（当前 " + v + "）");
		else if (v >= ParamLimit81) r.Note(what + "：" + v + " 超出内置 81 个参数，按自定参数处理（不校验）");
	}

	/// <summary>某一步的 1024 字节查询参数表；没有返回 null（等价源码 ZeroMemory 出来的空表）。</summary>
	private static byte[] CanshuTableOf(XyFanScheme sc, XyFanStep fs)
	{
		if (sc == null || fs == null || fs.PosCanshu <= 0 || fs.PosCanshu >= sc.Params.Count) return null;
		return sc.Params[fs.PosCanshu];
	}

	/// <summary>步骤文本参数（m_iPosPathfile 指向的目录/文件/条件）；没有返回 ""。</summary>
	private static string StepTextOf(XyFanScheme sc, XyFanStep fs)
	{
		if (sc == null || fs == null || fs.PosPathfile <= 0 || fs.PosPathfile >= sc.Strings.Count) return "";
		return sc.Strings[fs.PosPathfile] ?? "";
	}

	/// <summary>步骤自带的窗口设置 XIAZHU（55 个 long）；没有就是全 0（源码 ZeroMemory）。</summary>
	private static long[] SetValuesOf(XyFanScheme sc, XyFanStep fs)
	{
		long[] z = new long[55];
		if (sc != null && fs != null && fs.PosXySetValue > 0 && fs.PosXySetValue < sc.SetValues.Count)
			Array.Copy(sc.SetValues[fs.PosXySetValue].F, z, 55);
		return z;
	}

	/// <summary>参数表里勾了多少项；没有参数表返回 -1。源码只比较前 min(g_nXyCanshuTotal,1024) 字节。</summary>
	private static int CountPickedParams(XyFanScheme sc, XyFanStep fs)
	{
		byte[] tbl = CanshuTableOf(sc, fs);
		if (tbl == null) return -1;
		int n = 0;
		int max = Math.Min(Math.Min(MxyEngine.CanshuMax, 1024), tbl.Length);
		for (int i = 0; i < max; i++) if (tbl[i] > 0) n++;
		return n;
	}

	/// <summary>按窗口分发，逐条照抄源码的 JudgeValidBuzou*。fs=null 表示结构读不出，记未校验。</summary>
	private StepCheckResult CheckStep(XyFanScheme sc, XyFanStep st)
	{
		StepCheckResult r = new StepCheckResult();
		if (st == null)
		{
			r.Gap("读不到这个步骤的 100 字节结构（XyFanScheme 解析失败）");
			r.Finish();
			return r;
		}
		int win = st.Window;
		int act = st.WorkType;
		int h1 = st.WorkHelp1;
		int h2 = st.WorkHelp2;
		string text = StepTextOf(sc, st);
		int canshuTotal = MxyEngine.CanshuMax;   // 源码 g_nXyCanshuTotal
		int total = 0;
		try { total = DrawStore.Rows.Count; } catch { total = 0; }
		bool totalKnown = total > 0;

		switch (win)
		{
			// ---- 窗口0 JudgeValidBuzouHuizongxunhuan(39476) 汇总循环 ----
			case 0:
				switch (act)
				{
					case 0: break;                                  // 汇总
					case 1:                                         // 数字循环(1.. 1..)
						Need(r, InRange(h1, 1, 100000) && InRange(h2, 1, 100000),
							"数字循环：两个计数都要 1..100000（当前 " + h1 + " / " + h2 + "）");
						break;
					case 2: break;                                  // 子目录循环
					case 3:                                         // 名称循环(0 1)
						Need(r, InRange(h1, 0, 1), "名称循环：取值只能是 0 或 1（当前 " + h1 + "）");
						break;
					case 4: break;                                  // 方案循环
					case 5:                                         // 同位循环(1..99 1..6)
						Need(r, InRange(h1, 1, 99) && InRange(h2, 1, 6),
							"同位循环：需要 1..99 / 1..6（当前 " + h1 + " / " + h2 + "）");
						break;
					case 6:                                         // 多期计算直送数据中心(1..99)
						Need(r, InRange(h1, 2, 99), "多期计算直送数据中心：期数需要 2..99（当前 " + h1 + "）");
						break;
					default:
						r.Bad("动作码 " + act + " 不是窗口0（汇总循环）的有效动作");
						break;
				}
				break;

			// ---- 窗口1 JudgeValidBuzouGongshichaxun(39523) 公式查询 ----
			case 1:
				switch (act)
				{
					case 0:                                         // 选择公式查询参数
					{
						int n = CountPickedParams(sc, st);
						Need(r, n > 0, "选择公式查询参数：1024 字节参数表里一个都没勾（源码只比前 min(g_nXyCanshuTotal,1024) 字节）");
						break;
					}
					case 1:                                         // 设置窗口控件值
						CheckXy1Window(SetValuesOf(sc, st), total, totalKnown, r);
						break;
					case 2: case 3: case 4: case 5: case 6: case 7: case 8: case 9: case 10: case 11:
						break;
					case 14: case 15: case 16:                     // 级别挑选(12..82)
						if (h1 == 21) r.Bad("动作" + act + "：级别挑选不能选 21（源码要求 n != 21）");
						else if (XyWindowNo(h1) <= 0) r.Bad("动作" + act + "：工作参数1=" + h1 + " 不是可用的文本框编号（11/12/21/22/31/32/41/42/51/52/61/62/71/72）");
						else r.Gap("动作" + act + "：需要运行时文本框（窗口" + XyWindowNo(h1) + "）里有内容，.fan 不保存该状态");
						break;
					case 12: case 13: case 17: case 18: case 19:   // 文件/幸运同位
						NeedText(r, text, "动作" + act + "（需要公式文件/目录/条件）");
						break;
					case 20: case 22: case 25: case 26: case 27:   // 开关 0/1
						Need(r, InRange(h1, 0, 1), "动作" + act + " 的开关只能是 0 或 1（当前 " + h1 + "）");
						break;
					case 21:                                        // 设置公式级别类型(0..22)
						Need(r, InRange(h1, 0, 22), "公式级别类型需要 0..22（当前 " + h1 + "）");
						break;
					case 23:                                        // 设置公式属性(0..<属性总数)
						TypeIndexRule("公式属性", h1, r);
						break;
					case 24:                                        // 加减公式属性(-100..100)
						Need(r, InRange(h1, -100, 100), "加减公式属性需要 -100..100（当前 " + h1 + "）");
						break;
					case 28:                                        // 排除相同期数(1..100)
						Need(r, InRange(h1, 1, 100), "排除相同期数需要 1..100（当前 " + h1 + "）");
						break;
					case 29: case 44:                               // 公式项数(1..36)
						Need(r, InRange(h1, 1, 36), "公式项数需要 1..36（当前 " + h1 + "）");
						break;
					case 30: case 32: case 34: case 35: case 36: case 38:
						Need(r, InRange(h1, 0, 1), "动作" + act + " 的开关只能是 0 或 1（当前 " + h1 + "）");
						break;
					case 31:                                        // 公式显示选择(0..5)
						Need(r, InRange(h1, 0, 5), "公式显示选择需要 0..5（当前 " + h1 + "）");
						break;
					case 33:                                        // 公式输出选择(0..3)
						Need(r, InRange(h1, 0, 3), "公式输出选择需要 0..3（当前 " + h1 + "）");
						break;
					case 37:                                        // 历史分析期数(2..1000)
						Need(r, InRange(h1, 2, 1000), "历史分析期数需要 2..1000（当前 " + h1 + "）");
						break;
					case 39:                                        // N级对错期数(1..12 1..1000)
						Need(r, InRange(h1, 1, 12) && InRange(h2, 1, 1000),
							"N级对错期数需要 1..12 / 1..1000（当前 " + h1 + " / " + h2 + "）");
						break;
					case 40:                                        // 加减N级对错期数(1..12 -100..100)
						Need(r, InRange(h1, 1, 12) && InRange(h2, -100, 100),
							"加减N级对错期数需要 1..12 / -100..100（当前 " + h1 + " / " + h2 + "）");
						break;
					case 41: case 42:                               // 定位左右界(0..24)
						Need(r, InRange(h1, 0, 24), "定位左右界需要 0..24（当前 " + h1 + "）");
						break;
					case 43:                                        // 设置文本公式属性
					{
						int stx = ShuxingNameState(text);
						if (stx == 0) r.Gap("设置文本公式属性：文本参数为空（运行时可能从窗口/默认值取）");
						else if (stx < 0) r.Gap("设置文本公式属性：文本“" + Shorten(text, 12) + "”不是内置的 25 类名，是否自定属性.sh5 里的自定义类名无法判断");
						break;
					}
					case 45:                                        // 加减公式项数(-35..35)
						Need(r, InRange(h1, -35, 35), "加减公式项数需要 -35..35（当前 " + h1 + "）");
						break;
					case 46: case 47: case 48: break;               // 默认文件级别挑选
					default:
						r.Bad("动作码 " + act + " 不是窗口1（公式查询）的有效动作");
						break;
				}
				break;

			// ---- 窗口2 JudgeValidBuzouGongshiyanzheng(39694) 公式验证 ----
			case 2:
				switch (act)
				{
					case 1:                                         // 设置窗口控件值
						CheckXy2Window(SetValuesOf(sc, st), total, totalKnown, canshuTotal, r);
						break;
					case 2: case 3: case 4: case 5: case 6: case 7: break;
					case 8:                                         // 设置新查询期数(0..<总期数)
						if (!totalKnown) r.Gap("设置新查询期数：开奖记录未加载，上界 g_nTxRecordTotal 无法判断");
						else Need(r, h1 >= 0 && h1 < total, "设置新查询期数需要 0.." + (total - 1) + "（当前 " + h1 + "）");
						break;
					case 9:                                         // 排除相同公式(文本框)
						WindowTextRule(h1, act, r);
						break;
					case 10:                                        // 文件排除相同公式
						NeedText(r, text, "文件排除相同公式（公式文件）");
						break;
					case 11: break;
					case 12:                                        // 随机化公式(文本框)
						WindowTextRule(h1, act, r);
						break;
					case 13:                                        // 文件随机化公式
						NeedText(r, text, "文件随机化公式（公式文件）");
						break;
					case 14: break;
					case 15: case 16: case 17:                     // 公式挑选(文本框/文件)
						NeedText(r, text, "公式挑选（公式文件）");
						break;
					case 18: case 19: case 20:                     // 默认文件公式挑选
						NeedText(r, text, "默认文件公式挑选（公式文件）");
						break;
					default:
						r.Bad("动作码 " + act + " 不是窗口2（公式验证）的有效动作");
						break;
				}
				break;

			// ---- 窗口3 JudgeValidBuzouPiliangjishuan(39764) 批量计算 ----
			case 3:
				switch (act)
				{
					case 1:                                         // 设置窗口控件值
						CheckXy3Window(SetValuesOf(sc, st), total, totalKnown, r);
						break;
					case 2:                                         // 设置批量窗口期数(1..<总期数)
						if (!totalKnown) r.Gap("设置批量窗口期数：开奖记录未加载，上界 g_nTxRecordTotal 无法判断");
						else Need(r, InRange(h1, 1, total - 1), "批量窗口期数需要 1.." + (total - 1) + "（当前 " + h1 + "）");
						break;
					case 3:                                         // 增减批量窗口期数(-100..100)
						Need(r, h1 > -100 && h1 < 100, "增减批量窗口期数需要 -99..99（当前 " + h1 + "）");
						break;
					case 4: case 5: case 6: break;                  // 批量/球模/区域
					case 7: case 8: case 9:
						NeedText(r, text, "文件批量（公式文件）");
						break;
					case 10: case 11: case 12: break;               // 默认公式库批量
					case 13: case 14: case 15:
						NeedText(r, text, "目录批量（目录）");
						break;
					case 16: case 17: case 18: break;               // 默认目录批量
					case 19: case 20: case 21: break;               // 分公式
					case 22: case 23: case 24:
						NeedText(r, text, "文件分公式（公式文件）");
						break;
					case 25: case 26: case 27: case 28: case 29: case 30: break; // 默认库分公式
					default:
						r.Bad("动作码 " + act + " 不是窗口3（批量计算）的有效动作");
						break;
				}
				break;

			// ---- 窗口4 JudgeValidBuzouHaomatongji(39849) 号码统计 ----
			case 4:
				switch (act)
				{
					case 1:                                         // 设置窗口控件值
						CheckXy4Window(SetValuesOf(sc, st), r);
						break;
					case 2: case 4: case 5: case 6: case 10: case 11: break;
					case 7:                                         // 加减公式属性(-100..100)
						Need(r, InRange(h1, -100, 100), "加减公式属性需要 -100..100（当前 " + h1 + "）");
						break;
					case 3:                                         // 删除少于A的行(0..200)
						Need(r, InRange(h1, 0, 200), "删除少于A的行需要 0..200（当前 " + h1 + "）");
						break;
					case 8: case 9: case 12:                        // 连中/连错极限、近期统计
						Need(r, h1 >= 0, "动作" + act + " 需要不小于 0 的期数（当前 " + h1 + "）");
						break;
					default:
						r.Bad("动作码 " + act + " 不是窗口4（号码统计）的有效动作");
						break;
				}
				break;

			// ---- 窗口5 JudgeValidBuzouJieguozonghe(39897) 结果综合 ----
			case 5:
				switch (act)
				{
					case 1:                                         // 设置窗口控件值
						CheckXy5Window(SetValuesOf(sc, st), r);
						break;
					case 2: case 3: break;                          // 文本结果综合/提取
					case 4:                                         // 直接分组统计(1..10000)
						Need(r, InRange(h1, 1, 10000), "直接分组统计需要 1..10000（当前 " + h1 + "）");
						break;
					case 5:                                         // 旋转分组统计(文本框 12..82 且 !=52, 1..10000)
						if (h1 == 52) r.Bad("旋转分组统计：不能用 52 号文本框（源码要求 n != 52）");
						else if (XyWindowNo(h1) <= 0) r.Bad("旋转分组统计：工作参数1=" + h1 + " 不是可用的文本框编号");
						else if (!InRange(h2, 1, 10000)) r.Bad("旋转分组统计：分组数需要 1..10000（当前 " + h2 + "）");
						else r.Gap("旋转分组统计：需要运行时文本框（窗口" + XyWindowNo(h1) + "）里有内容");
						break;
					default:
						r.Bad("动作码 " + act + " 不是窗口5（结果综合）的有效动作");
						break;
				}
				break;

			// ---- 窗口6 JudgeValidBuzouFenzugongneng(39943) 分组功能 ----
			case 6:
				switch (act)
				{
					case 1:                                         // 设置窗口控件值
						CheckXy6Window(SetValuesOf(sc, st), r);
						break;
					case 2:                                         // 设置分析期数(1..100)
						Need(r, InRange(h1, 1, 100), "设置分析期数需要 1..100（当前 " + h1 + "）");
						break;
					case 3:                                         // 分析期数增减(-10..10)
						Need(r, InRange(h1, -10, 10), "分析期数增减需要 -10..10（当前 " + h1 + "）");
						break;
					case 4: case 5: case 6: case 7: case 8: case 9:
					case 10: case 11: case 12: case 13:             // 分组提取/文件分组
						NeedText(r, text, "动作" + act + "（需要公式文件/目录/条件）");
						break;
					case 14:                                        // 文本同位提取(文本框 !=62 + 文本)
						if (h1 == 62) r.Bad("文本同位提取：不能用 62 号文本框（源码要求 n != 62）");
						else if (XyWindowNo(h1) <= 0) r.Bad("文本同位提取：工作参数1=" + h1 + " 不是可用的文本框编号");
						else if (text.Length <= 0) r.Gap("文本同位提取：需要同位条件文本，.fan 里没有（运行时可能从窗口取）");
						else r.Gap("文本同位提取：需要运行时文本框（窗口" + XyWindowNo(h1) + "）里有内容");
						break;
					default:
						r.Bad("动作码 " + act + " 不是窗口6（分组功能）的有效动作");
						break;
				}
				break;

			// ---- 窗口7 JudgeValidBuzouJibencaozuo(40001) 基本操作 ----
			case 7:
				if (act >= 0 && act <= 20)
				{
					// 外层：nRichNo1 = GetValidXyWindowtext(m_nWorkHelp1) 必须 > 0
					int n1 = XyWindowNo(h1);
					if (n1 <= 0)
					{
						r.Bad("动作" + act + "：工作参数1=" + h1 + " 不是可用的文本框编号（11/12/21/22/31/32/41/42/51/52/61/62/71/72）");
						break;
					}
					switch (act)
					{
						case 7:                                     // 文本框提取公式→批量
							if (n1 == 31) r.Bad("文本框提取公式→批量：源文本框不能是 31（源码 nRichNo1 != 31）");
							else r.Gap("动作7：需要运行时文本框（窗口" + n1 + "）里有内容");
							break;
						case 8:                                     // 文本框提取公式→分组
							if (n1 == 61) r.Bad("文本框提取公式→分组：源文本框不能是 61（源码 nRichNo1 != 61）");
							else r.Gap("动作8：需要运行时文本框（窗口" + n1 + "）里有内容");
							break;
						case 9: case 10:                            // 统计结果→综合
							if (n1 == 51) r.Bad("动作" + act + "：源文本框不能是 51（源码 nRichNo1 != 51）");
							else r.Gap("动作" + act + "：需要运行时文本框（窗口" + n1 + "）里有内容");
							break;
						case 11: case 12:                           // 统计结果最低/最高位→统计
							if (n1 == 41) r.Bad("动作" + act + "：源文本框不能是 41（源码 nRichNo1 != 41）");
							else r.Gap("动作" + act + "：需要运行时文本框（窗口" + n1 + "）里有内容");
							break;
						case 13: case 14:                           // 添到/替换另一文本框
						{
							int n2 = XyWindowNo(h2);
							if (n2 <= 0) r.Bad("动作" + act + "：工作参数2=" + h2 + " 不是可用的文本框编号");
							else if (n1 == n2) r.Bad("动作" + act + "：源和目标不能是同一个文本框（都是窗口" + n1 + "）");
							else r.Gap("动作" + act + "：需要两个运行时文本框（窗口" + n1 + " → 窗口" + n2 + "）都有内容");
							break;
						}
						case 15: case 16:                           // 保存到/替换自指定文本文件
							NeedText(r, text, "动作" + act + "（文件）");
							r.Gap("动作" + act + "：还需要运行时文本框（窗口" + n1 + "）里有内容");
							break;
						default:                                    // 0..6、17..20
							r.Gap("动作" + act + "：需要运行时文本框（窗口" + n1 + "）里有内容");
							break;
					}
				}
				else if (act == 21)                             // 修改计算方向(1..9)
					Need(r, h1 > 0 && h1 < 10, "修改当前循环的计算方向需要 1..9（当前 " + h1 + "）");
				else if (act == 22)                             // 增减期次位置(-1000..1000)
					Need(r, InRange(h1, -1000, 1000), "增减当前循环的期次位置需要 -1000..1000（当前 " + h1 + "）");
				else if (act == 23 || act == 24) { }            // 永远有效
				else if (act == 25)                             // 设置当前循环默认目录
				{
					if (text.Length <= 0) r.Gap("设置当前循环默认目录：文本参数为空（运行时可能从窗口/默认值取）");
					else if (!System.IO.Path.IsPathRooted(text)) r.Gap("设置当前循环默认目录：“" + Shorten(text, 16) + "”是相对路径，无法按原版 PathIsDirectory 判目录是否存在");
					else r.Gap("设置当前循环默认目录：目录 " + text + (Directory.Exists(text) ? " 本机存在" : " 本机不存在") + "，目标机器上是否存在无法判断");
				}
				else if (act == 26)                             // 设置当前循环默认名称
					NeedText(r, text, "设置当前循环默认名称");
				else if (act == 27) { }                         // 清空所有文本框：永远有效
				else if (act >= 28 && act <= 37)
				{
					int n1 = XyWindowNo(h1);
					if (n1 <= 0) r.Bad("动作" + act + "：工作参数1=" + h1 + " 不是可用的文本框编号");
					else
					{
						if (act <= 36) NeedText(r, text, "动作" + act + "（文件）");
						r.Gap("动作" + act + "：需要运行时文本框（窗口" + n1 + "）里有内容");
					}
				}
				else
					r.Bad("动作码 " + act + " 不是窗口7（基本操作）的有效动作");
				break;

			// ---- 窗口8 JudgeValidBuzouShuijiGsXy8(39366) 随机公式 ----
			case 8:
				switch (act)
				{
					case 1:                                         // 设置窗口控件值
						CheckXy8Window(SetValuesOf(sc, st), r);
						break;
					case 2: break;                                  // 开始生成公式库
					case 3: case 4: case 5: case 6: case 11:        // 转换/生成到指定目录
						NeedText(r, text, "动作" + act + "（目录）");
						break;
					case 7: case 8: case 9: case 10: case 12: break; // 默认库/默认目录
					default:
						r.Bad("动作码 " + act + " 不是窗口8（随机公式）的有效动作");
						break;
				}
				break;

			// ---- 窗口9 JudgeValidBuzouFaHouchuliXy9(39410) 方案后处理 ----
			case 9:
				switch (act)
				{
					case 1: case 3: case 13: break;
					case 2:                                         // 默认方案结果的组合提取(1..99 + 文本)
						Need(r, InRange(h1, 1, 99), "组合提取：分析期数需要 1..99（当前 " + h1 + "）");
						NeedText(r, text, "组合提取");
						break;
					case 4:                                         // 默认方案结果的同位(1..99 1..6)
						Need(r, InRange(h1, 1, 99) && InRange(h2, 1, 6), "默认方案结果同位需要 1..99 / 1..6（当前 " + h1 + " / " + h2 + "）");
						break;
					case 5: break;                                  // 清空所有暂存器
					case 6:                                         // 清空指定暂存器(1..11)
						Need(r, InRange(h1, 1, 11), "清空指定暂存器需要 1..11（当前 " + h1 + "）");
						break;
					case 7: case 8:                                 // 暂存器 替换/添加 文本框(1..11, 12..82)
						if (!InRange(h1, 1, 11)) r.Bad("动作" + act + "：暂存器号需要 1..11（当前 " + h1 + "）");
						else if (XyWindowNo(h2) <= 0) r.Bad("动作" + act + "：工作参数2=" + h2 + " 不是可用的文本框编号");
						else r.Gap("动作" + act + "：需要运行时文本框（窗口" + XyWindowNo(h2) + "）里有内容");
						break;
					case 9: case 10:                                // 数据中心组合处理
						NeedText(r, text, "数据中心组合处理");
						break;
					case 11:                                        // 默认方案结果送数据中心(1..99)
						Need(r, InRange(h1, 1, 99), "默认方案结果送数据中心需要 1..99（当前 " + h1 + "）");
						break;
					case 12:                                        // 数据中心显示到文本框(12..82)
						if (XyWindowNo(h1) <= 0) r.Bad("数据中心显示到文本框：工作参数1=" + h1 + " 不是可用的文本框编号");
						else r.Gap("数据中心显示到文本框：需要运行时文本框（窗口" + XyWindowNo(h1) + "）");
						break;
					default:
						r.Bad("动作码 " + act + " 不是窗口9（方案后处理）的有效动作");
						break;
				}
				break;

			default:
				r.Bad("窗口号 " + win + " 不在 0..9，源码 switch(m_bWindow) 没有这个分支 → 无效");
				break;
		}
		r.Finish();
		return r;
	}

	/// <summary>只依赖 GetValidXyWindowtext 的规则：窗口号不对直接无效，其余只能记未校验。</summary>
	private static void WindowTextRule(int h, int act, StepCheckResult r)
	{
		int no = XyWindowNo(h);
		if (no <= 0)
		{
			r.Bad("动作" + act + "：工作参数1=" + h + " 不是可用的文本框编号（11/12/21/22/31/32/41/42/51/52/61/62/71/72）");
			return;
		}
		r.Gap("动作" + act + "：需要运行时文本框（窗口" + no + "）里有内容，.fan 不保存该状态");
	}

	/// <summary>JudgeValidXy1Window(32143)：窗口1「查询窗口设置」的数值范围。</summary>
	private static void CheckXy1Window(long[] z, int total, bool totalKnown, StepCheckResult r)
	{
		Need(r, InRange(z[0], 0, 1), "查询窗口设置：球序需要 0..1（当前 " + z[0] + "）");
		Need(r, InRange(z[1], 0, 8), "查询窗口设置：计算方向需要 0..8（当前 " + z[1] + "）");
		TypeIndexRule("查询窗口设置：公式属性", z[3], r);		if (z[4] > 0)
			Need(r, InRange(z[5], 1, 100), "查询窗口设置：排除相同的期数需要 1..100（当前 " + z[5] + "）");
		Need(r, InRange(z[6], 0, 35), "查询窗口设置：公式项数需要 0..35（当前 " + z[6] + "）");
		Need(r, InRange(z[8], 0, 5), "查询窗口设置：显示公式设置需要 0..5（当前 " + z[8] + "）");
		// 源码先把 >= 总期数 的期次位置夹到 总期数-1，再判 >=100，所以只需判夹取后的下界
		if (z[10] < 100) r.Bad("查询窗口设置：当前日期期次需要 ≥100（当前 " + z[10] + "）");
		else if (!totalKnown) r.Gap("查询窗口设置：开奖记录未加载，期次上界 g_nTxRecordTotal 无法判断");
		else Need(r, Math.Min(z[10], (long)total - 1) >= 100, "查询窗口设置：当前日期期次需要 100.." + (total - 1) + "（当前 " + z[10] + "）");
		if (z[11] != 0)
		{
			if (z[12] < 1) r.Bad("查询窗口设置：历史分析期数需要 ≥1（当前 " + z[12] + "）");
			else if (!totalKnown) r.Gap("查询窗口设置：开奖记录未加载，历史分析期数上界 g_nTxRecordTotal-90 无法判断");
			else Need(r, z[12] <= total - 90, "查询窗口设置：历史分析期数需要 1.." + (total - 90) + "（当前 " + z[12] + "）");
		}
		Need(r, InRange(z[13], 0, 5), "查询窗口设置：装载公式文本显示模式需要 0..5（当前 " + z[13] + "）");
		Need(r, InRange(z[33], 0, 24) && InRange(z[53], 0, 24),
			"查询窗口设置：定位左右界需要 0..24（当前 右=" + z[33] + " 左=" + z[53] + "）");
		// JudgeValidXy1Window 还会调 JudgeXy1DuiCuoModeItemsValid(19767)，它返回 0 一样算无效
		CheckXy1DuiCuo(z, total, totalKnown, r);
	}

	/// <summary>JudgeXy1DuiCuoModeItemsValid(19767)：公式级别 / 对错期数 12 段的检查。
	/// 源码返回 0 时 JudgeValidXy1Window(32143) 也判无效。</summary>
	private static void CheckXy1DuiCuo(long[] z, int total, bool totalKnown, StepCheckResult r)
	{
		if (!totalKnown)
		{
			r.Gap("查询窗口设置：开奖记录未加载，对错期数分段（12 段都要 &lt; 期次位置）无法判断");
			return;
		}
		// 源码在调用前已把 >= 总期数 的期次位置夹到 总期数-1，这里同样先夹再判
		long z10 = Math.Min(z[10], (long)total - 1);
		if (z10 < 101)
		{
			r.Bad("查询窗口设置：当前日期期次需要 ≥101（对错期数分段拿它当上界，当前 " + z[10] + "）");
			return;
		}
		bool segBad = false;
		for (int i = 0; i < 12; i++)
		{
			long v = z[41 + i];
			if (v < 0 || v >= z10)
			{
				r.Bad("查询窗口设置：对错期数的第 " + (i + 1) + " 段需要 0.." + (z10 - 1) + "（当前 " + v + "）");
				segBad = true;
				break;
			}
		}
		long nJuli = z[11] != 0 ? z[12] - 1 : 0;
		long nReturn = z[41];
		long nNoSame = (z[4] != 0 ? z[5] : 0) + nJuli;
		if (nReturn < 1 || nNoSame >= z10)
			r.Bad("查询窗口设置：排除期数设置错误（一级期数 " + nReturn + "，排除+间距 " + nNoSame + "，期次位置 " + z10 + "）");
		if (segBad) return;    // 分段数据已经不对，后面的级别合计没有意义
		int lvl = (z[2] < 0 || z[2] > 22) ? 0 : (int)z[2];   // 源码对越界级别按 0 纠正
		long sum = nReturn;
		if (lvl < 5)
		{
			// 一级：只判 nReturn
		}
		else if (lvl < 16)
		{
			// 二级..第 lvl 级：依次加 z[42]..z[37+lvl]
			for (int k = 42; k <= 37 + lvl && k <= 52; k++) sum += z[k];
		}
		else
		{
			// 16..22 级：X期只命中Y期，源码只加 z[44]（18/19 级）或 z[43]
			sum += (lvl == 18 || lvl == 19) ? z[44] : z[43];
		}
		if (sum + nJuli >= z10)
			r.Bad("查询窗口设置：对错期数太大（合计 " + sum + " + 间距 " + nJuli + " ≥ 期次位置 " + z10 + "）");
	}

	/// <summary>JudgeValidXy2Window(32192)：窗口2「验证窗口设置」的数值范围。</summary>
	private static void CheckXy2Window(long[] z, int total, bool totalKnown, int canshuTotal, StepCheckResult r)
	{
		Need(r, InRange(z[1], 0, 8), "验证窗口设置：计算方向需要 0..8（当前 " + z[1] + "）");
		if (!totalKnown) r.Gap("验证窗口设置：开奖记录未加载，查询期数上界 g_nTxRecordTotal-100 无法判断");
		else Need(r, z[37] >= 0 && z[37] <= total - 100, "验证窗口设置：查询的期数需要 0.." + (total - 100) + "（当前 " + z[37] + "）");
		Need(r, InRange(z[20], 0, 1), "验证窗口设置：球序需要 0..1（当前 " + z[20] + "）");
		TypeIndexRule("验证窗口设置：属性", z[21], r);
		for (int k = 22; k <= 29; k++)
			Need(r, z[k] >= 0 && z[k] <= canshuTotal, "验证窗口设置：公式项" + (k - 21) + " 需要 0.." + canshuTotal + "（当前 " + z[k] + "）");
		Need(r, InRange(z[53], 0, 24) && InRange(z[33], 0, 24),
			"验证窗口设置：查询左右界需要 0..24（当前 左=" + z[53] + " 右=" + z[33] + "）");
	}

	/// <summary>JudgeValidXy3Window(32252)：窗口3「批量窗口设置」。</summary>
	private static void CheckXy3Window(long[] z, int total, bool totalKnown, StepCheckResult r)
	{
		Need(r, InRange(z[1], 0, 8), "批量窗口设置：计算方向需要 0..8（当前 " + z[1] + "）");
		if (!totalKnown) r.Gap("批量窗口设置：开奖记录未加载，查询期数上界 g_nTxRecordTotal 无法判断");
		else Need(r, z[9] >= 1 && z[9] < total, "批量窗口设置：查询的期数需要 1.." + (total - 1) + "（当前 " + z[9] + "）");
		Need(r, InRange(z[22], 0, 24) && InRange(z[23], 0, 24),
			"批量窗口设置：左右界需要 0..24（当前 " + z[22] + " / " + z[23] + "）");
		if (z[2] != 0)
			Need(r, InRange(z[3], 1, 100), "批量窗口设置：排除相同期数需要 1..100（当前 " + z[3] + "）");
	}

	/// <summary>JudgeValidXy4Window(32537)：窗口4「统计窗口设置」。</summary>
	private static void CheckXy4Window(long[] z, StepCheckResult r)
	{
		Need(r, InRange(z[1], 0, 8), "统计窗口设置：计算方向需要 0..8（当前 " + z[1] + "）");
		TypeIndexRule("统计窗口设置：转换属性", z[4], r);
		// 源码先把期次夹到 总期数-1，再判 1..总期数-1，所以上界永远成立，只看下界
		Need(r, z[10] >= 1, "统计窗口设置：期次需要 ≥1（当前 " + z[10] + "）");
	}

	/// <summary>JudgeValidXy5Window(32562)：窗口5「综合窗口设置」。</summary>
	private static void CheckXy5Window(long[] z, StepCheckResult r)
	{
		Need(r, InRange(z[1], 0, 8), "综合窗口设置：计算方向需要 0..8（当前 " + z[1] + "）");
		Need(r, z[10] >= 1, "综合窗口设置：期次需要 ≥1（当前 " + z[10] + "）");
	}

	/// <summary>JudgeValidXy6Window(32584)：窗口6「分组窗口设置」。</summary>
	private static void CheckXy6Window(long[] z, StepCheckResult r)
	{
		Need(r, InRange(z[1], 0, 8), "分组窗口设置：计算方向需要 0..8（当前 " + z[1] + "）");
		Need(r, InRange(z[2], 1, 1000000), "分组窗口设置：均分的组数需要 1..1000000（当前 " + z[2] + "）");
		Need(r, z[10] >= 1, "分组窗口设置：结束期次需要 ≥1（当前 " + z[10] + "）");
		Need(r, InRange(z[12], 1, 100), "分组窗口设置：分析期数需要 1..100（当前 " + z[12] + "）");
		Need(r, InRange(z[20], 1, 1000000000), "分组窗口设置：每组条数需要 1..1000000000（当前 " + z[20] + "）");
		Need(r, InRange(z[22], 0, 24) && InRange(z[23], 0, 24),
			"分组窗口设置：左右界需要 0..24（当前 " + z[22] + " / " + z[23] + "）");
	}

	/// <summary>JudgeValidXy8Window(32621)：窗口8「随机公式窗口设置」。</summary>
	private static void CheckXy8Window(long[] z, StepCheckResult r)
	{
		Need(r, InRange(z[0], 0, 2), "随机公式设置：球序需要 0..2（当前 " + z[0] + "）");
		Need(r, InRange(z[1], 0, 8), "随机公式设置：计算方向需要 0..8（当前 " + z[1] + "）");
		Need(r, InRange(z[13], 1, 99), "随机公式设置：排除相同公式的期数需要 1..99（当前 " + z[13] + "）");
		Need(r, InRange(z[14], 1, 100000), "随机公式设置：公式库数需要 1..100000（当前 " + z[14] + "）");
		Need(r, InRange(z[15], 1, 100000), "随机公式设置：公式库开始号需要 1..100000（当前 " + z[15] + "）");
		Need(r, InRange(z[18], 1, 2000), "随机公式设置：过滤总期数需要 1..2000（当前 " + z[18] + "）");
		Need(r, InRange(z[21], 0, 3), "随机公式设置：公式类型需要 0..3（当前 " + z[21] + "）");
	}

	private void LoadPlan(string path)
	{
		HideStepMenuPopup();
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
			_tree = tree;
			if (tree != null && tree.Root != null)
			{
				AppendTreeText(sb, tree.Root, 0, dep, tree);
			}
			else
			{
				for (int i = 0; i < steps.Count; i++)
				{
					dep[i] = 0;
					sb.Append("├ ").Append(steps[i].ClassName).Append('.').Append(StepActionText(null, null, steps[i])).Append('\n');
				}
			}
			_flow.Text = sb.ToString();
			_flow.HorizontalOptions = LayoutOptions.Fill;
			_flow.VerticalOptions = LayoutOptions.Start;
			_flow.HorizontalTextAlignment = TextAlignment.Start;

			_flowHasInvalid = false;
			// 流程表：每行可点，点了就在「设计」页显示并改这一步骤
			_flowList.Children.Clear();
			_flowRows.Clear();
			_flowRowLabels.Clear();
			_flowRowInvalid.Clear();
			_flowRowWarn.Clear();
			_sel = -1;

			// 先逐步骤校验一遍（照源码 JudgeValidBuzou*）：流程表、信息页、详细设置共用这份结果。
			// 无效 = ✗ 红字；有规则没实现/无法判定 = ? 棕字「未校验」，绝不静默当有效。
			_stepChecks = new List<StepCheckResult>(steps.Count);
			int badSteps = 0, gapSteps = 0;
			for (int i = 0; i < steps.Count; i++)
			{
				XyFanStep fs = (tree != null && i < tree.Flat.Count) ? tree.Flat[i] : null;
				StepCheckResult cr;
				try
				{
					cr = CheckStep(tree, fs);
				}
				catch (Exception cex)
				{
					cr = new StepCheckResult();
					cr.Gap("校验异常：" + cex.Message);
					cr.Finish();
				}
				_stepChecks.Add(cr);
				if (cr.State == StepCheckState.Invalid) badSteps++;
				else if (cr.State == StepCheckState.Unchecked) gapSteps++;
			}
			_flowHasInvalid = badSteps > 0;

			string headText = TreeNodeMark + "■ 方案名称：" + System.IO.Path.GetFileNameWithoutExtension(path);
			// 全部有效时标题就是原版那一行；有无效/未校验才在后面补说明
			if (badSteps > 0 || gapSteps > 0)
			{
				headText += "（";
				if (badSteps > 0) headText += "无效：" + badSteps + " 个步骤无效";
				if (badSteps > 0 && gapSteps > 0) headText += "，";
				if (gapSteps > 0) headText += gapSteps + " 个步骤未校验";
				headText += "）";
			}
			_flowList.Children.Add(new Label
			{
				Text = headText,
				FontSize = 14,
				TextColor = badSteps > 0 ? Colors.Red : TitleColor,
				FontAttributes = FontAttributes.Bold,
				Margin = new Thickness(2, 0, 2, 6)
			});
			for (int i = 0; i < steps.Count; i++)
			{
				FanFile.Step st = steps[i];
				int captured = i;
				StepCheckResult cr = i < _stepChecks.Count ? _stepChecks[i] : null;
				bool stepInvalid = cr != null && cr.State == StepCheckState.Invalid;
				bool stepUnchecked = cr != null && cr.State == StepCheckState.Unchecked;
				// 照逍遥原版「方案流程」的格式（⊟ 在 iOS 上缺字形，用 ASCII 的 [-]- 代替）：
				//   [-]-■ 方案名称：xxx                              第 0 层
				//     [-]-● 类.动作 参数明细  // 提取方式 上交方式    有子步骤的节点
				//       ├-类.动作 参数明细  (有详细参数)               叶子
				// 缩进：每层固定 +2 空格，子步骤落在父步骤右边两个字符，一眼看出父子关系
				int d0;
				if (!dep.TryGetValue(i, out d0)) d0 = 0;
				bool hasChild = false;
				int dNext = -1;
				if (i + 1 < steps.Count && dep.TryGetValue(i + 1, out dNext) && dNext > d0) hasChild = true;
				XyFanStep fsLine = (tree != null && i < tree.Flat.Count) ? tree.Flat[i] : null;
				string indent = new string(' ', TreeIndentFirst + d0 * TreeIndentStep);
				string connector = hasChild ? TreeNodeMark + "● " : "├-";
				// ✗/？跟在连接符后面，不破坏树形；完整原因仍附在行尾和信息页
				string mark = stepInvalid ? "✗ " : (stepUnchecked ? "? " : "");
				// 动作名：模板里的数字已经填在文字里（如「数字循环 从4开始到35结束共32次」）
				string action = ActionText(i);
				int winNo = fsLine != null ? fsLine.Window : (st != null ? st.Sub : -1);
				int actNo = fsLine != null ? fsLine.WorkType : (st != null ? st.Act : -1);
				int h1 = fsLine != null ? fsLine.WorkHelp1
					: (st != null && st.Params != null && st.Params.Length > 0 ? st.Params[0] : 0);
				// 设置球序：模板里写死「大小序」，原版显示这一步实际设的球序（m_nWorkHelp1：0 落球序 / 1 大小序）
				if (winNo == 1 && actNo == 20)
					action = "设置球序 " + (h1 == 0 ? "落球序" : "大小序");
				// 参数明细：模板里没写数字的动作才补（基本操作/设置类）；模板带 %d 的不重复
				string detail = FlowParamDetail(fsLine, st);
				// 参数表勾了几个（原版「选择公式查询参数 共44个」）
				int pickCount = -1;
				try { pickCount = CountPickedParams(tree, fsLine); } catch { }
				string pcount = pickCount > 0 ? (" 共" + pickCount + "个") : "";
				// 行尾注释：提取方式 + 上交方式（原版「// 取结果综合 上交给父步骤」）
				string note = StepFlowNote(fsLine, st);
				string verdict = stepInvalid ? "（无效）" : (stepUnchecked ? "（未校验）" : "");
				bool xiangxi = fsLine != null ? fsLine.HasXiangxi != 0
					: (st != null && st.Params != null && st.Params.Length > 4 && (st.Params[4] & 0xFF) != 0);
				string line = indent + connector + mark + st.ClassName + "." + action + detail + pcount
					+ (!hasChild && xiangxi ? "  (有详细参数)" : "") + verdict;
				// 第一处原因直接写在行尾，完整原因在信息页「校验明细」和「详细设置」里
				string vnote = "";
				if (cr != null)
				{
					if (stepInvalid && cr.Why.Count > 0) vnote = "  // " + cr.Why[0];
					else if (stepUnchecked && cr.Gaps.Count > 0) vnote = "  // 未校验：" + cr.Gaps[0];
					else if (!stepInvalid && !stepUnchecked && cr.Notes.Count > 0) vnote = "  // " + cr.Notes[0];
				}
				Label lb = new Label
				{
					Text = line + (note.Length > 0 ? ("  // " + note) : "") + vnote,
					FontSize = d0 == 0 ? 14 : 13,
					TextColor = stepInvalid ? Colors.Red : (stepUnchecked ? WarnColor : TitleColor),
					LineBreakMode = LineBreakMode.WordWrap
				};
				// 行尾不再放「⋮」按钮：整行可点可长按。
				// 点按 = 选中这一步（回填设计页）；长按 = 整行高亮 + 在这一行旁边弹出步骤菜单。
				// 用 Toolkit 的 TouchBehavior 而不是自拼计时器：iOS 上是 UIGestureRecognizer，
				// ScrollView 的 pan 一动就会被取消（不会滑一下弹菜单），滚动手感和原来一样。
				Border row = new Border
				{
					Padding = new Thickness(8, 6),
					BackgroundColor = Colors.Transparent,
					StrokeThickness = 0,
					StrokeShape = new RoundRectangle { CornerRadius = 8 },
					Content = lb
				};
				// 设了 LongPressCommand 后，长按就不会再触发 Command（Toolkit 明确保证），所以点按/长按不会同时响应
				TouchBehavior touch = new TouchBehavior
				{
					LongPressDuration = 500,
					PressedBackgroundColor = Color.FromArgb("#DCE8FF"),   // 按住时的浅色底，先让用户看见按到哪一行
					Command = new Command(() => SelectStep(captured)),
					LongPressCommand = new Command(() =>
					{
						// 长按选中态：整行变蓝，再在这行旁边弹出步骤菜单（点空白关闭）
						HighlightFlow(captured);
						ShowStepMenuPopup(captured, row);
					})
				};
				row.Behaviors.Add(touch);
				_flowRows.Add(row);
				_flowRowLabels.Add(lb);
				_flowRowInvalid.Add(stepInvalid);
				_flowRowWarn.Add(stepUnchecked);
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
		_busy.IsVisible = true;
		_busy.IsRunning = true;
		_progress.IsVisible = true;
		_progress.Progress = 0.05;
		if (_emptyHint != null) _emptyHint.IsVisible = false;
		_result.Text = "计算中…（可点「停止」）";
		BeginProgress();

		Stopwatch sw = Stopwatch.StartNew();
		string outp = "";
		try
		{
			if (DrawStore.Rows.Count == 0 || DrawStore.LoadedType != DrawRepo.Current) await DrawStore.LoadAsync(true);
			_progress.Progress = 0.2;
			await System.Threading.Tasks.Task.Yield();

			int terms;
			if (!int.TryParse((termsText ?? "").Trim(), out terms) || terms < 1) terms = 100;
			if (terms > 100) terms = 100;   // 历史/连算期数统一上限 100 期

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
			_busy.IsRunning = false;
			_busy.IsVisible = false;
			_progress.IsVisible = false;
		}
		// 执行说明：方案里有无效步骤时照原版「整个方案无效」，结果开头先提醒，别让人把它当有效方案用
		if (_flowHasInvalid && !string.IsNullOrEmpty(outp) && !outp.StartsWith("已停止"))
		{
			outp = "[注意] 方案含无效步骤（见「管理」页 ✗），按原版规则整个方案无效，以下结果仅供参考。\n" + outp;
		}
		ResultPanel.Set(_result, "[" + func + " · " + sw.ElapsedMilliseconds + " 毫秒]\n" + ResultFormat.Tidy(outp));
	}

	/// <summary>动作名后面补的参数明细（原版「加减公式项数 1项」「数字循环 从4开始到35结束共32次」）：
	/// 模板里带 %d 的动作，数字已经写在动作名里，这里不重复；只有模板没写数字的动作
	/// （基本操作/设置类）才补 h1 / h2。0 不写。</summary>
	private static string FlowParamDetail(XyFanStep fs, FanFile.Step st)
	{
		int win = fs != null ? fs.Window : (st != null ? st.Sub : -1);
		int act = fs != null ? fs.WorkType : (st != null ? st.Act : -1);
		if (win == 1 && act == 20) return "";   // 设置球序：动作名里已经写了「落球序/大小序」
		string tpl = fs != null ? fs.ActionName : (st != null ? st.ActionName : "");
		if (HasNumberPlaceholder(tpl)) return "";
		int h1 = fs != null ? fs.WorkHelp1
			: (st != null && st.Params != null && st.Params.Length > 0 ? st.Params[0] : 0);
		int h2 = fs != null ? fs.WorkHelp2
			: (st != null && st.Params != null && st.Params.Length > 1 ? st.Params[1] : 0);
		StringBuilder sb = new StringBuilder();
		if (h1 != 0) sb.Append(' ').Append(h1);
		if (h2 != 0) sb.Append(' ').Append(h2);
		return sb.ToString();
	}

	/// <summary>模板里有没有 %d/%i/%u 这种数字占位符（「%号」「%s」不算）。</summary>
	private static bool HasNumberPlaceholder(string tpl)
	{
		if (string.IsNullOrEmpty(tpl)) return false;
		for (int i = 0; i < tpl.Length; i++)
		{
			if (tpl[i] != '%') continue;
			int j = i + 1;
			while (j < tpl.Length && tpl[j] >= '0' && tpl[j] <= '9') j++;
			if (j < tpl.Length && (tpl[j] == 'd' || tpl[j] == 'i' || tpl[j] == 'u')) return true;
		}
		return false;
	}

	/// <summary>行尾注释：提取方式 + 上交方式（原版「// 取结果综合 上交给父步骤」）。
	/// 两个字段都是 0 的纯设置步骤不写注释（和原版一致）。</summary>
	private static string StepFlowNote(XyFanStep fs, FanFile.Step st)
	{
		int rm = fs != null ? fs.ResultMake : (st != null && st.Params != null && st.Params.Length > 2 ? st.Params[2] : 0);
		int save = fs != null ? fs.ResultSaveTo : (st != null && st.Params != null && st.Params.Length > 3 ? st.Params[3] : 0);
		string saveText = save > 0 ? ("存暂存器" + save) : "上交给父步骤";
		if (rm > 0) return XyFanNames.ResultMakeName(rm) + " " + saveText;
		return save > 0 ? saveText : "";
	}

	// ---------------------------------------------------------------- 步骤弹出菜单（行旁小菜单）
	/// <summary>菜单项顺序照逍遥原版截图；「查看查询参数表」保留在最后（原 ⋮ 菜单里的功能不丢）。</summary>
	private static readonly string[] StepMenuItems =
	{
		"结果数据", "详细设置", "返回设置", "添加子步骤", "添加前步骤", "添加后步骤",
		"修改同类步骤", "复制步骤", "粘贴后步骤", "删除步骤", "查看查询参数表"
	};

	/// <summary>在这一行旁边弹出步骤菜单（页面级浮层，贴着按下的行；点空白处关闭）。</summary>
	private void ShowStepMenuPopup(int index, Border row)
	{
		if (_current == null || index < 0 || index >= _current.Steps.Count || _menuLayer == null || _menuCard == null) return;
		_sel = index;
		BuildStepMenuItems(index);
		double menuH = StepMenuItems.Length * 34 + 8;
		double viewH = _menuLayer.Height > 0 ? _menuLayer.Height : (Height > 0 ? Height : 640);
		double rowY = RowYInPage(row);
		// 默认从这一行往下展开；下面放不下就翻到这一行上方，再夹在可视区内
		double y = rowY;
		if (y + menuH > viewH - 8) y = rowY - menuH + (row != null && row.Height > 0 ? row.Height : 0);
		if (y < 8) y = 8;
		double x = 16;
		if (Width > 0 && x + 212 > Width) x = Math.Max(8, Width - 220);
		AbsoluteLayout.SetLayoutBounds(_menuCard, new Rect(x, y, 208, menuH));
		_menuLayer.IsVisible = true;
	}

	private void HideStepMenuPopup()
	{
		try
		{
			if (_menuLayer != null) _menuLayer.IsVisible = false;
			if (_menuList != null) _menuList.Children.Clear();
		}
		catch
		{
		}
	}

	private void BuildStepMenuItems(int index)
	{
		_menuList.Children.Clear();
		foreach (string item in StepMenuItems)
		{
			string capturedItem = item;
			bool enabled = item != "粘贴后步骤" || _copiedStep != null;
			// Button 没有左对齐文本的属性，菜单项用「整行 Grid + 左对齐 Label」做，
			// 点整行都算命中；置灰项不挂手势（「粘贴后步骤」没剪贴板时点不动）
			Grid row = new Grid { HeightRequest = 34, BackgroundColor = Colors.Transparent, Padding = new Thickness(12, 0, 12, 0) };
			row.Add(new Label
			{
				Text = item,
				FontSize = 13,
				TextColor = enabled ? TitleColor : SubColor,
				VerticalOptions = LayoutOptions.Center,
				VerticalTextAlignment = TextAlignment.Center
			});
			if (enabled)
			{
				TapGestureRecognizer tap = new TapGestureRecognizer();
				tap.Tapped += delegate { HideStepMenuPopup(); RunStepMenu(index, capturedItem); };
				row.GestureRecognizers.Add(tap);
			}
			_menuList.Children.Add(row);
		}
	}

	/// <summary>这一行在页面浮层坐标系里的 Y（页面滚动、流程面板滚动都算进去）。</summary>
	private double RowYInPage(Border row)
	{
		try
		{
			double y = _flowPanelBox != null ? _flowPanelBox.Y : 0;          // 相对页面内容 root
			y += 10;                                                         // flowBox 的 Padding
			y += _flowPanelHeader != null ? _flowPanelHeader.Height + 6 : 0;  // 标题 + flowIn 间距
			y += row != null ? row.Y : 0;                                    // 相对 _flowList（滚动内容）
			if (_flowPanelScroll != null) y -= _flowPanelScroll.ScrollY;
			if (_pageScroll != null) y -= _pageScroll.ScrollY;
			return y;
		}
		catch
		{
			return 0;
		}
	}

	/// <summary>菜单项分发：全部走原来 ShowStepMenu 的分支（返回设置/复制/删除… 行为不变）。</summary>
	private void RunStepMenu(int index, string item)
	{
		if (_current == null || index < 0 || index >= _current.Steps.Count) return;
		_sel = index;
		switch (item)
		{
			case "结果数据":
				ShowStepResult(index);
				break;
			case "详细设置":
				ShowStepDetail(index);
				break;
			case "返回设置":
				_ = GoWindowForStep(index);
				break;
			case "添加子步骤":
				AddChildStep();
				break;
			case "添加前步骤":
			case "添加后步骤":
				_ = DisplayAlert("暂未开放", item + " 需要重排整棵步骤树，下一步再补；现在可以先用「添加子步骤」或复制/粘贴。", "好");
				break;
			case "修改同类步骤":
				ApplyToSameKind(index);
				break;
			case "复制步骤":
				CopyStep(index);
				break;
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

	private void ShowStepResult(int index)
	{
		if (_current == null || index < 0 || index >= _current.Steps.Count) return;
		FanFile.Step st = _current.Steps[index];
		_ = DisplayAlert("结果数据",
			"这一步的结果在「运算」页执行后显示。\n\n步骤：" + st.ClassName + "." + ActionText(index)
			+ "\n数据空间：" + (st.Params.Length > 19 ? st.Params[19] : 0), "好");
	}

	private void CopyStep(int index)
	{
		if (_current == null || index < 0 || index >= _current.Steps.Count) return;
		FanFile.Step st = _current.Steps[index];
		byte[] data = _current.Save();
		if (st.Offset >= 0 && st.Offset + 100 <= data.Length)
		{
			_copiedStep = new byte[100];
			Array.Copy(data, st.Offset, _copiedStep, 0, 100);
			_ = DisplayAlert("已复制", "已复制：" + st.ClassName + "." + ActionText(index) + "\n在别的步骤上长按选「粘贴后步骤」即可插入。", "好");
		}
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
