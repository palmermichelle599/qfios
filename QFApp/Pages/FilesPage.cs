using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

/// <summary>
/// 文件 —— 版式照数据大师：
///   文件            [📁+] [📄+] [⤓]
///   ↑  数据大师 / 方案组 / 各类 / 0循环操作   ⟳
///   [📄] 文件名.fan
///        2.4 KB
/// </summary>
public class FilesPage : ContentPage
{
	private static readonly Color PageColor = Color.FromArgb("#F5F6F8");
	private static readonly Color TitleColor = Color.FromArgb("#1F2A36");
	private static readonly Color SubColor = Color.FromArgb("#8A97A5");

	private readonly Label _crumb = new Label { FontSize = 12, TextColor = Color.FromArgb("#2F6BFF"), VerticalOptions = LayoutOptions.Center };
	private readonly VerticalStackLayout _list = new VerticalStackLayout { Spacing = 0 };
	private string _rel = "";

	/// <summary>选择模式：给「导入」按钮当文件选择器用，点文件就返回路径（不跳方案页）。</summary>
	private readonly bool _picking;
	private readonly System.Threading.Tasks.TaskCompletionSource<string> _pick;
	private readonly string _filter;
	/// <summary>true = 选目录模式（返回当前所在目录，而不是某个文件）。</summary>
	private readonly bool _folderMode;

	public FilesPage() : this(false, null, "", false) { }

