using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

/// <summary>通用计算台：一个引擎，六种用法（查询/验证/批量/号码统计/结果综合/分组）。</summary>
public class WorkbenchPage : ContentPage
{
	private static readonly Color PageColor = Color.FromArgb("#F3F5F7");
	private static readonly Color TitleColor = Color.FromArgb("#1F2A36");
	private static readonly Color SubColor = Color.FromArgb("#8A97A5");

	private static List<int[]> _pool;

	private readonly string _mode;
	private readonly Entry _termsN = new Entry { Text = "10", Keyboard = Keyboard.Numeric, WidthRequest = 80 };
	private readonly Entry _groupSize = new Entry { Text = "10", Keyboard = Keyboard.Numeric, WidthRequest = 70 };
	private readonly Entry _minCount = new Entry { Text = "3", Keyboard = Keyboard.Numeric, WidthRequest = 70 };
	private readonly Entry _topN = new Entry { Text = "10", Keyboard = Keyboard.Numeric, WidthRequest = 70 };
	private readonly Picker _terms = new Picker { Title = "项数" };
	private readonly Picker _class = new Picker { Title = "公式类", WidthRequest = 130 };
	private readonly Picker _func = new Picker { Title = "功能" };
	private readonly Entry _paramA = new Entry { Placeholder = "参数A", Keyboard = Keyboard.Numeric, WidthRequest = 130 };
	private readonly Entry _paramB = new Entry { Placeholder = "参数B", Keyboard = Keyboard.Numeric, WidthRequest = 130 };
	private readonly Label _funcNote = new Label { FontSize = 11, TextColor = SubColor };
	private View _paramARow;
	private View _paramBRow;
	private WindowSpec _spec;
	private readonly Entry _mod = new Entry { Text = "49", Keyboard = Keyboard.Numeric, WidthRequest = 70, IsReadOnly = true };
	private readonly Entry _left = new Entry { Text = "0", Keyboard = Keyboard.Numeric, WidthRequest = 50 };
	private readonly Entry _right = new Entry { Text = "0", Keyboard = Keyboard.Numeric, WidthRequest = 50 };
	private static int s_left = 0, s_right = 0;
	private readonly CheckBox _region = new CheckBox { IsChecked = false, Color = Color.FromArgb("#2F6BFF") };
	private static bool s_region = false;
	private static int s_mod = 49;
	private static int s_dir = 6;   // 计算方向：0..5 平码一~六，6 特别号
	private readonly Picker _dir = new Picker { Title = "计算方向", WidthRequest = 110 };
	private readonly Editor _formulas = new Editor
	{
		Placeholder = "可选：粘贴公式（每行一条）。留空=用内置全库公式",
		HeightRequest = 110,
		FontSize = 12,
		BackgroundColor = Colors.White
	};
	private readonly Label _out = new Label { FontSize = 12, TextColor = TitleColor, FontFamily = "Menlo", LineBreakMode = LineBreakMode.WordWrap };
	private readonly Label _info = new Label { FontSize = 12, TextColor = SubColor };

	public WorkbenchPage(string mode)
	{
		_mode = mode;
		Title = TitleOf(mode);
		_terms.Items.Add("一项");
		_terms.Items.Add("二项");
		_terms.Items.Add("三项");
		_terms.Items.Add("四项");
		_terms.Items.Add("五项");
		_terms.Items.Add("六项");
		_terms.SelectedIndex = 2;

		// 公式类：模数由类决定（原版 nGongShiMo = 类的 m_nTotal），选了类模数自动跟随
		foreach (string cn in MxyEngine.ClassNames) _class.Items.Add(cn);
		_class.SelectedIndex = 0;
		_mod.Text = MxyEngine.ClassMods[0].ToString();
		_class.SelectedIndexChanged += delegate
		{
			int i = _class.SelectedIndex;
			if (i >= 0 && i < MxyEngine.ClassMods.Length) _mod.Text = MxyEngine.ClassMods[i].ToString();
		};
		// 计算方向：特别号 或 平码一~六（原版每个窗口都有这一项）
		_dir.Items.Add("特别号");
		_dir.Items.Add("平码一");
		_dir.Items.Add("平码二");
		_dir.Items.Add("平码三");
		_dir.Items.Add("平码四");
		_dir.Items.Add("平码五");
		_dir.Items.Add("平码六");
		_dir.SelectedIndex = 0;
		s_dir = 6;
		_dir.SelectedIndexChanged += delegate
		{
			int i = _dir.SelectedIndex;
			s_dir = i <= 0 ? 6 : i - 1;
		};

		BackgroundColor = PageColor;

		VerticalStackLayout root = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(16, 8, 16, 24) };
		root.Children.Add(new Label
		{
			Text = TitleOf(mode),
			FontSize = 22,
			FontAttributes = FontAttributes.Bold,
			TextColor = TitleColor
		});
		root.Children.Add(new Label { Text = DescOf(mode), FontSize = 12, TextColor = SubColor });
		root.Children.Add(_info);

