using System;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace QFApp.Pages;

/// <summary>
/// 「方案运算」独立页：从管理页页头的「▶ 运算」PushAsync 进来。
///
/// 导航栈因此是 主页 → PlanPage(管理) → PlanRunPage：
///   右滑一次 → 回管理页；再右滑 → 回主页。全部交给系统手势，不需要拦
///   InteractivePopGestureRecognizer、也不需要自定义 UIScreenEdgePanGestureRecognizer。
///
/// 内容完全复用 PlanPage 的运算区（树只读区 + 期次/连算N期/方向/同位/计算方案/详细内容
/// + 页头「▶ 开始 / ⏹ 停止」+ 结果区），只通过 EnterRunMode() 把其它面板收起来，
/// 没有第二份运算界面/计算逻辑。
/// </summary>
public class PlanRunPage : PlanPage
{
	public PlanRunPage(string path) : base()
	{
		Title = "方案运算 窗口7";
		EnterRunMode(path);

		// 左上「← 返回管理」＝ PopAsync（和右滑同一条路）
		Button back = new Button
		{
			Text = "← 返回管理",
			FontSize = 12,
			HeightRequest = 32,
			Padding = new Thickness(10, 0),
			CornerRadius = 8,
			BackgroundColor = Color.FromArgb("#EEF2F6"),
			TextColor = Color.FromArgb("#1F2A36"),
			HorizontalOptions = LayoutOptions.Start,
			VerticalOptions = LayoutOptions.Start,
			// 顶上是固定页头（方案组 + 开始/停止），按钮贴在它下面左上角，避免遮挡
			Margin = new Thickness(10, 46, 0, 0)
		};
		back.Clicked += async delegate
		{
			try { await Navigation.PopAsync(); } catch { }
		};
		try
		{
			View old = Content;
			Grid host = new Grid();
			host.Add(old);
			host.Add(back);
			Content = host;
		}
		catch
		{
		}
	}
}
