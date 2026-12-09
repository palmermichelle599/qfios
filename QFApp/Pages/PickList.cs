using System;
using Microsoft.Maui.Controls.PlatformConfiguration;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace QFApp.Pages;

/// <summary>
/// 把「选项很多」的 Picker 换成弹窗列表（PickListSheet：行高 40、自动定位到当前项/最新一期）。
/// Picker 仍然作为数据源保留（SelectedIndex / Items 照旧），只是不再显示。
/// </summary>
internal static class PickList
{
	private static readonly Color Bg = Color.FromArgb("#EEF2F6");
	private static readonly Color Fg = Color.FromArgb("#1F2A36");

	public static View Attach(Page page, Picker picker, string title, int maxShow = 400)
	{
		Button btn = new Button
		{
			Text = (picker.SelectedItem != null ? picker.SelectedItem.ToString() : title) + "  ▾",
			FontSize = 12,
			HeightRequest = 36,
			Padding = new Thickness(10, 0),
			CornerRadius = 8,
			BackgroundColor = Bg,
			TextColor = Fg,
			HorizontalOptions = LayoutOptions.Fill
		};
		picker.IsVisible = false;

		picker.SelectedIndexChanged += delegate
		{
			btn.Text = (picker.SelectedItem != null ? picker.SelectedItem.ToString() : title) + "  ▾";
		};

		btn.Clicked += async delegate
		{
			try
			{
				int n = Math.Min(picker.Items.Count, maxShow);
				if (n == 0) { await page.DisplayAlert(title, "这里还没有可选项。", "好"); return; }
				System.Collections.Generic.List<string> items = new System.Collections.Generic.List<string>(n);
				for (int i = 0; i < n; i++) items.Add(picker.Items[i]);
				int sel = picker.SelectedIndex;
				// 期次类下拉：最后一条就是最新一期，默认落到底部
				bool toEnd = title.IndexOf("期", StringComparison.Ordinal) >= 0;
				PickListSheet sheet = new PickListSheet(title, items, sel, idx => picker.SelectedIndex = idx, toEnd);
				NavigationPage np = new NavigationPage(sheet)
				{
					BarBackgroundColor = Color.FromArgb("#F5F6F8"),
					BarTextColor = Fg
				};
				// iOS 13+ 的 modal 默认是「页 sheet」卡片样式（看起来就是半屏）；强制全屏呈现，
				// 让列表和以前一样占满整屏（弹层自己的「先关、再回调」顺序不受影响）。
				Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.Page.SetModalPresentationStyle(
					np.On<Microsoft.Maui.Controls.PlatformConfiguration.iOS>(),
					Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.UIModalPresentationStyle.FullScreen);
				await page.Navigation.PushModalAsync(np);
			}
			catch
			{
			}
		};

		VerticalStackLayout v = new VerticalStackLayout { Spacing = 2 };
		v.Children.Add(btn);
		v.Children.Add(picker);   // 隐藏但保留在树上，数据绑定/事件照旧
		return v;
	}
}