	private FilesPage(bool picking, System.Threading.Tasks.TaskCompletionSource<string> pick, string filter, bool folderMode)
	{
		_picking = picking;
		_folderMode = folderMode;
		_pick = pick;
		_filter = filter ?? "";
		Title = picking ? "选择文件" : "文件";
		BackgroundColor = PageColor;

		// 三行 Grid：顶部栏(Auto) + 面包屑(Auto) + 列表(*)。
		// 之前是 VerticalStackLayout 里塞 ScrollView —— Stack 给子项无限高，
		// ScrollView 量出「内容多高就多高」，于是永远不滚、底部被 tab 栏挡住。
		Grid root = new Grid
		{
			RowDefinitions =
			{
				new RowDefinition { Height = GridLength.Auto },
				new RowDefinition { Height = GridLength.Auto },
				new RowDefinition { Height = GridLength.Star }
			}
		};

		Grid top = new Grid
		{
			Padding = new Thickness(12, 10),
			BackgroundColor = Colors.White,
			ColumnDefinitions =
			{
				new ColumnDefinition { Width = GridLength.Star },
				new ColumnDefinition { Width = GridLength.Auto },
				new ColumnDefinition { Width = GridLength.Auto },
				new ColumnDefinition { Width = GridLength.Auto },
				new ColumnDefinition { Width = GridLength.Auto }
			}
		};
		top.Add(new Label { Text = _picking ? (_folderMode ? "选择目录" : "选择文件") : "文件", FontSize = 18, TextColor = TitleColor, VerticalOptions = LayoutOptions.Center }, 0, 0);
		if (_picking)
		{
			if (_folderMode)
			{
				Button useThis = new Button { Text = "选这个目录", FontSize = 12, WidthRequest = 92, HeightRequest = 36, Padding = new Thickness(0), BackgroundColor = Color.FromArgb("#2F6BFF"), TextColor = Colors.White, CornerRadius = 8 };
				useThis.Clicked += delegate { _ = CompleteAsync(CurrentDir()); };
				top.Add(useThis, 1, 0);
			}
			Button cancel = new Button { Text = "取消", FontSize = 12, WidthRequest = 56, HeightRequest = 36, Padding = new Thickness(0), BackgroundColor = Color.FromArgb("#EEF2F6"), TextColor = TitleColor, CornerRadius = 8 };
			cancel.Clicked += delegate { _ = CancelAsync(); };
			top.Add(cancel, 4, 0);
		}
		else
		{
		Button addDir = new Button { Text = "📁＋", FontSize = 13, WidthRequest = 46, HeightRequest = 36, Padding = new Thickness(0), BackgroundColor = Colors.Transparent, TextColor = TitleColor };
		addDir.Clicked += delegate { _ = NewFolderAsync(); };
		top.Add(addDir, 1, 0);
		Button addFile = new Button { Text = "📄＋", FontSize = 13, WidthRequest = 46, HeightRequest = 36, Padding = new Thickness(0), BackgroundColor = Colors.Transparent, TextColor = TitleColor };
		addFile.Clicked += delegate { _ = ImportAsync(); };
		top.Add(addFile, 2, 0);
		Button down = new Button { Text = "⤓", FontSize = 16, WidthRequest = 46, HeightRequest = 36, Padding = new Thickness(0), BackgroundColor = Colors.Transparent, TextColor = TitleColor };
		down.Clicked += delegate { _ = ImportAsync(); };
		top.Add(down, 3, 0);
		Button fixExt = new Button { Text = "修后缀", FontSize = 11, WidthRequest = 56, HeightRequest = 36, Padding = new Thickness(0), BackgroundColor = Color.FromArgb("#EEF4FF"), TextColor = Color.FromArgb("#1E4FD8"), CornerRadius = 8 };
		fixExt.Clicked += delegate
		{
			int n = XyDirs.FixExtensions();
			_ = DisplayAlert("修复后缀", n > 0 ? ("已给 " + n + " 个无后缀文件补上 .txt") : "没有发现无后缀文件（都已带后缀）", "好");
			Refresh();
		};
		top.Add(fixExt, 5, 0);
		Button filza = new Button { Text = "Filza", FontSize = 12, WidthRequest = 52, HeightRequest = 36, Padding = new Thickness(0), BackgroundColor = Color.FromArgb("#EEF4FF"), TextColor = Color.FromArgb("#1E4FD8"), CornerRadius = 8 };
		filza.Clicked += delegate { _ = OpenFilzaAsync(); };
		top.Add(filza, 4, 0);
		}
		root.Add(top, 0, 0);

		Grid crumbBar = new Grid
		{
			Padding = new Thickness(12, 8),
			BackgroundColor = Colors.White,
			ColumnDefinitions =
			{
				new ColumnDefinition { Width = GridLength.Auto },
				new ColumnDefinition { Width = GridLength.Star },
				new ColumnDefinition { Width = GridLength.Auto }
			}
		};
		Button up = new Button { Text = "↑", FontSize = 16, WidthRequest = 36, HeightRequest = 32, Padding = new Thickness(0), BackgroundColor = Colors.Transparent, TextColor = TitleColor };
		up.Clicked += delegate { GoUp(); };
		crumbBar.Add(up, 0, 0);
		crumbBar.Add(_crumb, 1, 0);
		Button reload = new Button { Text = "⟳", FontSize = 15, WidthRequest = 36, HeightRequest = 32, Padding = new Thickness(0), BackgroundColor = Colors.Transparent, TextColor = TitleColor };
		reload.Clicked += delegate { _ = RefreshAsync(); };
		crumbBar.Add(reload, 2, 0);
		root.Add(crumbBar, 0, 1);

		// 列表独立滚动，底部留 32pt：最后几项不会被 Home 指示条/底部 tab 挡住
		ScrollView listScroll = new ScrollView
		{
			Content = _list,
			Padding = new Thickness(0, 0, 0, 32)
		};
		root.Add(listScroll, 0, 2);
		Content = root;
	}

