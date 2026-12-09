using System;
using System.Collections.Generic;
using FFImageLoading.Maui;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Controls.Shapes;

namespace QFApp.Services;

/// <summary>当年生肖的小图标：按年份自动换（2026 = 马、2027 = 羊 …），12 生肖都有会动的 GIF。
/// 主页和统计页共用。</summary>
public static class ZodiacIcon
{
	private static readonly string[] Names = { "鼠", "牛", "虎", "兔", "龙", "蛇", "马", "羊", "猴", "鸡", "狗", "猪" };
	private static readonly string[] Emojis = { "🐀", "🐂", "🐅", "🐇", "🐉", "🐍", "🐎", "🐐", "🐒", "🐔", "🐕", "🐖" };

	/// <summary>12 生肖的动态 GIF 文件名，下标和上面的 Names / Emojis 严格对齐
	/// （子鼠 0 … 亥猪 11）。文件在 Resources\Images\ 下，
	/// 由 QFApp.csproj 的 BundleResource Include="Resources\Images\*.gif" 打进 App 根目录。
	/// 某个生肖改名/删图时把这里对应项置空即可回退 emoji，绝不会因为缺图变空白。</summary>
	private static readonly string[] GifFiles =
	{
		"zodiac_shu.gif",    // 0 鼠
		"zodiac_niu.gif",    // 1 牛
		"zodiac_hu.gif",     // 2 虎
		"zodiac_tu.gif",     // 3 兔
		"zodiac_long.gif",   // 4 龙
		"zodiac_she.gif",    // 5 蛇
		"zodiac_ma.gif",     // 6 马
		"zodiac_yang.gif",   // 7 羊
		"zodiac_hou.gif",    // 8 猴
		"zodiac_ji.gif",     // 9 鸡
		"zodiac_gou.gif",    // 10 狗
		"zodiac_zhu.gif"     // 11 猪
	};

	/// <summary>0 基序号：子鼠=0 … 亥猪=11。</summary>
	public static int IndexOf(int year)
	{
		return (((year - 2020) % 12) + 12) % 12;
	}

	public static string NameOf(int year) { return Names[IndexOf(year)]; }
	public static string EmojiOf(int year) { return Emojis[IndexOf(year)]; }

	/// <summary>该年份生肖对应的动态图文件名（2026 马年→zodiac_ma.gif，2027 羊年→zodiac_yang.gif…）。
	/// 年份换算复用 IndexOf/当前年份逻辑，不是写死某一张；查不到就返回 null，调用方回退 emoji。</summary>
	public static string GifOf(int year)
	{
		int index = IndexOf(year);
		if (index < 0 || index >= GifFiles.Length) return null;
		string file = GifFiles[index];
		return string.IsNullOrEmpty(file) ? null : file;
	}

	/// <summary>生肖 emoji 标签：GIF 缺席 / 播放失败时用它顶替，保证图标不会空白。</summary>
	private static Label EmojiView(int year, double size)
	{
		return new Label
		{
			Text = EmojiOf(year),
			FontSize = size * 0.55,
			HorizontalOptions = LayoutOptions.Center,
			VerticalOptions = LayoutOptions.Center
		};
	}

	/// <summary>圆角徽标：12 生肖都放会动的 GIF；GIF 缺席或播放失败时退回生肖 emoji。</summary>
	public static View Badge(int year, Color back, double size = 48)
	{
		Border b = new Border
		{
			BackgroundColor = back,
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = size / 2 },
			WidthRequest = size,
			HeightRequest = size,
			HorizontalOptions = LayoutOptions.Center,
			VerticalOptions = LayoutOptions.Center
		};

		string gif = GifOf(year);
		if (gif == null)
		{
			b.Content = EmojiView(year, size);
			return b;
		}

		// FFImageLoading 的 CachedImage 在 iOS/Android 上会自动逐帧播放 GIF
		CachedImage img = new CachedImage
		{
			Source = ImageSource.FromFile(gif),
			Aspect = Aspect.AspectFit,
			WidthRequest = size * 0.9,
			HeightRequest = size * 0.9,
			HorizontalOptions = LayoutOptions.Center,
			VerticalOptions = LayoutOptions.Center
		};
		// 兜底：图没打进包 / 解码失败时换成该生肖的 emoji，宁可不动也不能空白
		img.ErrorCommand = new Command(() => { b.Content = EmojiView(year, size); });
		b.Content = img;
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
