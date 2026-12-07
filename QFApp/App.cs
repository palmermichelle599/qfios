using System;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using QFApp.Pages;
using QFApp.Services;

namespace QFApp;

public class App : Application
{
	protected override Window CreateWindow(IActivationState activationState)
	{
		// 先恢复「上次选的彩种 / 用户自定义彩种」，再建界面。
		// 之前是建完窗口才恢复，导致首次打开首页显示的彩种名和实际数据不一致，
		// 必须手动切换一次才对得上。
		try
		{
			DrawRepo.LoadCustom();
			DrawRepo.RestoreCurrent();
		}
		catch
		{
		}

		// 直接进主界面（去掉启动画面）
		Window w = new Window(new MainTabs());
		_ = StartupAsync();
		return w;
	}

	/// <summary>启动：恢复彩种、整理公式库、导入 Inbox、建 nq 目录、联网更新开奖。</summary>
	private static async System.Threading.Tasks.Task StartupAsync()
	{
		try
		{
			DrawRepo.LoadCustom();          // 用户导入的彩种
			DrawRepo.RestoreCurrent();      // 上次选的彩种
			await DrawStore.LoadAsync(true);
		}
		catch
		{
		}

		try { FormulaLibrary.OrganizeExisting(); } catch { }
		InboxImport();
		EnsureNqDir();

		try
		{
			int changed = await DrawRepo.UpdateAllAsync();
			if (changed > 0) await DrawStore.LoadAsync(true);
		}
		catch
		{
		}
	}

	/// <summary>iOS「用其他应用打开/拷贝到本App」的文件会落在 Documents/Inbox，启动时导入公式库。</summary>
	private static void InboxImport()
	{
		try
		{
			string inbox = System.IO.Path.Combine(
				Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Inbox");
			if (!System.IO.Directory.Exists(inbox)) return;
			foreach (string f in System.IO.Directory.GetFiles(inbox))
			{
				try
				{
					if (!f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) continue;
					string text = System.IO.File.ReadAllText(f);
					if (text.Trim().Length == 0) continue;
					FormulaLibrary.Save(System.IO.Path.GetFileName(f), text, false);
					System.IO.File.Delete(f);
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
	}

	/// <summary>「文件」App 里可见的 nq 指令目录。按用户要求放进 XY 里。</summary>
	private static void EnsureNqDir()
	{
		try
		{
			Services.XyDirs.Ensure();
			System.IO.Directory.CreateDirectory(System.IO.Path.Combine(Services.XyDirs.Root, "nq指令"));
			// 旧位置（Documents/nq指令）里如果有脚本，搬过来
			string oldDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "nq指令");
			if (System.IO.Directory.Exists(oldDir))
			{
				string newDir = System.IO.Path.Combine(Services.XyDirs.Root, "nq指令");
				foreach (string f in System.IO.Directory.GetFiles(oldDir, "*.nq"))
				{
					try
					{
						string dst = System.IO.Path.Combine(newDir, System.IO.Path.GetFileName(f));
						if (!System.IO.File.Exists(dst)) System.IO.File.Copy(f, dst);
					}
					catch
					{
					}
				}
			}
		}
		catch
		{
		}
	}
}
