using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

/// <summary>
/// 开奖数据 —— 版式照数据大师：
///   ← 开奖数据            +   ⟳
///   [类型 ▾]  [年数 ▾]
///   ✔ 数据完整 · 共 N 期 · 最新 日期
///   [类型] 第N期       日期
///   (彩球 ×7，最后一颗为特别号)  球下注 生肖/五行
/// </summary>
public class DrawListPage : ContentPage
{
	private static readonly Color PageColor = Color.FromArgb("#F5F6F8");
	private static readonly Color TitleColor = Color.FromArgb("#1F2A36");
	private static readonly Color SubColor = Color.FromArgb("#8A97A5");

	private static readonly HashSet<int> RedBalls = new HashSet<int> { 1, 2, 7, 8, 12, 13, 18, 19, 23, 24, 29, 30, 34, 35, 40, 45, 46 };
	private static readonly HashSet<int> BlueBalls = new HashSet<int> { 3, 4, 9, 10, 14, 15, 20, 25, 26, 31, 36, 37, 41, 42, 47, 48 };

	private readonly Picker _type = new Picker { Title = "类型", WidthRequest = 130 };
	private readonly Picker _year = new Picker { Title = "年数", WidthRequest = 110 };
	private readonly Label _status = new Label { FontSize = 12, TextColor = Color.FromArgb("#2E9E7B"), VerticalOptions = LayoutOptions.Center };
	private readonly VerticalStackLayout _list = new VerticalStackLayout { Spacing = 10 };

	public DrawListPage()
	{
		Title = "开奖数据";
		BackgroundColor = PageColor;

		VerticalStackLayout root = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(12, 8, 12, 24) };

		// 顶部：返回 + 标题 + 新增/刷新
		Grid top = new Grid
		{
			ColumnDefinitions =
			{
				new ColumnDefinition { Width = GridLength.Auto },
				new ColumnDefinition { Width = GridLength.Star },
				new ColumnDefinition { Width = GridLength.Auto },
				new ColumnDefinition { Width = GridLength.Auto }
			}
		};
		Button back = new Button { Text = "←", FontSize = 18, WidthRequest = 40, HeightRequest = 36, Padding = new Thickness(0), BackgroundColor = Colors.Transparent, TextColor = TitleColor };
		back.Clicked += delegate { _ = Navigation.PopAsync(); };
		top.Add(back, 0, 0);
		top.Add(new Label { Text = "开奖数据", FontSize = 17, TextColor = TitleColor, VerticalOptions = LayoutOptions.Center }, 1, 0);
		Button add = new Button { Text = "＋", FontSize = 18, WidthRequest = 40, HeightRequest = 36, Padding = new Thickness(0), BackgroundColor = Colors.Transparent, TextColor = TitleColor };
		add.Clicked += delegate { _ = DisplayAlert("新增期数", "联网刷新会拉到最新一期，可点 ⟳。", "好"); };
		top.Add(add, 2, 0);
		Button refresh = new Button { Text = "⟳", FontSize = 18, WidthRequest = 40, HeightRequest = 36, Padding = new Thickness(0), BackgroundColor = Colors.Transparent, TextColor = TitleColor };
		refresh.Clicked += delegate { _ = RefreshAsync(); };
		top.Add(refresh, 3, 0);
		root.Children.Add(top);

		// 类型 / 年数
		Grid filters = new Grid { ColumnSpacing = 8 };
		filters.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		filters.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		VerticalStackLayout t = new VerticalStackLayout { Spacing = 2 };
		t.Children.Add(new Label { Text = "类型", FontSize = 11, TextColor = SubColor });
		t.Children.Add(_type);
		filters.Add(t, 0, 0);
		VerticalStackLayout y = new VerticalStackLayout { Spacing = 2 };
		y.Children.Add(new Label { Text = "年数", FontSize = 11, TextColor = SubColor });
		y.Children.Add(_year);
		filters.Add(y, 1, 0);
		root.Children.Add(filters);

