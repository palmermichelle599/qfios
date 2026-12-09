using System;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace QFApp.Pages;

/// <summary>
/// 九窗口切换：点一下弹出窗口列表（当前窗口打 ✓），选完直接跳过去。
/// 比原来的滚轮 Picker 快，和桌面版顶部的「窗口1..9」下拉一致。
/// </summary>
internal static class WindowNav
{
	public static readonly string[] Modes = { "query", "verify", "batch", "stats", "synth", "group", "fangan", "random", "lua" };

	/// <summary>九窗口名称：照源码 Dth742.rc 里 9 个主对话框的窗口标题
	/// （IDD_XY_DIALOG1..9：公式查询/公式验证/批量计算/号码统计/结果综合/分组功能/方案设计/随机公式/方案脚本），
	/// 与 XiaoYaoDlg.cpp 7886–7893 的 Tab 文案一致。</summary>
	public static readonly string[] Names =
	{
		"公式查询 窗口1", "公式验证 窗口2", "批量计算 窗口3", "号码统计 窗口4",
		"结果综合 窗口5", "分组功能 窗口6", "方案设计 窗口7", "随机公式 窗口8", "方案脚本 窗口9"
	};

	public static string NameOf(int i)
	{
		return (i >= 0 && i < Names.Length) ? Names[i] : "切换窗口";
	}

	private static Page PageFor(int i)
	{
		switch (i)
		{
			case 0: return new WorkbenchPage("query");
			case 1: return new VerifyPage();
			case 2: return new BatchPage();
			case 3: return new StatsPage();
			case 4: return new SynthPage();
			case 5: return new GroupPage();
			case 6: return new PlanPage();
			case 7: return new RandomPage();
			case 8: return new LuaPage();
			default: return null;
		}
	}

	/// <summary>弹出九窗口列表并跳转（TopBar 里的窗口按钮也用它）。
	/// 标题名照源码 XiaoYaoDlg.cpp 7886–7893 的 Tab 文案（公式查询/公式验证/批量计算/号码统计/结果综合/分组功能/方案设计/随机公式/方案脚本）。
	/// 顺序（不能反）：PickListSheet 自己先 DismissAsync（await Pop 完成）再回调到这里（PickListSheet.cs 107-112），
	/// 所以这里拿到结果时列表页已经不在导航栈上，再 PushAsync 目标页才不会被那次 Pop 弹回去。
	/// 以前这里是 async void 里静默吞异常，失败时表现就是「点标题没反应」；现在失败会弹提示。</summary>
	public static async Task ShowListAsync(Page page, int cur)
	{
		if (page == null) return;
		string[] items = new string[Names.Length];
		for (int i = 0; i < Names.Length; i++) items[i] = (i == cur ? "✓ " : "   ") + Names[i];
		string pick;
		try
		{
			pick = await Pickers.Choose(page, "切换窗口", items, cur);
		}
		catch (Exception ex)
		{
			await AlertAsync(page, "窗口切换失败", ex.Message);
			return;
		}
		if (string.IsNullOrEmpty(pick) || pick == "取消") return;
		string clean = pick.TrimStart(' ', '✓').Trim();
		int idx = Array.IndexOf(Names, clean);
		if (idx < 0 || idx == cur) return;
		Page target = PageFor(idx);
		if (target == null) return;
		// Pickers.Choose 返回时列表页已经自己 Pop 完成，这里再让出一帧 + 一小段延迟，
		// 避免 iOS 上「push 紧跟 pop 动画」偶尔把新页也带走（之前「跳过去又被弹回」就是顺序反了）。
		await Task.Yield();
		await Task.Delay(60);
		try
		{
			if (page.Navigation != null && page.Navigation.NavigationStack.Count > 0)
			{
				await page.Navigation.PushAsync(target);
			}
			else
			{
				// 页面不在导航栈里（异常场景）：退回模态打开，至少能切过去
				Page root = Application.Current != null ? Application.Current.MainPage : null;
				if (root == null) return;
				await root.Navigation.PushModalAsync(new NavigationPage(target));
			}
		}
		catch (Exception ex)
		{
			await AlertAsync(page, "窗口切换失败", ex.Message);
		}
	}

	private static async Task AlertAsync(Page page, string title, string message)
	{
		try
		{
			if (page != null) await page.DisplayAlertAsync(title, message, "好");
		}
		catch
		{
		}
	}

	/// <summary>固定顶部：窗口切换条一直显示，下面才是可滚动内容。</summary>
	public static View Pin(Page page, int cur, View body)
	{
		// 导航栏标题和顶部切换条会重复显示同一个窗口名，只保留切换条
		try
		{
			if (page != null) page.Title = "";
		}
		catch
		{
		}
		Grid g = new Grid
		{
			RowDefinitions =
			{
				new RowDefinition { Height = GridLength.Auto },
				new RowDefinition { Height = GridLength.Star }
			}
		};
		View bar = Switcher(page, cur);
		bar.Margin = new Thickness(12, 6, 12, 0);
		g.Add(bar, 0, 0);
		g.Add(body, 0, 1);
		return g;
	}

	/// <summary>建一个「当前窗口 ▾」按钮，点开就是窗口列表。</summary>
	public static View Switcher(Page page, int cur)
	{
		Button b = new Button
		{
			Text = NameOf(cur) + "   ▾",
			FontSize = 14,
			HeightRequest = 40,
			CornerRadius = 10,
			Padding = new Thickness(12, 0),
			HorizontalOptions = LayoutOptions.Fill,
			BackgroundColor = Colors.White,
			TextColor = Color.FromArgb("#2F6BFF"),
			BorderWidth = 1,
			BorderColor = Color.FromArgb("#E3EAF3")
		};
		b.Clicked += async delegate
		{
			await ShowListAsync(page, cur);
		};
		return b;
	}
}
