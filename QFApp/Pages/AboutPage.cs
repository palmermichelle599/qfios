using System;
using System.IO;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

/// <summary>关于 —— 版本、数据源、方案目录、统计口径说明。</summary>
public class AboutPage : ContentPage
{
	private static readonly Color TitleColor = Color.FromArgb("#1F2A36");
	private static readonly Color SubColor = Color.FromArgb("#8A97A5");

	public AboutPage()
	{
		Title = "关于";
		BackgroundColor = Theme.PageBackground;

		VerticalStackLayout root = new VerticalStackLayout { Spacing = 12, Padding = new Thickness(16, 16, 16, 28) };

		root.Children.Add(new Label { Text = Theme.AppTitle, FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = TitleColor });
		root.Children.Add(new Label { Text = "版本 " + Theme.BuildStamp, FontSize = 12, TextColor = SubColor });

		root.Children.Add(Card("数据源", "新澳门：wuweicb9.com 实时接口\n香港彩：内置历史记录\n点主页「⟳ 更新到最新」即可拉取最新一期。"));

		string planDir = "";
		try
		{
			XyDirs.Ensure();
			planDir = XyDirs.PlanDir;
		}
		catch
		{
		}
		root.Children.Add(Card("方案目录", planDir + "\n首次运行会把包内 328 个 .fan 方案导入该目录。"));

		root.Children.Add(Card("统计口径", "生肖＝号码相对位（(n-1)%12+1），永不随年份变；\n肖位按「今年」推算；五行按甲子偏移逐年轮换；波色固定。\n2026 马 = 01/13/25/37/49。"));

		root.Children.Add(Card("功能", "窗口1–9 全部功能已移植：公式查询/验证/批量/统计/综合/分组/方案/随机/脚本，\n共 74 个原版功能（注册名 98 个）。"));

		Content = new ScrollView { Content = root };
	}

	private static View Card(string title, string body)
	{
		Border b = new Border
		{
			BackgroundColor = Colors.White,
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Padding = new Thickness(14, 12)
		};
		VerticalStackLayout v = new VerticalStackLayout { Spacing = 6 };
		v.Children.Add(new Label { Text = title, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = TitleColor });
		v.Children.Add(new Label { Text = body, FontSize = 12, TextColor = SubColor, LineBreakMode = LineBreakMode.WordWrap });
		b.Content = v;
		return b;
	}
}