		// 状态条
		Border bar = new Border
		{
			BackgroundColor = Color.FromArgb("#EAF6F0"),
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = 8 },
			Padding = new Thickness(10, 6)
		};
		HorizontalStackLayout barIn = new HorizontalStackLayout { Spacing = 6 };
		barIn.Children.Add(new Label { Text = "✔", FontSize = 13, TextColor = Color.FromArgb("#2E9E7B"), VerticalOptions = LayoutOptions.Center });
		barIn.Children.Add(_status);
		bar.Content = barIn;
		root.Children.Add(bar);

		root.Children.Add(_list);
		Content = new ScrollView { Content = root };

		foreach (DrawType dt in DrawRepo.Types) _type.Items.Add(dt.Name);
		_type.SelectedIndex = DrawRepo.Current;
		_type.SelectedIndexChanged += delegate
		{
			int i = _type.SelectedIndex;
			if (i < 0 || i == DrawRepo.Current) return;
			DrawRepo.Current = i;
			_ = ReloadAsync();
		};

		_year.SelectedIndexChanged += delegate { Render(); };
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		await ReloadAsync();
	}

	private async System.Threading.Tasks.Task ReloadAsync()
	{
		_status.Text = "读取中…";
		try
		{
			await DrawStore.LoadAsync(true);
		}
		catch
		{
			_status.Text = "读取失败";
			return;
		}
		FillYears();
		Render();
		RefreshStatusText();
	}

	private async System.Threading.Tasks.Task RefreshAsync()
	{
		_status.Text = "数据：正在联网更新…";
		_status.TextColor = SubColor;
		try { await DrawRepo.UpdateCurrentAsync(); } catch { }
		await DrawStore.LoadAsync(true);
		FillYears();
		Render();
	}

	/// <summary>
	/// 顶部状态条：一行文字（不是弹窗）。
	///   成功 →「数据：第 344 期（今日 21:36 更新）」
	///   失败 →「数据：第 344 期（更新失败，使用本地）」
	/// </summary>
	private void RefreshStatusText()
	{
		try
		{
			string line = DrawUpdater.StatusLine(DrawRepo.LocalPath(DrawRepo.Cur));
			if (DrawStore.Rows.Count > 0)
				line += " · 共 " + DrawStore.Rows.Count + " 期";
			_status.Text = line;
			_status.TextColor = line.IndexOf("失败", StringComparison.Ordinal) >= 0
				? Color.FromArgb("#C46A00")
				: Color.FromArgb("#2E9E7B");
		}
		catch
		{
		}
	}

	private void FillYears()
	{
		int keep = _year.SelectedIndex;
		string keepText = keep >= 0 && keep < _year.Items.Count ? _year.Items[keep] : null;

		List<string> years = new List<string>();
		foreach (Draw d in DrawStore.Rows)
		{
			string yy = d.Date.Length >= 4 ? d.Date.Substring(0, 4) : "0000";
			if (!years.Contains(yy)) years.Add(yy);
		}
		years = years.OrderByDescending(x => x).ToList();

		_year.Items.Clear();
		foreach (string yy in years) _year.Items.Add(yy + " 年");
		if (years.Count > 0)
		{
			int idx = keepText == null ? 0 : _year.Items.IndexOf(keepText);
			_year.SelectedIndex = idx >= 0 ? idx : 0;
		}
	}

	private void Render()
	{
		_list.Children.Clear();
		List<Draw> rows = DrawStore.Rows;
		if (rows.Count == 0)
		{
			_status.Text = "还没有开奖数据";
			return;
		}

		// 顶部状态条只显示「数据：第 N 期（…更新）」这一行文字，不弹框
		RefreshStatusText();

		string yearFilter = null;
		if (_year.SelectedIndex >= 0 && _year.SelectedIndex < _year.Items.Count)
		{
			string s = _year.Items[_year.SelectedIndex] ?? "";
			yearFilter = s.Replace(" 年", "").Trim();
		}

		string typeName = DrawRepo.Types[DrawRepo.Current].Name;
		int shown = 0;
		for (int i = rows.Count - 1; i >= 0 && shown < 80; i--)
		{
			Draw d = rows[i];
			if (yearFilter != null && !d.Date.StartsWith(yearFilter)) continue;
			_list.Children.Add(DrawCard(d, typeName));
			shown++;
		}
	}

	private View DrawCard(Draw d, string typeName)
	{
		Border card = new Border
		{
			BackgroundColor = Colors.White,
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Padding = new Thickness(12, 10)
		};
		VerticalStackLayout v = new VerticalStackLayout { Spacing = 8 };

		Grid head = new Grid
		{
			ColumnDefinitions =
			{
				new ColumnDefinition { Width = GridLength.Auto },
				new ColumnDefinition { Width = GridLength.Star },
				new ColumnDefinition { Width = GridLength.Auto }
			}
		};
		Border tag = new Border
		{
			BackgroundColor = Theme.Gold,
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = 4 },
			Padding = new Thickness(6, 2)
		};
		tag.Content = new Label { Text = typeName, FontSize = 10, TextColor = Colors.White };
		head.Add(tag, 0, 0);
		head.Add(new Label { Text = "第" + d.Period + "期", FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = TitleColor, Margin = new Thickness(8, 0, 0, 0), VerticalOptions = LayoutOptions.Center }, 1, 0);
		head.Add(new Label { Text = d.Date, FontSize = 12, TextColor = SubColor, VerticalOptions = LayoutOptions.Center }, 2, 0);
		v.Children.Add(head);

		HorizontalStackLayout balls = new HorizontalStackLayout { Spacing = 6 };
		int year = int.Parse(d.Date.Substring(0, 4));
		for (int i = 0; i < 7; i++)
		{
			if (i == 6) balls.Children.Add(new Label { Text = "+", FontSize = 15, TextColor = SubColor, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(2, 0) });
			balls.Children.Add(BallCell(d.Balls[i], year, i == 6));
		}
		v.Children.Add(balls);

		card.Content = v;
		return card;
	}

	private View BallCell(int n, int year, bool special)
	{
		Color c = RedBalls.Contains(n) ? Color.FromArgb("#E04B4B")
			: BlueBalls.Contains(n) ? Color.FromArgb("#2F80ED")
			: Color.FromArgb("#2E9E7B");

		string[] sxs = MxyEngine.ShengXiaoNames(year); int sxIdx = MxyEngine.ShengXiaoOf(n); string sx = sxs.Length >= 12 ? sxs[sxIdx - 1] : "";
		int wxi = MxyEngine.WuXing(n, year); string wx = (wxi >= 0 && wxi < MxyEngine.WuXingNames.Length) ? MxyEngine.WuXingNames[wxi] : "";

		VerticalStackLayout v = new VerticalStackLayout { Spacing = 3 };
		Border b = new Border
		{
			BackgroundColor = c,
			StrokeThickness = special ? 2 : 0,
			Stroke = Colors.White,
			StrokeShape = new RoundRectangle { CornerRadius = 19 },
			WidthRequest = 38,
			HeightRequest = 38,
			HorizontalOptions = LayoutOptions.Center
		};
		b.Content = new Label
		{
			Text = n.ToString("00"),
			FontSize = 15,
			TextColor = Colors.White,
			HorizontalOptions = LayoutOptions.Center,
			VerticalOptions = LayoutOptions.Center
		};
		v.Children.Add(b);
		v.Children.Add(new Label { Text = sx + "/" + wx, FontSize = 9, TextColor = SubColor, HorizontalOptions = LayoutOptions.Center });
		return v;
	}
}
