using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace QFApp.Pages;

/// <summary>
/// 结果框的公共行为（原版每个窗口都一样）：
///   ⛶ / ⤢  放大缩小 —— 全屏看结果（把页面上其它控件隐藏，再点恢复）
///   ⋮      菜单 —— 显示百分比 / 显示码次 / 本期☆标记 / 复制全部 / 另存为 / 存入公式库 / 清除结果
/// </summary>
internal static class ResultPanel
{
	public static bool ShowPercent = true;
	public static bool ShowMaCi = true;
	public static bool MarkStar = true;

	/// <summary>把 root 里除 outBox 之外的子控件隐藏/恢复。</summary>
	public static void ToggleFullscreen(VerticalStackLayout root, View outBox)
	{
		if (root == null || outBox == null) return;
		bool othersVisible = false;
		foreach (IView c in root.Children)
		{
			View v = c as View;
			if (v == null || v == outBox) continue;
			if (v.IsVisible) { othersVisible = true; break; }
		}
		foreach (IView c in root.Children)
		{
			View v = c as View;
			if (v == null || v == outBox) continue;
			v.IsVisible = !othersVisible;
		}
	}

	/// <summary>三点菜单。返回 true 表示结果被清空。</summary>
	public static async Task<bool> ShowMenuAsync(Page page, string title, Label body, Label hint, string libFileName)
	{
		string[] items =
		{
			(ShowPercent ? "✓ " : "  ") + "显示百分比",
			(ShowMaCi ? "✓ " : "  ") + "显示码次",
			(MarkStar ? "✓ " : "  ") + "本期☆标记",
			"复制全部",
			"另存为",
			"存入公式库",
			"清除结果"
		};
		string pick = await page.DisplayActionSheet(title + " · 结果操作", "取消", null, items);
		if (string.IsNullOrEmpty(pick) || pick == "取消") return false;

		string clean = pick.TrimStart(' ', '✓');
		switch (clean)
		{
			case "显示百分比":
				ShowPercent = !ShowPercent;
				break;
			case "显示码次":
				ShowMaCi = !ShowMaCi;
				break;
			case "本期☆标记":
				MarkStar = !MarkStar;
				break;
			case "复制全部":
				try
				{
					await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.SetTextAsync(body.Text ?? "");
					await page.DisplayAlert("已复制", "结果已复制到剪贴板。", "好");
				}
				catch (Exception ex)
				{
					await page.DisplayAlert("复制失败", ex.Message, "好");
				}
				break;
			case "另存为":
				await SaveAsync(page, body.Text, "结果");
				break;
			case "存入公式库":
				await SaveToLibAsync(page, body.Text, libFileName);
				break;
			case "清除结果":
				body.Text = "";
				if (hint != null) hint.Text = "";
				return true;
		}
		return false;
	}

	private static async Task SaveAsync(Page page, string text, string prefix)
	{
		try
		{
			Services.XyDirs.Ensure();
			string path = Path.Combine(Services.XyDirs.Root, prefix + "_" + DateTime.Now.ToString("MMdd_HHmmss") + ".txt");
			await File.WriteAllTextAsync(path, text ?? "");
			await page.DisplayAlert("已另存为", path, "好");
		}
		catch (Exception ex)
		{
			await page.DisplayAlert("另存失败", ex.Message, "好");
		}
	}

	private static async Task SaveToLibAsync(Page page, string text, string libFileName)
	{
		try
		{
			Services.XyDirs.Ensure();
			string name = string.IsNullOrWhiteSpace(libFileName) ? "公式库.txt" : libFileName;
			if (!name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) name += ".txt";
			string path = Path.Combine(Services.XyDirs.LibDir, name);
			await File.AppendAllTextAsync(path, (text ?? "") + "\n");
			await page.DisplayAlert("已存入公式库", path, "好");
		}
		catch (Exception ex)
		{
			await page.DisplayAlert("存入失败", ex.Message, "好");
		}
	}
}