		Border box = new Border
		{
			BackgroundColor = Colors.White,
			Stroke = Color.FromArgb("#E8ECF1"),
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Padding = new Thickness(12)
		};
		VerticalStackLayout form = new VerticalStackLayout { Spacing = 10 };

		// 功能列表：逐条照原版说明书的命名，缺的也列出来并标注未实现
		_spec = WindowSpecs.Of(mode);
		foreach (string f in _spec.Funcs) _func.Items.Add(f);
		_func.SelectedIndex = 0;
		_func.SelectedIndexChanged += delegate { SyncFunc(); };

		HorizontalStackLayout funcRow = new HorizontalStackLayout { Spacing = 10 };
		funcRow.Children.Add(_func);
		form.Children.Add(new Label { Text = "功能（原版清单）", FontSize = 13, TextColor = SubColor });
		form.Children.Add(funcRow);
		form.Children.Add(_funcNote);

		_paramA.Placeholder = _spec.ParamAHint;
		_paramB.Placeholder = _spec.ParamBHint;
		_paramARow = new HorizontalStackLayout { Spacing = 8 };
		((HorizontalStackLayout)_paramARow).Children.Add(new Label { Text = "参数A", FontSize = 12, TextColor = SubColor, VerticalOptions = LayoutOptions.Center });
		((HorizontalStackLayout)_paramARow).Children.Add(_paramA);
		_paramBRow = new HorizontalStackLayout { Spacing = 8 };
		((HorizontalStackLayout)_paramBRow).Children.Add(new Label { Text = "参数B", FontSize = 12, TextColor = SubColor, VerticalOptions = LayoutOptions.Center });
		((HorizontalStackLayout)_paramBRow).Children.Add(_paramB);
		form.Children.Add(_paramARow);
		form.Children.Add(_paramBRow);
		form.Children.Add(new Label { Text = "查询期数（从最新一期往前算）", FontSize = 13, TextColor = SubColor });
		HorizontalStackLayout termRow = new HorizontalStackLayout { Spacing = 8 };
		termRow.Children.Add(_termsN);
		termRow.Children.Add(new Label { Text = "期", FontSize = 12, TextColor = SubColor, VerticalOptions = LayoutOptions.Center });
		form.Children.Add(termRow);

		Grid nums = new Grid
		{
			ColumnDefinitions =
			{
				new ColumnDefinition { Width = GridLength.Star },
				new ColumnDefinition { Width = GridLength.Star },
				new ColumnDefinition { Width = GridLength.Star }
			}
		};
		nums.Add(Stack("每组行数", _groupSize), 0, 0);
		nums.Add(Stack("次数下限", _minCount), 1, 0);
		nums.Add(Stack("显示条数", _topN), 2, 0);
		form.Children.Add(nums);

		if (mode == "verify" || mode == "query" || mode == "batch")
		{
			form.Children.Add(new Label { Text = "公式（留空则用内置全库公式）", FontSize = 13, TextColor = SubColor });
			form.Children.Add(_formulas);
		}

