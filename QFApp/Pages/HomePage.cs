using System;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

public class HomePage : ContentPage
{
	private static readonly Color BarColor = Color.FromArgb("#0E6E6E");
	private static readonly Color PageColor = Color.FromArgb("#EEF4F3");
	private static readonly Color TextColor = Color.FromArgb("#1F2A36");
	private static readonly Color SubColor = Color.FromArgb("#7C8A99");

	public HomePage()
	{
		Title = "清风逍遥";
		BackgroundColor = PageColor;

		// 顶部标题栏（仿原版）
		Grid bar = new Grid { BackgroundColor = BarColor, HeightRequest = 96, Padding = new Thickness(18, 0) };
		VerticalStackLayout barText = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Spacing = 2 };
		barText.Children.Add(new Label { Text = "清风逍遥", FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = Colors.White });
		barText.Children.Add(new Label { Text = "iOS 数据版 · 方案可读", FontSize = 12, TextColor = Color.FromArgb("#CDE7E4") });
		bar.ColumnDefinitions.Add(new ColumnDefinition { Width = 48 });
		bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		Image logo = new Image { Source = "logo.png", WidthRequest = 44, HeightRequest = 44, VerticalOptions = LayoutOptions.Center, Aspect = Aspect.AspectFit };
		bar.SetColumn(logo, 0);
		bar.SetColumn(barText, 1);
		bar.Children.Add(logo);
		bar.Children.Add(barText);

		// 分组卡片
		Border card = new Border
		{
			BackgroundColor = Colors.White,
			Stroke = Color.FromArgb("#E1E7EF"),
			StrokeThickness = 1,
			StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
			Margin = new Thickness(14, 16, 14, 0),
			Padding = 0
		};
		VerticalStackLayout rows = new VerticalStackLayout { Spacing = 0 };
		rows.Children.Add(Row("📑", "方案组", "328 个 .fan 方案", delegate
		{
			_ = Navigation.PushAsync(new ListPage("方案组", HpgData.GroupPlan));
		}));
		rows.Children.Add(Divider());
		rows.Children.Add(Row("🧮", "分公式", "F000期 ~ 分公式文本", delegate
		{
			_ = Navigation.PushAsync(new ListPage("分公式", HpgData.GroupAttr));
		}));
		rows.Children.Add(Divider());
		rows.Children.Add(Row("🏆", "开奖数据", "香港彩 / 新澳门记录", delegate
		{
			_ = Navigation.PushAsync(new ListPage("开奖数据", HpgData.GroupRecord));
		}));
		rows.Children.Add(Divider());
		rows.Children.Add(Row("🧩", "参数与固定号码", "参数选择 / 固定号码", delegate
		{
			_ = Navigation.PushAsync(new ListPage("参数与固定号码", HpgData.GroupFormula, HpgData.GroupMagic));
		}));
		card.Content = rows;

		Label tip = new Label
		{
			Text = "点开方案组里的 .fan，可以查看方案步骤结构",
			FontSize = 12,
			TextColor = SubColor,
			HorizontalOptions = LayoutOptions.Center,
			Margin = new Thickness(0, 18, 0, 0)
		};

		VerticalStackLayout root = new VerticalStackLayout { Spacing = 0 };
		root.Children.Add(bar);
		root.Children.Add(card);
		root.Children.Add(tip);
		Content = root;
	}

	private View Row(string icon, string title, string desc, Action onTap)
	{
		Grid g = new Grid
		{
			Padding = new Thickness(14, 14),
			ColumnDefinitions =
			{
				new ColumnDefinition { Width = 34 },
				new ColumnDefinition { Width = GridLength.Star },
				new ColumnDefinition { Width = 14 }
			}
		};
		Label ic = new Label { Text = icon, FontSize = 20, VerticalOptions = LayoutOptions.Center };
		VerticalStackLayout txt = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
		txt.Children.Add(new Label { Text = title, FontSize = 16, TextColor = TextColor });
		txt.Children.Add(new Label { Text = desc, FontSize = 11, TextColor = SubColor });
		Label arrow = new Label
		{
			Text = "›",
			FontSize = 22,
			TextColor = Color.FromArgb("#B8C4D2"),
			VerticalOptions = LayoutOptions.Center,
			HorizontalOptions = LayoutOptions.End
		};
		g.Add(ic, 0, 0);
		g.Add(txt, 1, 0);
		g.Add(arrow, 2, 0);

		TapGestureRecognizer tap = new TapGestureRecognizer();
		tap.Tapped += delegate { onTap(); };
		g.GestureRecognizers.Add(tap);
		return g;
	}

	private static View Divider()
	{
		return new BoxView { HeightRequest = 1, Color = Color.FromArgb("#EDF1F6"), Margin = new Thickness(14, 0) };
	}
}
