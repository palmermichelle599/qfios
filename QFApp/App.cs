using System;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using QFApp.Services;

namespace QFApp;

public class App : Application
{
	protected override Window CreateWindow(IActivationState activationState)
	{
		// 启动就先拉最新一期开奖（后台进行，不阻塞界面）；失败则继续用包内/本地数据
		_ = StartupRefreshAsync();
		return new Window((Microsoft.Maui.Controls.Page)new MainTabs());
	}

	/// <summary>
	/// 启动时的数据刷新：联网取到的最新一期合并进本地缓存。
	/// 计算时的目标期次始终是「最新已开奖 + 1」，所以数据越新，期数越准。
	/// </summary>
	private static async Task StartupRefreshAsync()
	{
		try
		{
			await Task.Delay(300);
			DrawRepo.LoadCustom();
			try { FormulaLibrary.OrganizeExisting(); } catch { }
			DrawRepo.RestoreCurrent();
			await DrawStore.LoadAsync(true);                  // 按记住的彩种重新载入                            // 恢复用户导入的彩种
			int changed = await DrawRepo.UpdateAllAsync();   // 所有彩种都更新
			if (changed > 0)
			{
				await DrawStore.LoadAsync(true);
			}
			else
			{
				// 没更新也要保证内存里有一份
				await DrawStore.LoadAsync(false);
			}
		}
		catch
		{
			try
			{
				await DrawStore.LoadAsync(false);
			}
			catch
			{
			}
		}
	}
}