		form.Children.Add(new Label { Text = "公式类（决定模数） · 项数 · 左右界", FontSize = 13, TextColor = SubColor });
		// 用 FlexLayout 换行，否则窄屏下「右界」会被裁掉
		FlexLayout tm = new FlexLayout
		{
			Direction = FlexDirection.Row,
			Wrap = FlexWrap.Wrap,
			AlignItems = FlexAlignItems.Center
		};
		AddFlex(tm, _class, 10);
		AddFlex(tm, _dir, 10);
		AddFlex(tm, _terms, 10);
		AddFlex(tm, _mod, 10);
		AddFlex(tm, new Label { Text = "左界", FontSize = 12, TextColor = SubColor, VerticalOptions = LayoutOptions.Center }, 4);
		AddFlex(tm, _left, 12);
		AddFlex(tm, new Label { Text = "右界", FontSize = 12, TextColor = SubColor, VerticalOptions = LayoutOptions.Center }, 4);
		AddFlex(tm, _right, 0);
		form.Children.Add(tm);
		Button pick = new Button { Text = "选择参数（基础 " + ParamPool.Count + " 个 / 可组 " + ParamPool.ComboCount.ToString("N0") + " 条 · 扩展 " + ParamPool.CountXy + " 个）", BackgroundColor = Color.FromArgb("#F1F6FF"), TextColor = Color.FromArgb("#1E4FD8"), CornerRadius = 10, FontSize = 13 };
		pick.Clicked += delegate { _ = Navigation.PushAsync(new ParamSelectPage()); };
		HorizontalStackLayout rg = new HorizontalStackLayout { Spacing = 6 };
		rg.Children.Add(_region);
		rg.Children.Add(new Label { Text = "区域方式（勾选=结果±左右界，不勾=精确相等）", FontSize = 12, TextColor = SubColor, VerticalOptions = LayoutOptions.Center });
		form.Children.Add(rg);

		form.Children.Add(pick);

		Button run = new Button { Text = "开始计算", BackgroundColor = Color.FromArgb("#2F6BFF"), TextColor = Colors.White, CornerRadius = 10 };
		run.Clicked += delegate { _ = ComputeAsync(); };
		form.Children.Add(run);
		box.Content = form;
		root.Children.Add(box);

		Border outBox = new Border
		{
			BackgroundColor = Colors.White,
			Stroke = Color.FromArgb("#E8ECF1"),
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Padding = new Thickness(12)
		};
		outBox.Content = _out;
		root.Children.Add(outBox);

