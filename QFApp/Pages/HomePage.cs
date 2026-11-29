using System;
using System.Collections.Generic;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

public class HomePage : ContentPage
{
	private static readonly Color PageColor = Color.FromArgb("#F3F5F7");
	private static readonly Color TitleColor = Color.FromArgb("#1F2A36");
	private static readonly Color SubColor = Color.FromArgb("#8A97A5");

	public HomePage()
	{
		Title = "清风逍遥";
		BackgroundColor = PageColor;

		VerticalStackLayout root = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(0, 6, 0, 24) };

		root.Children.Add(new Label
		{
			Text = "清风逍遥",
			FontSize = 26,
			FontAttributes = FontAttributes.Bold,
			TextColor = TitleColor,
			Margin = new Thickness(20, 6, 0, 10)
		});

		root.Children.Add(Row("🔍", "公式查询", "窗口1：X期内命中Y期/级别挑选/极限", delegate { NotReady("公式查询"); }));
		root.Children.Add(Row("📋", "公式验证", "窗口2：公式命中/连中/批量验证", delegate { NotReady("公式验证"); }));
		root.Children.Add(Row("📚", "批量计算", "窗口3：16 功能批量/分公式", delegate { NotReady("批量计算"); }));
		root.Children.Add(Row("📊", "号码统计", "窗口4：属性号码统计分析", delegate { NotReady("号码统计"); }));
		root.Children.Add(Row("🧩", "结果综合", "窗口5：多窗口结果综合提取", delegate { NotReady("结果综合"); }));
		root.Children.Add(Row("📅", "分组功能", "窗口6：公式分组/同位提取", delegate { NotReady("分组功能"); }));
		root.Children.Add(Row("📐", "方案设计", "窗口7：多步方案设计与管理", delegate
		{
			_ = Navigation.PushAsync(new FolderPage("方案组", "方案组/各类"));
		}));
		root.Children.Add(Row("🎲", "随机公式", "窗口8：随机生成公式库", delegate { NotReady("随机公式"); }));

		root.Children.Add(new Label
		{
			Text = "数据",
			FontSize = 13,
			TextColor = SubColor,
			Margin = new Thickness(24, 14, 0, 2)
		});
		root.Children.Add(Row("🧮", "分公式", "F000期 ~ 分公式文本", delegate
		{
			_ = Navigation.PushAsync(new ListPage("分公式", HpgData.GroupAttr));
		}));
		root.Children.Add(Row("🏆", "开奖数据", "香港彩 / 新澳门记录", delegate
		{
			_ = Navigation.PushAsync(new ListPage("开奖数据", HpgData.GroupRecord));
		}));
		root.Children.Add(Row("🧩", "参数与固定号码", "参数选择 / 固定号码", delegate
		{
			_ = Navigation.PushAsync(new ListPage("参数与固定号码", HpgData.GroupFormula, HpgData.GroupMagic));
		}));

		Content = new ScrollView { Content = root };
	}

	private async void NotReady(string name)
	{
		await DisplayAlertAsync(name, "这一窗口的计算功能需要原版引擎，当前版本暂未实现。\n\n可以先在「方案设计」里查看方案结构和步骤翻译。", "好");
	}

	private View Row(string icon, string title, string desc, Action onTap)
	{
		Border box = new Border
		{
			BackgroundColor = Colors.White,
			Stroke = Color.FromArgb("#E8ECF1"),
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Margin = new Thickness(16, 4),
			Padding = new Thickness(14, 14)
		};

		Grid g = new Grid
		{
			ColumnDefinitions =
			{
				new ColumnDefinition { Width = 44 },
				new ColumnDefinition { Width = GridLength.Star },
				new ColumnDefinition { Width = 16 }
			}
		};

		Border iconBox = new Border
		{
			BackgroundColor = Color.FromArgb("#EEF2F6"),
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = 10 },
			WidthRequest = 38,
			HeightRequest = 38,
			VerticalOptions = LayoutOptions.Center
		};
		iconBox.Content = new Label
		{
			Text = icon,
			FontSize = 20,
			HorizontalOptions = LayoutOptions.Center,
			VerticalOptions = LayoutOptions.Center
		};

		VerticalStackLayout txt = new VerticalStackLayout { Spacing = 3, VerticalOptions = LayoutOptions.Center };
		txt.Children.Add(new Label { Text = title, FontSize = 17, TextColor = TitleColor });
		txt.Children.Add(new Label { Text = desc, FontSize = 12, TextColor = SubColor });

		Label arrow = new Label
		{
			Text = "›",
			FontSize = 22,
			TextColor = Color.FromArgb("#C3CEDA"),
			VerticalOptions = LayoutOptions.Center,
			HorizontalOptions = LayoutOptions.End
		};

		g.Add(iconBox, 0, 0);
		g.Add(txt, 1, 0);
		g.Add(arrow, 2, 0);

		TapGestureRecognizer tap = new TapGestureRecognizer();
		tap.Tapped += delegate { onTap(); };
		g.GestureRecognizers.Add(tap);
		box.Content = g;
		return box;
	}
}
