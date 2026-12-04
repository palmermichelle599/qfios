using System;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using QFApp.Pages;
using QFApp.Services;

namespace QFApp;

/// <summary>
/// 底部三个页签（照数据大师）：数据大师 / 文件 / 关于。
/// 「文件」放中间，方便管理 .fan 方案文件。
/// </summary>
public class MainTabs : TabbedPage
{
	public MainTabs()
	{
		BackgroundColor = Theme.PageBackground;
		BarBackgroundColor = Colors.White;
		BarTextColor = Theme.Primary;
		UnselectedTabColor = Color.FromArgb("#8A97A5");
		SelectedTabColor = Theme.Primary;

		Children.Add(Nav(new HomePage(), "数据大师", "🏠"));
		Children.Add(Nav(new FilesPage(), "文件", "📁"));
		Children.Add(Nav(new AiPage(), "AI", "🤖"));
		Children.Add(Nav(new AboutPage(), "关于", "ⓘ"));
	}

	private static NavigationPage Nav(Page root, string title, string glyph)
	{
		NavigationPage np = new NavigationPage(root)
		{
			Title = title,
			BarBackgroundColor = Colors.White,
			BarTextColor = Theme.Primary
		};
		np.IconImageSource = new FontImageSource
		{
			Glyph = glyph,
			Size = 22,
			Color = Theme.Primary,
			FontFamily = null
		};
		return np;
	}
}