		Content = new ScrollView { Content = root };
		SyncFunc();
	}

	private static View Stack(string label, View field)
	{
		VerticalStackLayout s = new VerticalStackLayout { Spacing = 4 };
		s.Children.Add(new Label { Text = label, FontSize = 11, TextColor = SubColor });
		s.Children.Add(field);
		return s;
	}

	private static string TitleOf(string mode)
	{
		switch (mode)
		{
			case "query": return "公式查询";
			case "verify": return "公式验证";
			case "batch": return "批量计算";
			case "stats": return "号码统计";
			case "synth": return "结果综合";
			case "group": return "分组功能";
			default: return "计算";
		}
	}

	private static string DescOf(string mode)
	{
		switch (mode)
		{
			case "query": return "对区间内每期求值，统计 1–49 各号码命中次数";
			case "verify": return "对每条公式统计命中「平码六」的次数，按命中排序";
			case "batch": return "逐期计算，列出每期结果最集中的号码";
			case "stats": return "按命中次数排序输出号码分布";
			case "synth": return "单期：每组 N 行，取组内次数≥下限的号码，跨组累计";
			case "group": return "单期：按每组 N 行分组，列出每组号码次数";
			default: return "";
		}
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		if (DrawStore.Rows.Count > 0)
		{
			return;
		}
		try
		{
			_info.Text = "读取开奖记录…";
			List<Draw> rows = await DrawStore.LoadAsync(false);
			FillPickers(rows);
			_info.Text = "共 " + rows.Count + " 期（" + rows[0].Date + " ~ " + rows[rows.Count - 1].Date + "）";
		}
		catch (Exception ex)
		{
			_info.Text = "读取失败: " + ex.Message;
		}
	}

	private void FillPickers(List<Draw> rows)
	{
		// 原版只有「查询期数」，从最新一期往前算，不需要起始/结束期
	}


	private static List<FormulaParser.Formula> ToFormulas(List<int[]> pool)
	{
		List<FormulaParser.Formula> list = new List<FormulaParser.Formula>(pool.Count);
		foreach (int[] t in pool)
		{
			FormulaParser.Formula f = new FormulaParser.Formula();
			f.Terms = t;
			f.Const = 1;
			list.Add(f);
		}
		return list;
	}

	private static List<string> ImplementedList(WindowSpec spec)
	{
		List<string> list = new List<string>();
		if (spec == null) return list;
		foreach (string f in spec.Funcs)
		{
			if (WindowSpecs.Implemented.Contains(f) || XyFuncRegistry.Has(WindowSpec.CleanName(f))) list.Add(WindowSpec.CleanName(f));
		}
		return list;
	}

	private void SyncFunc()
	{
		int i = _func.SelectedIndex;
		if (_spec == null || i < 0 || i >= _spec.Funcs.Length) return;
		string func = _spec.Funcs[i];
		int need = WindowSpec.NeedArgs(func);
		_paramARow.IsVisible = need >= 1;
		_paramBRow.IsVisible = need >= 2;
		bool done = WindowSpecs.Implemented.Contains(func) || XyFuncRegistry.Has(WindowSpec.CleanName(func));
		_funcNote.Text = done
			? "本版已实现 · " + WindowSpec.CleanName(func)
			: "⚠ 原版有此功能，本版尚未实现：" + WindowSpec.CleanName(func);
		_funcNote.TextColor = done ? Theme.Success : Theme.Warning;
	}

	private static void AddFlex(FlexLayout parent, View child, double rightMargin)
	{
		child.Margin = new Thickness(0, 4, rightMargin, 4);
		parent.Children.Add(child);
	}

	private int ClassMod()
	{
		int i = _class.SelectedIndex;
		return (i >= 0 && i < MxyEngine.ClassMods.Length) ? MxyEngine.ClassMods[i] : 49;
	}

	private string ClassName()
	{
		int i = _class.SelectedIndex;
		return (i >= 0 && i < MxyEngine.ClassNames.Length) ? MxyEngine.ClassNames[i] : "单特类";
	}

	private List<FormulaParser.Formula> ResolveFormulas(out string note)
	{
		string text = _formulas.Text;
		if (!string.IsNullOrEmpty(text) && text.Trim().Length > 0)
		{
			int bad;
			List<FormulaParser.Formula> list = FormulaParser.Parse(text, out bad);
			// 没有类前缀的行，套用界面上选的公式类
			foreach (FormulaParser.Formula f in list)
			{
				if (f.Mod <= 0) { f.Mod = ClassMod(); f.Tag = ClassName(); }
			}
			note = "导入公式 " + list.Count + " 条" + (bad > 0 ? "（跳过 " + bad + " 行）" : "");
			return list;
		}
		int terms = _terms.SelectedIndex >= 0 ? _terms.SelectedIndex + 1 : 3;
		List<int[]> triples = ParamPool.BuildCombos(terms);
		List<FormulaParser.Formula> pool = new List<FormulaParser.Formula>(triples.Count);
		foreach (int[] t in triples)
		{
			FormulaParser.Formula f = new FormulaParser.Formula();
			f.Terms = t;
			f.Const = 1;
			f.Mod = ClassMod();
			f.Tag = ClassName();
			pool.Add(f);
		}
		note = "参数池 " + terms + " 项组合 " + pool.Count + " 条（" + ParamPool.Count + " 个参数）";
		return pool;
	}

	private async Task ComputeAsync()
	{
		if (DrawStore.Rows.Count == 0)
		{
			await DisplayAlertAsync("提示", "开奖记录还没载入。", "好");
			return;
		}
		// 原版口径：一个「查询期数 N」，从最新一期往前算 N 期
		int nTerms = ParseInt(_termsN.Text, 10);
		if (nTerms < 1) nTerms = 1;
		int b = DrawStore.Rows.Count - 1;
		int a = Math.Max(0, b - nTerms + 1);

		// 原版功能清单里本版没做的，直接说明，不要用一个笼统按钮糊过去
		int fi = _func.SelectedIndex;
		string func = (_spec != null && fi >= 0 && fi < _spec.Funcs.Length) ? _spec.Funcs[fi] : "";
		if (func.Length > 0 && !WindowSpecs.Implemented.Contains(func) && !XyFuncRegistry.Has(WindowSpec.CleanName(func)))
		{
			await DisplayAlertAsync("未实现",
				"原版的「" + WindowSpec.CleanName(func) + "」本版还没做。\n\n" +
				"已实现：" + string.Join("、", ImplementedList(_spec)), "好");
			return;
		}
		string funcPickerName = WindowSpec.CleanName(func);

		// 原版功能注册表优先（按源码移植的实现），后面才是历史兜底
		if (XyFuncRegistry.Has(funcPickerName))
		{
			_out.Text = XyFuncRegistry.Run(funcPickerName, BuildContext(a, b, funcPickerName));
			return;
		}

		// 文本/属性转换类功能：直接处理输入框文字，不走公式池
		string textOut = TryTextFunc(funcPickerName, b);
		if (textOut != null)
		{
			_out.Text = textOut;
			return;
		}

		int size = ParseInt(_groupSize.Text, 10);
		int minCount = ParseInt(_minCount.Text, 3);
		int topN = ParseInt(_topN.Text, 10);
		s_mod = ClassMod();
		s_left = ParseIntAllowZero(_left.Text);
		s_right = ParseIntAllowZero(_right.Text);
		s_region = _region.IsChecked;

		string note;
		List<FormulaParser.Formula> formulas = ResolveFormulas(out note);

		_out.Text = "计算中…";
		Task<string> work = Task.Run(delegate
		{
			switch (_mode)
			{
				case "synth": return DoSynth(a, b, formulas, size, minCount, note);
				case "group": return DoGroup(b, formulas, size, topN, note);
				case "verify": return DoVerify(a, b, formulas, topN, note, funcPickerName);
				case "batch": return DoBatch(a, b, formulas, size, minCount, topN, note);
				case "random":
				{
					int seed = (int)(DateTime.Now.Ticks & 0x7FFFFFFF);
					List<int[]> randomPool = MxyEngine.BuildRandomPool(10000, seed);
					List<FormulaParser.Formula> rf = ToFormulas(randomPool);
					return DoBatch(a, b, rf, size, minCount, topN, "随机生成公式 " + rf.Count + " 条");
				}
				case "stats": return DoStats(a, b, formulas, topN, note);
				default: return DoStats(a, b, formulas, topN, note);
			}
		});

		// 超时保护：窗口1/3 的组合量可能极大，跑太久不能让界面像卡死
		Task done = await Task.WhenAny(work, Task.Delay(90000));
		if (done != (Task)work)
		{
			_out.Text = "计算超过 90 秒已放弃等待（后台可能仍在跑）。\n请把期数或参数数量调小后重试。";
			return;
		}
		_out.Text = work.Result;
	}

	private static int ParseIntAllowZero(string s)
	{
		int v;
		return int.TryParse((s ?? "").Trim(), out v) && v >= 0 ? v : 0;
	}

	private static bool InRegion(int value, int baseValue)
	{
		for (int k = -s_left; k <= s_right; k++)
		{
			int v = ((baseValue - 1 + k) % s_mod + s_mod) % s_mod + 1;
			if (v == value) return true;
		}
		return false;
	}

	private static int ParseInt(string s, int def)
	{
		int v;
		return int.TryParse((s ?? "").Trim(), out v) && v > 0 ? v : def;
	}

	private static int[] ResultsFor(int index, List<FormulaParser.Formula> formulas)
	{
		DrawInput input = DrawStore.InputAt(index);
		int[] d = MxyEngine.Attributes(input.Balls, true, input.Period, input.PrevTotal,
			input.Year, input.Month, input.Day);
		int[] l = MxyEngine.Attributes(input.Balls, false, input.Period, input.PrevTotal,
			input.Year, input.Month, input.Day);
		int[] res = new int[formulas.Count];
		for (int i = 0; i < formulas.Count; i++)
		{
			int[] attrs = formulas[i].SizeOrder ? d : l;
			int mod = formulas[i].Mod > 0 ? formulas[i].Mod : s_mod;
			res[i] = MxyEngine.EvalMod(attrs, formulas[i].Terms, formulas[i].Const, mod);
		}
		return res;
	}

	/// <summary>按界面当前状态构造功能上下文。</summary>
	private XyFuncContext BuildContext(int from, int to, string func)
	{
		List<XyVerify.Row> rows = new List<XyVerify.Row>(DrawStore.Rows.Count);
		foreach (Draw d in DrawStore.Rows)
		{
			rows.Add(new XyVerify.Row { Year = ParseYear(d.Date), Period = d.Period, Balls = d.Balls });
		}
		XyFuncContext ctx = new XyFuncContext
		{
			Input = _formulas.Text ?? "",
			Rows = rows,
			EndIndex = Math.Max(0, Math.Min(to, rows.Count - 1)),
			Terms = Math.Max(0, to - from + 1),
			ClassIdx = _class.SelectedIndex < 0 ? 0 : _class.SelectedIndex,
			Dir = s_dir,
			ParamA = ParseInt(_paramA.Text, 0),
			ParamB = ParseInt(_paramB.Text, 0),
			ParamAText = _paramA.Text ?? "",
			ParamBText = _paramB.Text ?? "",
			Left = s_left,
			Right = s_right,
			SizeOrder = true,
			Note = func
		};
		return ctx;
	}

	/// <summary>
	/// 窗口4 的文本/属性转换类功能（原版 MakeXy4* 系列）。
	/// 返回 null 表示这个功能不走这条路径，继续走公式池。
	/// </summary>
	private string TryTextFunc(string func, int endIndex)
	{
		string input = _formulas.Text ?? "";
		int cls = _class.SelectedIndex;
		if (cls < 0 || cls >= XyClassValue.Count) cls = 0;
		int year = (endIndex >= 0 && endIndex < DrawStore.Rows.Count)
			? ParseYear(DrawStore.Rows[endIndex].Date) : DateTime.Now.Year;
		string arg = (_paramA.Text ?? "").Trim();

		switch (func)
		{
			case "删除括号":
				return XyTextFuncs.DeleteBrackets(input);
			case "过滤号码":
				if (arg.Length == 0) return "参数A 里填要保留的号码，如 03,08,15";
				return XyTextFuncs.FilterNumbers(input, arg);
			case "过滤属性":
				if (arg.Length == 0) return "参数A 里填要保留的属性名，如 马,兔";
				return XyTextFuncs.FilterAttrs(input, arg);
			case "号码换属性":
				return XyTextFuncs.HaomaToShuxing(input, cls, year);
			case "属性换号码":
				return XyTextFuncs.ShuxingToHaoma(input, cls, year);
			case "生肖换肖位":
				return XyTextFuncs.ShengxiaoToXiaowei(input, year);
			case "属性表":
			case "全属性":
				return XyTextFuncs.AttrTable(cls, year);
			default:
				return null;
		}
	}

	private static string DoStats(int a, int b, List<FormulaParser.Formula> formulas, int topN, string note)
	{
		int[] count = new int[50];
		int periods = 0;
		for (int i = a; i <= b; i++)
		{
			foreach (int r in ResultsFor(i, formulas)) count[r]++;
			periods++;
		}
		List<int> order = new List<int>();
		for (int n = 1; n <= 49; n++) order.Add(n);
		order.Sort(delegate (int x, int y) { return count[y].CompareTo(count[x]); });

		StringBuilder sb = new StringBuilder();
		sb.AppendLine(note + "；最近 " + periods + " 期（到 " + DrawStore.Rows[b].Date + "）");
		int total = 0;
		for (int n = 1; n <= 49; n++) total += count[n];
		sb.AppendLine("合计 " + total + " 次，平均 " + (total / 49.0).ToString("0.0") + " 次/号");
		sb.AppendLine();
		for (int i = 0; i < Math.Min(topN, 49); i++)
		{
			int n = order[i];
			sb.AppendLine((i + 1) + ". 号" + n.ToString("00") + "  " + count[n] + " 次");
		}
		sb.AppendLine();
		sb.AppendLine("全部：");
		for (int n = 1; n <= 49; n++) sb.Append(n.ToString("00") + ":" + count[n] + "  ");
		if (s_mod == 12)
		{
			string[] d2 = DrawStore.Rows[b].Date.Split('-');
			int yi = ZodiacCalendar.YearIndex(int.Parse(d2[0]), int.Parse(d2[1]), int.Parse(d2[2]));
			sb.AppendLine();
			sb.AppendLine("生肖（" + ZodiacCalendar.Zodiac[yi] + "年，模12）:");
			for (int v = 1; v <= 12; v++) sb.Append(ZodiacCalendar.Name(v, yi) + ":" + count[v] + "  ");
		}
		return sb.ToString();
	}

	private static string DoSynth(int a, int b, List<FormulaParser.Formula> formulas, int size, int minCount, string note)
	{
		StringBuilder sb = new StringBuilder();
		sb.AppendLine(note + "；每组 " + size + " 行，取次数≥" + minCount);
		int step = Math.Max(1, (b - a) / 5 + 1);
		for (int i = a; i <= b; i += step)
		{
			int[] res = ResultsFor(i, formulas);
			int[] sel = MxyEngine.Synthesize(res, size, minCount);
			sb.AppendLine();
			sb.AppendLine(DrawStore.Rows[i].Label);
			sb.Append(MxyEngine.Describe(sel));
			if (i + 1 < DrawStore.Rows.Count)
			{
				int target = DrawStore.Rows[i + 1].Balls[5];
				sb.AppendLine();
				sb.Append("下一期平码六 " + target.ToString("00") + " → 〖" + sel[target] + "次〗");
			}
		}
		return sb.ToString();
	}

	private static string DoGroup(int index, List<FormulaParser.Formula> formulas, int size, int topN, string note)
	{
		int[] res = ResultsFor(index, formulas);
		StringBuilder sb = new StringBuilder();
		sb.AppendLine(note + "；" + DrawStore.Rows[index].Label + "，每组 " + size + " 行");
		int groups = (res.Length + size - 1) / size;
		sb.AppendLine("共 " + groups + " 组，显示前 " + Math.Min(topN, groups) + " 组");
		for (int g = 0; g < Math.Min(topN, groups); g++)
		{
			int[] cnt = new int[50];
			int start = g * size;
			int end = Math.Min(start + size, res.Length);
			for (int k = start; k < end; k++) cnt[res[k]]++;
			sb.AppendLine();
			sb.AppendLine("第" + (g + 1) + "组（" + (end - start) + "行）：");
			List<int> nums = new List<int>();
			for (int n = 1; n <= 49; n++) if (cnt[n] > 0) nums.Add(n);
			nums.Sort(delegate (int x, int y) { return cnt[y].CompareTo(cnt[x]); });
			foreach (int n in nums) sb.Append(n.ToString("00") + "×" + cnt[n] + "  ");
		}
		return sb.ToString();
	}

	private static string DoVerify(int a, int b, List<FormulaParser.Formula> formulas, int topN, string note, string func = "")
	{
		// 照原版 GetXyGongshiYangzhengData 的输出格式：公式头 → 统计行 → 逐期明细
		List<XyVerify.Row> rows = new List<XyVerify.Row>(DrawStore.Rows.Count);
		foreach (Draw d in DrawStore.Rows)
		{
			rows.Add(new XyVerify.Row
			{
				Year = ParseYear(d.Date),
				Period = d.Period,
				Balls = d.Balls
			});
		}
		HashSet<int> dirs = new HashSet<int> { s_dir };
		int n = b - a + 1;
		XyVerify.Mode mode = XyVerify.Mode.Xiaoyao;
		if (func == "球模验证") mode = XyVerify.Mode.Qiumo;
		else if (func == "定位验证") mode = XyVerify.Mode.Dingwei;
		StringBuilder sb = new StringBuilder();
		int shown = 0;
		foreach (FormulaParser.Formula f in formulas)
		{
			if (shown >= topN) break;
			shown++;
			sb.Append(XyVerify.Run(f, rows, b, n, dirs, mode, s_left, s_right).Text);
			sb.Append('\n');
		}
		if (shown == 0) sb.AppendLine("没有可验证的公式。");
		return sb.ToString();
	}

	private static int ParseYear(string date)
	{
		if (string.IsNullOrEmpty(date) || date.Length < 4) return DateTime.Now.Year;
		int y;
		return int.TryParse(date.Substring(0, 4), out y) ? y : DateTime.Now.Year;
	}

	private static string DoVerifyOld(int a, int b, List<FormulaParser.Formula> formulas, int topN, string note)
	{
		int n = b - a + 1;
		int[] hits = new int[formulas.Count];
		for (int i = a; i <= b; i++)
		{
			int[] res = ResultsFor(i, formulas);
			int target = i + 1 < DrawStore.Rows.Count ? DrawStore.Rows[i + 1].Balls[5] : 0;
			if (target == 0) continue;
			for (int f = 0; f < res.Length; f++) if (res[f] == target) hits[f]++;
		}
		List<int> order = new List<int>();
		for (int f = 0; f < formulas.Count; f++) order.Add(f);
		order.Sort(delegate (int x, int y) { return hits[y].CompareTo(hits[x]); });

		StringBuilder sb = new StringBuilder();
		sb.AppendLine(note + "；验证 " + n + " 期，方向=特别号，模 " + s_mod);
		if (s_mod == 12 && DrawStore.Rows.Count > b)
		{
			string[] dz = DrawStore.Rows[b].Date.Split('-');
			int yl = ZodiacCalendar.YearIndex(int.Parse(dz[0]), int.Parse(dz[1]), int.Parse(dz[2]));
			sb.Append("号码对照：");
			for (int v = 1; v <= 12; v++) sb.Append(v.ToString("00") + ZodiacCalendar.Name(v, yl) + " ");
			sb.AppendLine();
		}
		sb.AppendLine();
		int shown = 0;
		foreach (int f in order)
		{
			if (shown >= topN) break;
			shown++;
			int runHit = 0, runMiss = 0, bestHit = 0, bestMiss = 0;
			List<string> rows = new List<string>();
			for (int i = a; i <= b; i++)
			{
				int[] res = ResultsFor(i, formulas);
				int target = i + 1 < DrawStore.Rows.Count ? DrawStore.Rows[i + 1].Balls[6] : 0;
				int val = res[f];
				int tgtVal = target == 0 ? 0 : ((((target - 1) % s_mod) + s_mod) % s_mod) + 1;
				bool ok = target != 0 && (s_region ? InRegion(tgtVal, val) : val == tgtVal);
				if (ok) { runHit++; runMiss = 0; } else { runMiss++; runHit = 0; }
				if (runHit > bestHit) bestHit = runHit;
				if (runMiss > bestMiss) bestMiss = runMiss;
				if (target != 0)
				{
					Draw dr = DrawStore.Rows[i];
					string[] dd = dr.Date.Split('-');
					int yi = ZodiacCalendar.YearIndex(int.Parse(dd[0]), int.Parse(dd[1]), int.Parse(dd[2]));
					rows.Add("  " + dr.Label + ":" + string.Join("-", Array.ConvertAll(dr.Balls, delegate (int x) { return x.ToString("00"); }))
						+ "  " + ZodiacCalendar.StandardName(tgtVal) + ", " + (ok ? "√" : "  ") + " [" + val.ToString("00") + "]");
				}
			}
			sb.AppendLine("公式#" + (f + 1) + "  总期:" + n + "  命中:" + hits[f]
				+ "  命中率:" + (n == 0 ? 0 : hits[f] * 100 / n) + "%"
				+ "  最久连中:" + bestHit + "  最久连不中:" + bestMiss);
			if (shown == 1)
			{
				foreach (string r in rows) sb.AppendLine(r);
			}
			sb.AppendLine();
		}
		return sb.ToString();
	}

	private static string DoBatch(int a, int b, List<FormulaParser.Formula> formulas, int size, int minCount, int topN, string note)
	{
		StringBuilder sb = new StringBuilder();
		sb.AppendLine(note + "；逐期计算（每组 " + size + " 行，次数≥" + minCount + "）");
		for (int i = a; i <= b; i++)
		{
			int[] res = ResultsFor(i, formulas);
			int[] sel = MxyEngine.Synthesize(res, size, minCount);
			List<int> order = new List<int>();
			for (int n = 1; n <= 49; n++) order.Add(n);
			order.Sort(delegate (int x, int y) { return sel[y].CompareTo(sel[x]); });
			sb.Append(DrawStore.Rows[i].Label + " 前" + Math.Min(topN, 5) + ": ");
			for (int k = 0; k < Math.Min(topN, 5); k++) sb.Append(order[k].ToString("00") + "(" + sel[order[k]] + ") ");
			if (i + 1 < DrawStore.Rows.Count)
			{
				int target = DrawStore.Rows[i + 1].Balls[5];
				sb.Append("| 实开 " + target.ToString("00") + " → 〖" + sel[target] + "次〗");
			}
			sb.AppendLine();
		}
		return sb.ToString();
	}
}
