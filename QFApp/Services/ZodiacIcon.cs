using System;
using System.Collections.Generic;
using FFImageLoading.Maui;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Controls.Shapes;

namespace QFApp.Services;

/// <summary>当年生肖的小图标：按年份自动换（2026 = 马）。主页和统计页共用。</summary>
public static class ZodiacIcon
{
	private static readonly string[] Names = { "鼠", "牛", "虎", "兔", "龙", "蛇", "马", "羊", "猴", "鸡", "狗", "猪" };
	private static readonly string[] Emojis = { "🐀", "🐂", "🐅", "🐇", "🐉", "🐍", "🐎", "🐐", "🐒", "🐔", "🐕", "🐖" };

	/// <summary>会动的 GIF（Resources\Images，随 App 一起打包）。只登记真实存在的文件：
	/// 有就统一走 CachedImage 播放，没有的生肖继续用 emoji，绝不会因为缺图变空白。</summary>
	private static readonly Dictionary<int, string> Gifs = new Dictionary<int, string>
	{
		{ 6, "zodiac_ma.gif" }   // 0 基序号 6 = 马
	};

	/// <summary>0 基序号：子鼠=0 … 亥猪=11。</summary>
	public static int IndexOf(int year)
	{
		return (((year - 2020) % 12) + 12) % 12;
	}

	public static string NameOf(int year) { return Names[IndexOf(year)]; }
	public static string EmojiOf(int year) { return Emojis[IndexOf(year)]; }

	/// <summary>该生肖的动态图文件名；没有就返回 null（调用方回退 emoji）。</summary>
	public static string GifOf(int year)
	{
		string file;
		return Gifs.TryGetValue(IndexOf(year), out file) ? file : null;
	}

	/// <summary>圆角徽标：有 GIF 的生肖放动图，其余放生肖 emoji。</summary>
	public static View Badge(int year, Color back, double size = 48)
	{
		string gif = GifOf(year);
		View content;
		if (gif != null)
		{
			// FFImageLoading 的 CachedImage 在 iOS/Android 上会自动逐帧播放 GIF
			content = new CachedImage
			{
				Source = ImageSource.FromFile(gif),
				Aspect = Aspect.AspectFit,
				WidthRequest = size * 0.9,
				HeightRequest = size * 0.9,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center
			};
		}
		else
		{
			content = new Label
			{
				Text = EmojiOf(year),
				FontSize = size * 0.55,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center
			};
		}

		Border b = new Border
		{
			BackgroundColor = back,
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = size / 2 },
			WidthRequest = size,
			HeightRequest = size,
			HorizontalOptions = LayoutOptions.Center,
			VerticalOptions = LayoutOptions.Center,
			Content = content
		};
		return b;
	}

	/// <summary>🐎 马年 这样的小标签。整体靠右（放在 Grid 的 Auto 列里即可贴右边缘）。</summary>
	public static View Chip(int year, Color back, Color fore, double size = 48)
	{
		HorizontalStackLayout h = new HorizontalStackLayout
		{
			Spacing = 4,
			HorizontalOptions = LayoutOptions.End,
			VerticalOptions = LayoutOptions.Center
		};
		h.Children.Add(Badge(year, back, size));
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
