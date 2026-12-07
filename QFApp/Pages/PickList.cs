using System;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace QFApp.Pages;

/// <summary>
/// 把「选项很多」的 Picker 换成弹窗列表（照桌面版的做法：点一下弹出整列，不再用滚轮）。
/// Picker 仍然作为数据源保留（SelectedIndex / Items 照旧），只是不再显示，
/// 屏幕上显示的是一个按钮，点开是 ActionSheet 列表。
/// </summary>
internal static class PickList
{
	private static readonly Color Bg = Color.FromArgb("#EEF2F6");
	private static readonly Color Fg = Color.FromArgb("#1F2A36");

	public static View Attach(Page page, Picker picker, string title, int maxShow = 200)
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
				string[] items = new string[n];
				for (int i = 0; i < n; i++) items[i] = picker.Items[i];
				string pick = await page.DisplayActionSheet(title, "取消", null, items);
				if (string.IsNullOrEmpty(pick) || pick == "取消") return;
				int idx = Array.IndexOf(items, pick);
				if (idx >= 0) picker.SelectedIndex = idx;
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
