using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using QFApp.Services;

namespace QFApp.Pages;

/// <summary>
/// 「从公式库载入」的公共选择器：一个窗口存进 XY/公式库 的文件，别的窗口都能选出来用。
/// </summary>
internal static class LibraryPicker
{
	private const int MaxShow = 40;

	/// <summary>选一个公式库文件，载入到 target 输入框。返回是否载入成功。</summary>
	public static async Task<bool> PickAsync(Page page, Editor target, string title)
	{
		if (page == null || target == null) return false;
		List<string> files = FormulaLibrary.Files();
		if (files.Count == 0)
		{
			await page.DisplayAlert("公式库是空的",
				"先在结果框右上角 ⋮ →「存入公式库」，或在「文件」页把 .txt/.xyk 放进 公式库 目录。\n\n目录：" + FormulaLibrary.Dir,
				"好");
			return false;
		}

		List<string> shown = new List<string>();
		for (int i = 0; i < files.Count && i < MaxShow; i++)
		{
			shown.Add(FormulaLibrary.DisplayName(files[i]));
		}
		string pick = await page.DisplayActionSheet(title ?? "从公式库载入", "取消", null, shown.ToArray());
		if (string.IsNullOrEmpty(pick) || pick == "取消") return false;

		int idx = shown.IndexOf(pick);
		if (idx < 0) return false;

		int bad;
		string text = FormulaLibrary.LoadText(files[idx], out bad);
		if (string.IsNullOrWhiteSpace(text))
		{
			await page.DisplayAlert("载入失败", "这个文件里没有可读的公式：" + shown[idx], "好");
			return false;
		}
		target.Text = text;
		return true;
	}
}
