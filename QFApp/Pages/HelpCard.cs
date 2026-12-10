using System;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

/// <summary>
/// 「功能注解」里的官方说明卡 —— 直接显示 APK 自带帮助原文（assets/help/windowN.txt，
/// 由 Services/WindowHelp.cs 读 Resources\Raw\qf\help\windowN.txt 并清洗成手机可读）。
///
/// 默认折叠 3 行，点「展开官方说明」看全文；窗口没有帮助文件时 Build 返回 null，调用方跳过即可。
/// 工作台（窗口1~6、8）把同样的内容接在自己的「功能注解」卡里，这里给方案设计（窗口7）
/// 和脚本（窗口9）两个独立页面用。
/// </summary>
internal static class HelpCard
{
	public static View Build(int windowNo)
	{
		string text = WindowHelp.Of(windowNo);
		if (string.IsNullOrEmpty(text)) return null;

		VerticalStackLayout inner = new VerticalStackLayout { Spacing = 2 };
		inner.Children.Add(new Label
		{
			Text = "功能注解 · 官方说明（" + WindowHelp.WindowName(windowNo) + "）",
			FontSize = 10,
			TextColor = Color.FromArgb("#7A8794"),
			FontAttributes = FontAttributes.Bold
		});

		Label body = new Label
		{
			Text = text,
			FontSize = 10,
			TextColor = Color.FromArgb("#5A6672"),
			LineHeight = 1.15,
			LineBreakMode = LineBreakMode.WordWrap,
			MaxLines = 3
		};
		inner.Children.Add(body);

		bool expanded = false;
		Button more = new Button
		{
			Text = "展开官方说明 ▾",
			FontSize = 10,
			HeightRequest = 26,
			Padding = new Thickness(6, 0),
			CornerRadius = 6,
			BackgroundColor = Colors.Transparent,
			TextColor = Color.FromArgb("#2F6BFF"),
			HorizontalOptions = LayoutOptions.Start,
			IsVisible = WindowHelp.LineCount(text) > 3
		};
		more.Clicked += delegate
		{
			expanded = !expanded;
			body.MaxLines = expanded ? -1 : 3;
			more.Text = expanded ? "收起官方说明 ▴" : "展开官方说明 ▾";
		};
		inner.Children.Add(more);

		return new Border
		{
			BackgroundColor = Color.FromArgb("#F6F8FA"),
			Stroke = Color.FromArgb("#E5EAF0"),
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 8 },
			Padding = new Thickness(10, 6),
			Content = inner
		};
	}
}
