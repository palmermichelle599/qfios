using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;

namespace QFApp.Pages
{
	/// <summary>
	/// 全屏列表选择（替代 iOS 原生 ActionSheet）：整页列表、行高紧凑、当前项高亮。
	/// 用户返回/取消时结果为空串，调用方按「没选」处理即可。
	/// </summary>
	public static class Pickers
	{
		public static async Task<string> Choose(Page host, string title, IList<string> items, int selected = -1)
		{
			if (host == null || items == null || items.Count == 0) return "";
			TaskCompletionSource<string> tcs = new TaskCompletionSource<string>();
			bool done = false;
			PickListSheet page = new PickListSheet(title, items, selected, delegate (int idx)
			{
				done = true;
				tcs.TrySetResult(idx >= 0 && idx < items.Count ? items[idx] : "");
			});
			page.Disappearing += delegate
			{
				// 直接按返回键离开：当成取消
				if (!done) tcs.TrySetResult("");
			};
			try
			{
				if (host.Navigation != null) await host.Navigation.PushAsync(page);
				else await host.Navigation.PushModalAsync(new NavigationPage(page), false);
			}
			catch
			{
				return "";
			}
			return await tcs.Task;
		}

		public static async Task<int> ChooseIndex(Page host, string title, IList<string> items, int selected = -1)
		{
			string pick = await Choose(host, title, items, selected);
			if (string.IsNullOrEmpty(pick)) return -1;
			for (int i = 0; i < items.Count; i++) if (items[i] == pick) return i;
			return -1;
		}
	}
}