	/// <summary>离开文件页时把系统右滑恢复：否则从文件页 Push 进来的页面（如方案设计）
	/// 会继承「pop 手势被禁用」的状态，右滑返回全部失效。</summary>
	protected override void OnDisappearing()
	{
		base.OnDisappearing();
#if IOS
		try
		{
			if (Microsoft.Maui.ApplicationModel.Platform.GetCurrentUIViewController() is UIKit.UINavigationController nc
				&& nc.InteractivePopGestureRecognizer != null)
			{
				nc.InteractivePopGestureRecognizer.Enabled = true;
			}
		}
		catch (Exception)
		{
		}
#endif
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		// iOS 的边缘右滑会把 NavigationPage 栈顶弹掉，回到没有内容的空页（表现为整页变白）。
		// 文件页不需要返回手势，直接关掉。
#if IOS
		try
		{
			if (Microsoft.Maui.ApplicationModel.Platform.GetCurrentUIViewController() is UIKit.UINavigationController nc
				&& nc.InteractivePopGestureRecognizer != null)
			{
				nc.InteractivePopGestureRecognizer.Enabled = false;
			}
		}
		catch (Exception)
		{
		}
#endif
		// 兜底：万一被 iOS 的右滑手势弹出了导航栈，这里把页面压回去，
		// 否则用户看到的是一张空白页（内容还在，只是不在栈上）
		try
		{
			bool onStack = false;
			foreach (Page p in Navigation.NavigationStack) if (ReferenceEquals(p, this)) { onStack = true; break; }
			if (!onStack) _ = Navigation.PushAsync(this, false);
		}
		catch
		{
		}
		Refresh();
		if (_list.Children.Count == 0)
			_list.Children.Add(new Label { Text = "（这个目录是空的）", FontSize = 12, TextColor = SubColor, Margin = new Thickness(16) });
	}

	private async System.Threading.Tasks.Task NewFolderAsync()
	{
		string name = await DisplayPromptAsync("新建文件夹", "文件夹名", "创建", "取消", "例如 我的方案");
		if (string.IsNullOrWhiteSpace(name)) return;
		try
		{
			string baseDir = BaseDir;
			string dir = string.IsNullOrEmpty(_rel) ? baseDir : System.IO.Path.Combine(baseDir, _rel);
			Directory.CreateDirectory(System.IO.Path.Combine(dir, name.Trim()));
			Refresh();
		}
		catch (Exception ex)
		{
			await DisplayAlert("创建失败", ex.Message, "好");
		}
	}

	private async System.Threading.Tasks.Task ImportAsync()
	{
		string msg = await XyDirs.ImportFanAsync();
		Refresh();
		await DisplayAlert("导入方案", msg, "好");
	}

	private async System.Threading.Tasks.Task RefreshAsync()
	{
		await System.Threading.Tasks.Task.Yield();
		Refresh();
	}

	private string BaseDir
	{
		get
		{
			try
			{
				XyDirs.Ensure();
				return XyDirs.Root;
			}
			catch
			{
				return "";
			}
		}
	}

	private void GoUp()
	{
		if (string.IsNullOrEmpty(_rel)) return;
		int i = _rel.LastIndexOf(System.IO.Path.DirectorySeparatorChar);
		_rel = i > 0 ? _rel.Substring(0, i) : "";
		Refresh();
	}

