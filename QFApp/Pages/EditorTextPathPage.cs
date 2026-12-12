using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using FanEditor;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using QFApp.Services;
using Path = System.IO.Path;

namespace QFApp.Pages;

/// <summary>
/// 方案编辑器 → 批量 → 文本路径：先「选目录…/选文件…」，序号连续化只读目录里真实的 .txt 文件名
/// （第 1 个文本步 → 目录第 1 个文件…），不够就提示差几个；不自己生成 00001。
/// 改完只写内存，回编辑器点「保存 / 另存副本」落盘。
/// </summary>
internal sealed class EditorTextPathPage : ContentPage
{
	private static readonly Color PageColor = Color.FromArgb("#EEF2F6");
	private static readonly Color TitleColor = Color.FromArgb("#1F2A36");
	private static readonly Color SubColor = Color.FromArgb("#8A97A5");
	private static readonly Color Accent = Color.FromArgb("#2F6BFF");

	private readonly FanDoc _doc;
	private readonly string _planPath;
	private readonly Entry _path = new Entry { FontSize = 12, Placeholder = "目录或文件（先点旁边的「选目录…」/「选文件…」）" };
	private readonly Label _preview = new Label { FontSize = 11, TextColor = TitleColor, LineBreakMode = LineBreakMode.WordWrap };
	private readonly Label _status = new Label { FontSize = 11, TextColor = SubColor, Margin = new Thickness(12, 2, 12, 10) };

	public EditorTextPathPage(FanDoc doc, string planPath)
	{
		_doc = doc;
		_planPath = planPath;
		Title = "文本路径";
		BackgroundColor = PageColor;

		VerticalStackLayout root = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(12, 8, 12, 24) };
		root.Children.Add(new Label { Text = "文本路径（目录里的真实 .txt 文件名）", FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = TitleColor });
		root.Children.Add(_path);

		Grid pick = new Grid { ColumnSpacing = 8 };
		pick.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		pick.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		Button dir = Big("📁 选目录…", async delegate { await PickDirAsync(); });
		Button file = Big("📄 选文件…", async delegate { await PickFileAsync(); });
		pick.Add(dir, 0, 0);
		pick.Add(file, 1, 0);
		root.Children.Add(pick);

		root.Children.Add(new Label { Text = "序号连续化：第 1 个文本步 → 目录第 1 个 txt，第 2 步 → 第 2 个…（读目录真实文件名）", FontSize = 11, TextColor = SubColor, LineBreakMode = LineBreakMode.WordWrap });
		Button seq = Big("① 序号连续化（真实文件名）", async delegate { await SequenceAsync(); });
		Button pre = Big("② 前缀替换", async delegate { await PrefixAsync(); });
		Button assign = Big("③ 分配 txt（按序号）", async delegate { await SequenceAsync(); });
		root.Children.Add(seq);
		root.Children.Add(pre);
		root.Children.Add(assign);

