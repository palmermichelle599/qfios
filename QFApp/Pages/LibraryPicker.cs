using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using QFApp.Services;

namespace QFApp.Pages;

/// <summary>
/// 「从公式库导入」的公共选择器：可以选单个文件，也可以选一个文件夹（整目录合并导入）。
/// 一个窗口存进 XY/公式库 的文件/文件夹，别的窗口都能选出来用。
/// </summary>
internal static class LibraryPicker
{
	private const int MaxShow = 40;

	/// <summary>先问「文件还是文件夹」，再选，载入到 target 输入框。返回是否载入成功。</summary>
	public static async Task<bool> PickAsync(Page page, Editor target, string title)
	{
		if (page == null || target == null) return false;
		string text = await PickTextAsync(page, title);
		if (string.IsNullOrEmpty(text)) return false;
		target.Text = text;
		return true;
	}

	/// <summary>只取文本（窗口1 这种没有输入框、把公式直接交给查询内核的场合）。</summary>
	public static async Task<string> PickTextAsync(Page page, string title)
	{
		if (page == null) return "";
		string mode = await page.DisplayActionSheet(title ?? "从公式库导入", "取消", null,
			"选择公式库文件", "选择文件夹（整目录导入）");
		if (string.IsNullOrEmpty(mode) || mode == "取消") return "";
		if (mode.StartsWith("选择文件夹", StringComparison.Ordinal)) return await PickFolderTextAsync(page, title);
		return await PickFileTextAsync(page, title);
	}

	/// <summary>选单个公式库文件。</summary>
	public static async Task<bool> PickFileAsync(Page page, Editor target, string title)
	{
		string text = await PickFileTextAsync(page, title);
		if (string.IsNullOrEmpty(text)) return false;
		target.Text = text;
		return true;
	}

	/// <summary>选一个文件夹，把里面（含子目录）的公式库全部合并导入。</summary>
	public static async Task<bool> PickFolderAsync(Page page, Editor target, string title)
	{
		string text = await PickFolderTextAsync(page, title);
		if (string.IsNullOrEmpty(text)) return false;
		target.Text = text;
		return true;
	}

	private static async Task<string> PickFileTextAsync(Page page, string title)
	{
		List<string> files = FormulaLibrary.Files();
		if (files.Count == 0)
		{
			await page.DisplayAlert("公式库是空的",
				"先在结果框右上角 ⋮ →「存入公式库」，或把 .txt/.xyk 放进 公式库 目录。\n\n目录：" + FormulaLibrary.Dir,
				"好");
			return "";
		}

		List<string> shown = new List<string>();
		for (int i = 0; i < files.Count && i < MaxShow; i++) shown.Add(FormulaLibrary.DisplayName(files[i]));
		string pick = await page.DisplayActionSheet(title ?? "从公式库导入", "取消", null, shown.ToArray());
		if (string.IsNullOrEmpty(pick) || pick == "取消") return "";
		int idx = shown.IndexOf(pick);
		if (idx < 0) return "";

		int bad;
		string text = FormulaLibrary.LoadText(files[idx], out bad);
		if (string.IsNullOrWhiteSpace(text))
		{
			await page.DisplayAlert("载入失败", "这个文件里没有可读的公式：" + shown[idx], "好");
			return "";
		}
		await page.DisplayAlert("已导入", shown[idx] + "\n共 " + FormulaLibrary.CountLines(text) + " 条公式", "好");
		return text;
	}

	private static async Task<string> PickFolderTextAsync(Page page, string title)
	{
		List<string> dirs = FormulaLibrary.Directories();
		if (dirs.Count == 0)
		{
			await page.DisplayAlert("公式库是空的",
				"先在结果框右上角 ⋮ →「存入公式库」，或把 .txt/.xyk 放进 公式库 目录。\n\n目录：" + FormulaLibrary.Dir,
				"好");
			return "";
		}

		List<string> shown = new List<string>();
		for (int i = 0; i < dirs.Count && i < MaxShow; i++)
			shown.Add(string.IsNullOrEmpty(dirs[i]) ? "（整个公式库）" : dirs[i]);
		string pick = await page.DisplayActionSheet(title ?? "从公式库文件夹导入", "取消", null, shown.ToArray());
		if (string.IsNullOrEmpty(pick) || pick == "取消") return "";
		int idx = shown.IndexOf(pick);
		if (idx < 0) return "";

		int files, bad;
		string text = FormulaLibrary.LoadDirectory(dirs[idx], out files, out bad);
		if (string.IsNullOrWhiteSpace(text))
		{
			await page.DisplayAlert("载入失败", "这个文件夹里没有可读的公式库：" + shown[idx], "好");
			return "";
		}
		await page.DisplayAlert("已导入文件夹",
			shown[idx] + "\n共 " + files + " 个公式库文件、" + FormulaLibrary.CountLines(text) + " 条公式"
			+ (bad > 0 ? "\n（跳过 " + bad + " 条无效公式）" : ""), "好");
		return text;
	}
}