	private void Refresh()
	{
		_list.Children.Clear();
		string baseDir = BaseDir;
		string dir = string.IsNullOrEmpty(_rel) ? baseDir : System.IO.Path.Combine(baseDir, _rel);

		_crumb.Text = "XY" + (string.IsNullOrEmpty(_rel) ? "" : " / " + _rel.Replace(System.IO.Path.DirectorySeparatorChar, '/').Replace("/", " / "));

		if (!Directory.Exists(dir))
		{
			_list.Children.Add(new Label { Text = "目录不存在。", FontSize = 12, TextColor = SubColor, Margin = new Thickness(16) });
			return;
		}

		string[] dirs;
		string[] files;
		try
		{
			dirs = Directory.GetDirectories(dir);
			files = Directory.GetFiles(dir);
		}
		catch (Exception ex)
		{
			_list.Children.Add(new Label { Text = "读取失败：" + ex.Message, FontSize = 12, TextColor = SubColor, Margin = new Thickness(16) });
			return;
		}

		Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
		Array.Sort(files, StringComparer.OrdinalIgnoreCase);

		foreach (string d in dirs)
		{
			string name = System.IO.Path.GetFileName(d);
			string rel = string.IsNullOrEmpty(_rel) ? name : System.IO.Path.Combine(_rel, name);
			_list.Children.Add(Row("📁", name, "", delegate { _rel = rel; Refresh(); }));
		}
		foreach (string f in files)
		{
			FileInfo fi = new FileInfo(f);
			string size = fi.Length >= 1024 ? (fi.Length / 1024.0).ToString("0.0") + " KB" : fi.Length + " B";
			string file = f;
			Action tap = null;
			if (_picking)
			{
				string nf = file;
				if (MatchFilter(nf))
				{
					tap = delegate { Complete(nf); };
				}
				else
				{
					string hint = _filter.Length > 0 ? ("这里只收 " + _filter.Replace("|", " ") + " 文件") : "这个文件不能导入";
					tap = delegate { _ = DisplayAlert(System.IO.Path.GetFileName(nf), hint, "好"); };
				}
			}
			else if (file.EndsWith(".fan", StringComparison.OrdinalIgnoreCase))
			{
				tap = delegate { _ = OpenPlanAsync(file); };
			}
			else
			{
				string nf = file;
				tap = delegate
				{
					_ = DisplayAlert(System.IO.Path.GetFileName(nf),
						"类型：非方案文件\n大小：" + size + "\n路径：" + nf
						+ "\n\n这类文件请在 Filza 里编辑（点顶部「Filza」会复制本目录并打开）。", "好");
				};
			}
			_list.Children.Add(Row("📄", System.IO.Path.GetFileName(f), size, tap));
		}

		if (dirs.Length == 0 && files.Length == 0)
		{
			_list.Children.Add(new Label { Text = "这个目录是空的。", FontSize = 12, TextColor = SubColor, Margin = new Thickness(16) });
		}
	}

	/// <summary>
	/// App 内文件选择器：推一页本页面的「选择模式」，用户点中文件就返回它的绝对路径；
	/// 取消/返回返回空串。各窗口的「📥导入」都走这里，不再弹 iOS 文件选择器。
	/// </summary>
	public static async System.Threading.Tasks.Task<string> PickAsync(Page host, string title, string filter)
	{
		if (host == null) return "";
		System.Threading.Tasks.TaskCompletionSource<string> tcs = new System.Threading.Tasks.TaskCompletionSource<string>();
		FilesPage page = new FilesPage(true, tcs, filter, false);
		try
		{
			INavigation nav = host.Navigation;
			if (nav != null)
			{
				await nav.PushAsync(page);
			}
			else
			{
				await host.Navigation.PushModalAsync(new NavigationPage(page), false);
			}
		}
		catch
		{
			return "";
		}
		return await tcs.Task;
	}

	/// <summary>扩展名过滤：filter 形如 ".txt|.xyk"，空表示全收。</summary>
	private bool MatchFilter(string path)
	{
		if (_filter.Length == 0) return true;
		foreach (string ext in _filter.Split('|'))
		{
			string e = ext.Trim();
			if (e.Length == 0) continue;
			if (!e.StartsWith(".", StringComparison.Ordinal)) e = "." + e;
			if (path.EndsWith(e, StringComparison.OrdinalIgnoreCase)) return true;
		}
		return false;
	}

	private void Complete(string path)
	{
		_ = CompleteAsync(path);
	}

	/// <summary>先退出选择页，再把结果交回调用方：否则调用方会在转场动画里弹提示框。</summary>
	private async System.Threading.Tasks.Task CompleteAsync(string path)
	{
		try { await Navigation.PopAsync(); } catch { }
		try { _pick?.TrySetResult(path ?? ""); } catch { }
	}

	private async System.Threading.Tasks.Task CancelAsync()
	{
		try { await Navigation.PopAsync(); } catch { }
		try { _pick?.TrySetResult(""); } catch { }
	}