		root.Children.Add(new Border
		{
			BackgroundColor = Colors.White,
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = 8 },
			Padding = new Thickness(10),
			Margin = new Thickness(0, 4),
			Content = _preview
		});
		root.Children.Add(_status);
		Content = new ScrollView { Content = root };

		try
		{
			string saved = UiState.Get(7, "design.textdir", "");
			if (!string.IsNullOrEmpty(saved)) _path.Text = saved;
		}
		catch { }
	}

	private Button Big(string text, EventHandler click)
	{
		Button b = new Button
		{
			Text = text,
			FontSize = 14,
			HeightRequest = 42,
			CornerRadius = 10,
			BackgroundColor = Colors.White,
			TextColor = TitleColor
		};
		b.Clicked += click;
		return b;
	}

	private async Task PickDirAsync()
	{
		try
		{
			string dir = await FilesPage.PickFolderAsync(this, "选择 txt 目录");
			if (string.IsNullOrEmpty(dir)) return;
			_path.Text = dir;
			UiState.Set(7, "design.textdir", dir);
			List<string> files = await Task.Run(delegate { return TxtAssign.Scan(dir, "*.txt"); });
			_preview.Text = files.Count == 0 ? "这个目录里没有 .txt" : ("目录里共 " + files.Count + " 个 .txt：\n" + string.Join("、", files.GetRange(0, Math.Min(8, files.Count)).ConvertAll(Path.GetFileName)));
		}
		catch (Exception ex) { _status.Text = "选目录失败：" + ex.Message; }
	}

	private async Task PickFileAsync()
	{
		try
		{
			string file = await FilesPage.PickAsync(this, "选择 txt 文件", ".txt|.xyk");
			if (string.IsNullOrEmpty(file)) return;
			_path.Text = file;   // 文本框显示选中的文件路径
			string dir = Path.GetDirectoryName(file) ?? "";
			if (dir.Length > 0) UiState.Set(7, "design.textdir", dir);
			_preview.Text = "已选文件：" + Path.GetFileName(file) + "\n目录：" + dir;
		}
		catch (Exception ex) { _status.Text = "选文件失败：" + ex.Message; }
	}

	private int TextStepCount()
	{
		int n = 0;
		for (int i = 0; i < _doc.Scheme.StepCount; i++)
		{
			TextSlotInfo t = _doc.TextOf(i);
			if (t != null && !t.IsEmpty) n++;
		}
		return n;
	}

	private List<int> TextSteps()
	{
		List<int> list = new List<int>();
		for (int i = 0; i < _doc.Scheme.StepCount; i++)
		{
			TextSlotInfo t = _doc.TextOf(i);
			if (t != null && !t.IsEmpty) list.Add(i);
		}
		return list;
	}

	private async Task SequenceAsync()
	{
		string dir = (_path.Text ?? "").Trim();
		if (dir.Length == 0) { _status.Text = "先点「选目录…」选一个放 txt 的目录。"; return; }
		if (File.Exists(dir)) dir = Path.GetDirectoryName(dir) ?? dir;
		List<string> files = null;
		try { files = await Task.Run(delegate { return TxtAssign.Scan(dir, "*.txt"); }); }
		catch (Exception ex) { _status.Text = "读目录失败：" + ex.Message; return; }
		if (files.Count == 0) { _status.Text = "这个目录里没有 .txt"; _preview.Text = "这个目录里没有 .txt"; return; }
		List<int> steps = TextSteps();
		int need = steps.Count;
		if (need == 0) { _status.Text = "这个方案没有带文本参数的步骤。"; return; }
		if (files.Count < need)
		{
			string msg = "目录里只有 " + files.Count + " 个 txt，差 " + (need - files.Count) + " 个";
			_status.Text = msg;
			_preview.Text = msg;
			return;
		}
		StringBuilder sb = new StringBuilder();
		for (int i = 0; i < Math.Min(6, need); i++)
			sb.Append("第 ").Append(steps[i] + 1).Append(" 步 → ").Append(Path.GetFileName(files[i])).Append("（目录第 ").Append(i + 1).Append(" 个）\n");
		if (need > 6) sb.Append("… 共 ").Append(need).Append(" 步");
		_preview.Text = sb.ToString();
		if (!await DisplayAlertAsync("序号连续化", "将 " + need + " 个文本步骤依次改成目录里的真实文件名。\n\n" + sb.ToString(), "确定", "取消")) return;
		Dictionary<int, string> map = new Dictionary<int, string>();
		for (int i = 0; i < need; i++)
		{
			TextSlotInfo t = _doc.TextOf(steps[i]);
			if (t == null) continue;
			map[t.Index] = XyDirs.ToXyRelative(files[i]);
		}
		int changed = 0;
		string err = null;
		try { changed = _doc.ApplyTexts(map, out err); }
		catch (Exception ex) { err = ex.Message; }
		_status.Text = err != null ? ("失败：" + err) : ("已改 " + changed + " 个文本槽（内存），回编辑器点「保存 / 另存副本」落盘");
	}

	private async Task PrefixAsync()
	{
		string oldPre = await DisplayPromptAsync("前缀替换", "旧前缀（目录/文件名开头）", "确定", "取消", "");
		if (string.IsNullOrEmpty(oldPre)) return;
		string newPre = await DisplayPromptAsync("前缀替换", "新前缀", "确定", "取消", "");
		if (newPre == null) return;
		List<int> steps = TextSteps();
		Dictionary<int, string> map = new Dictionary<int, string>();
		StringBuilder sb = new StringBuilder();
		int shown = 0;
		foreach (int i in steps)
		{
			TextSlotInfo t = _doc.TextOf(i);
			if (t == null || t.IsEmpty) continue;
			if (!t.Text.StartsWith(oldPre, StringComparison.OrdinalIgnoreCase)) continue;
			string nt = newPre + t.Text.Substring(oldPre.Length);
			map[t.Index] = nt;
			if (shown < 5) { sb.Append("第 ").Append(i + 1).Append(" 步 → ").Append(Path.GetFileName(nt)).Append('\n'); shown++; }
		}
		_preview.Text = map.Count == 0 ? "没有以「" + oldPre + "」开头的文本" : sb.ToString();
		if (map.Count == 0) return;
		if (!await DisplayAlertAsync("前缀替换", "将改 " + map.Count + " 个文本槽：\n" + sb.ToString(), "确定", "取消")) return;
		int changed = 0;
		string err = null;
		try { changed = _doc.ApplyTexts(map, out err); }
		catch (Exception ex) { err = ex.Message; }
		_status.Text = err != null ? ("失败：" + err) : ("已改 " + changed + " 个文本槽（内存）");
	}
}
