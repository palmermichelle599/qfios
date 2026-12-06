using System;
using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace QFApp;

public class App : Application
{
	protected override Window CreateWindow(IActivationState activationState)
	{
		return new Window((Microsoft.Maui.Controls.Page)new QFApp.Pages.SplashPage());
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
}
