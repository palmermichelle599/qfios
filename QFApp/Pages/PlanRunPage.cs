using System;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using QFApp.Services;
using Microsoft.Maui.Graphics;

namespace QFApp.Pages;

/// <summary>
/// 「方案运算」独立页：由 PlanPage 顶部页头的「▶ 运算」按钮
/// `Navigation.PushAsync(new PlanRunPage(_currentPath))` 打开。
///
/// 返回行为改成**确定性**，不依赖系统手势层数：
///   · OnAppearing 把系统 pop 手势 Enabled=false（右滑不可能弹回主页），OnDisappearing 恢复；
///   · 自己挂 UIScreenEdgePanGestureRecognizer(Left)：右滑一次 = 一次 PopAsync（PlanRunPage → PlanPage）；
///   · 顶部最左「‹ 返回」（44×44，画在 PlanPage 固定页头第 0 列）同样一次 PopAsync。
/// 导航栈只在 Debug 日志里打 [NAV] 行，界面上不再显示调试小字。
/// </summary>
public class PlanRunPage : PlanPage
{
#if IOS
	private UIKit.UIScreenEdgePanGestureRecognizer _edge;
#endif
	private readonly bool _autoStart;
	private bool _autoStarted;

	/// <param name="autoStart">true = 进来就自动开始计算（用户点「▶ 运算」就是一次点击直接算，
	/// 不用再在这个页面上点一次「▶ 开始」）。</param>
	public PlanRunPage(string path, bool autoStart = false) : base()
	{
		Title = "方案运算 窗口7";
		_autoStart = autoStart;
		EnterRunMode(path);
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		EnsurePlanPageBelow();
		LogNavStack();
#if IOS
		HookIosBackGesture();
#endif
		if (_autoStart && !_autoStarted)
		{
			_autoStarted = true;
			try
			{
				Dispatcher.DispatchSafe("PlanRunPage", delegate { _ = StartAutoRunAsync(); });
			}
			catch { }
		}
	}

	/// <summary>进来后自动算一次（等界面布局完再跑，避免第一帧还没画就卡住）。</summary>
	private async System.Threading.Tasks.Task StartAutoRunAsync()
	{
		try
		{
			await System.Threading.Tasks.Task.Delay(120);
			await RunCurrentPlanAsync();
		}
		catch
		{
		}
	}

	protected override void OnDisappearing()
	{
#if IOS
		RestoreIosBackGesture();
#endif
		base.OnDisappearing();
	}

	/// <summary>如果栈里没有 PlanPage，就在本页下面补一层，保证右滑/返回落点是方案管理页。</summary>
	private void EnsurePlanPageBelow()
	{
		try
		{
			if (Navigation == null || Navigation.NavigationStack == null) return;
			foreach (Page p in Navigation.NavigationStack)
			{
				if (p is PlanPage && !ReferenceEquals(p, this)) return;   // 已在栈里
			}
			Navigation.InsertPageBefore(new PlanPage(), this);
		}
		catch
		{
		}
	}

	private void LogNavStack()
	{
		try
		{
			string text = "栈: " + NavStackText();
			System.Diagnostics.Debug.WriteLine("[NAV] " + text);
		}
		catch
		{
		}
	}

#if IOS
	/// <summary>禁用系统 pop 手势（右滑不可能直接弹回主页）。</summary>
	private void HookIosBackGesture()
	{
		try
		{
			UIKit.UIViewController vc = Microsoft.Maui.ApplicationModel.Platform.GetCurrentUIViewController();
			UIKit.UINavigationController nc = vc != null ? vc.NavigationController : null;
			if (nc != null && nc.InteractivePopGestureRecognizer != null)
				nc.InteractivePopGestureRecognizer.Enabled = false;
			if (vc == null || vc.View == null) return;
			if (_edge == null)
			{
				_edge = new UIKit.UIScreenEdgePanGestureRecognizer(OnEdgePan);
				_edge.Edges = UIKit.UIRectEdge.Left;
			}
			if (_edge.View != vc.View) vc.View.AddGestureRecognizer(_edge);
		}
		catch
		{
		}
	}

	private void RestoreIosBackGesture()
	{
		try
		{
			UIKit.UIViewController vc = Microsoft.Maui.ApplicationModel.Platform.GetCurrentUIViewController();
			UIKit.UINavigationController nc = vc != null ? vc.NavigationController : null;
			if (nc != null && nc.InteractivePopGestureRecognizer != null)
				nc.InteractivePopGestureRecognizer.Enabled = true;
			if (_edge != null && _edge.View != null) _edge.View.RemoveGestureRecognizer(_edge);
		}
		catch
		{
		}
	}

	/// <summary>运算页右滑：只弹一层（PlanRunPage → PlanPage）。</summary>
	private void OnEdgePan(UIKit.UIScreenEdgePanGestureRecognizer gr)
	{
		try
		{
			if (gr == null || gr.State != UIKit.UIGestureRecognizerState.Ended) return;
			CoreGraphics.CGPoint t = gr.TranslationInView(gr.View);
			if (t.X > 60)
			{
				UIKit.UINavigationController nc = Microsoft.Maui.ApplicationModel.Platform.GetCurrentUIViewController()?.NavigationController;
				if (nc != null && nc.ViewControllers != null && nc.ViewControllers.Length > 1)
					nc.PopViewController(true);   // 明确只 pop 一层
				else
					_ = Navigation.PopAsync();
			}
		}
		catch
		{
		}
	}
#endif
}
