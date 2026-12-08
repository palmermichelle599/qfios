using System;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Controls.Shapes;

namespace QFApp.Services;

/// <summary>当年生肖的小图标：按年份自动换（2026 = 马）。主页和统计页共用。</summary>
public static class ZodiacIcon
{
	private static readonly string[] Names = { "鼠", "牛", "虎", "兔", "龙", "蛇", "马", "羊", "猴", "鸡", "狗", "猪" };
	private static readonly string[] Emojis = { "🐀", "🐂", "🐅", "🐇", "🐉", "🐍", "🐎", "🐐", "🐒", "🐔", "🐕", "🐖" };

	/// <summary>0 基序号：子鼠=0 … 亥猪=11。</summary>
	public static int IndexOf(int year)
	{
		return (((year - 2020) % 12) + 12) % 12;
	}

	public static string NameOf(int year) { return Names[IndexOf(year)]; }
	public static string EmojiOf(int year) { return Emojis[IndexOf(year)]; }

	/// <summary>圆角徽标：生肖 emoji。</summary>
	public static View Badge(int year, Color back, double size = 44)
	{
		Border b = new Border
		{
			BackgroundColor = back,
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = size / 2 },
			WidthRequest = size,
			HeightRequest = size,
			HorizontalOptions = LayoutOptions.Center,
			VerticalOptions = LayoutOptions.Center,
			Content = new Label
			{
				Text = EmojiOf(year),
				FontSize = size * 0.55,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center
			}
		};
		return b;
	}

	/// <summary>🐎 马年 这样的小标签。</summary>
	public static View Chip(int year, Color back, Color fore)
	{
		HorizontalStackLayout h = new HorizontalStackLayout { Spacing = 4 };
		h.Children.Add(Badge(year, back, 34));
		h.Children.Add(new Label
		{
			Text = NameOf(year) + "年",
			FontSize = 11,
			TextColor = fore,
			VerticalOptions = LayoutOptions.Center
		});
		return h;
	}

	/// <summary>按当前开奖库最新一期的年份。</summary>
	public static int CurrentYear()
	{
		try
		{
			if (DrawStore.Rows != null && DrawStore.Rows.Count > 0)
			{
				string date = DrawStore.Rows[DrawStore.Rows.Count - 1].Date ?? "";
				int y;
				if (date.Length >= 4 && int.TryParse(date.Substring(0, 4), out y)) return y;
			}
		}
		catch
		{
		}
		return DateTime.Now.Year;
	}
}