	/// <summary>选一个目录（给方案的路径参数用）：返回绝对路径，取消返回空串。</summary>
	public static async System.Threading.Tasks.Task<string> PickFolderAsync(Page host, string title)
	{
		if (host == null) return "";
		System.Threading.Tasks.TaskCompletionSource<string> tcs = new System.Threading.Tasks.TaskCompletionSource<string>();
		FilesPage page = new FilesPage(true, tcs, "", true);
		try
		{
			INavigation nav = host.Navigation;
			if (nav != null) await nav.PushAsync(page);
			else await host.Navigation.PushModalAsync(new NavigationPage(page), false);
		}
		catch
		{
			return "";
		}
		return await tcs.Task;
	}

	/// <summary>当前所在目录的绝对路径。</summary>
	private string CurrentDir()
	{
		string baseDir = BaseDir;
		return string.IsNullOrEmpty(_rel) ? baseDir : System.IO.Path.Combine(baseDir, _rel);
	}

	/// <summary>点 .fan：跳到「方案设计/运算」并载入这个方案。</summary>
	private async System.Threading.Tasks.Task OpenPlanAsync(string path)
	{
		try
		{
			// 复用「方案设计」窗口的同一个页面实例（和顶部下拉共享同一份状态，不新建页面）
			await QFApp.Pages.WindowNav.OpenPlanFileAsync(this, path);
		}
		catch (Exception ex)
		{
			await DisplayAlert("打不开方案", ex.Message, "好");
		}
	}

	/// <summary>用 Filza 打开本 App 的 XY 目录（路径先复制到剪贴板，打不开还能粘贴）。</summary>
	private async System.Threading.Tasks.Task OpenFilzaAsync()
	{
		string dir = "";
		try { XyDirs.Ensure(); dir = XyDirs.Root; } catch { }
		try { await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.SetTextAsync(dir); } catch { }
		bool ok = false;
		try
		{
			if (!string.IsNullOrEmpty(dir))
			{
				await Microsoft.Maui.ApplicationModel.Launcher.Default.OpenAsync(new Uri("filza://" + dir));
				ok = true;
			}
		}
		catch
		{
		}
		if (!ok)
		{
			try
			{
				await Microsoft.Maui.ApplicationModel.Launcher.Default.OpenAsync(new Uri("filza://"));
				ok = true;
			}
			catch
			{
			}
		}
		if (!ok) await DisplayAlert("打不开 Filza", "路径已复制：" + dir + "\n到 Filza 里粘贴即可。", "好");
	}

	private View Row(string icon, string name, string size, Action onTap)
	{
		Grid row = new Grid
		{
			Padding = new Thickness(14, 10),
			BackgroundColor = Colors.White,
			ColumnDefinitions =
			{
				new ColumnDefinition { Width = 34 },
				new ColumnDefinition { Width = GridLength.Star }
			}
		};
		row.Add(new Label { Text = icon, FontSize = 17, TextColor = Color.FromArgb("#7C93A8"), VerticalOptions = LayoutOptions.Center }, 0, 0);
		VerticalStackLayout v = new VerticalStackLayout { Spacing = 2 };
		v.Children.Add(new Label { Text = name, FontSize = 13, TextColor = TitleColor, LineBreakMode = LineBreakMode.TailTruncation });
		if (!string.IsNullOrEmpty(size)) v.Children.Add(new Label { Text = size, FontSize = 10, TextColor = SubColor });
		row.Add(v, 1, 0);

		if (onTap != null)
		{
			TapGestureRecognizer tap = new TapGestureRecognizer();
			tap.Tapped += delegate { onTap(); };
			row.GestureRecognizers.Add(tap);
		}
		VerticalStackLayout wrap = new VerticalStackLayout { Spacing = 1 };
		wrap.Children.Add(row);
		wrap.Children.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#EEF2F6") });
		return wrap;
	}
}
