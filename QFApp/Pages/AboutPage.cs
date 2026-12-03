using System;
using System.IO;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

/// <summary>关于 —— 版本、数据源、方案目录、统计口径说明。</summary>
public class AboutPage : ContentPage
{
	private static readonly Color TitleColor = Color.FromArgb("#1F2A36");
	private static readonly Color SubColor = Color.FromArgb("#8A97A5");

	public AboutPage()
	{
		Title = "关于";
		BackgroundColor = Theme.PageBackground;

		VerticalStackLayout root = new VerticalStackLayout { Spacing = 12, Padding = new Thickness(16, 16, 16, 28) };

		root.Children.Add(new Label { Text = Theme.AppTitle, FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = TitleColor });
		root.Children.Add(new Label { Text = "版本 " + Theme.BuildStamp, FontSize = 12, TextColor = SubColor });

		root.Children.Add(Card("数据源", "新澳门：wuweicb9.com 实时接口（CBAM1DHK1）\n香港彩：wuweicb9.com 实时接口（CBHK1）\n当前模式：" + AppMode.Text + "（首页可切换在线/离线；离线只用本地缓存和包内数据）"));

		string planDir = "";
		try
		{
			XyDirs.Ensure();
			planDir = XyDirs.PlanDir;
		}
		catch
		{
		}
		root.Children.Add(Card("方案目录", planDir + "\n首次运行会把包内 328 个 .fan 方案导入该目录。"));

		// 越狱/Filza：直接把沙盒目录露出来，方便用 Filza 拖文件
		string dataDir = "";
		try { dataDir = Microsoft.Maui.Storage.FileSystem.AppDataDirectory; } catch { }
		string xyDir = "";
		try { xyDir = XyDirs.Root; } catch { }
		Border fileCard = Card("文件目录（Filza / 文件 App 可见）",
			"App 数据目录：\n" + dataDir + "\n\nXY 目录（方案组/公式库/分公式）：\n" + xyDir);
		Button copyBtn = new Button { Text = "复制路径", FontSize = 12, HeightRequest = 34, CornerRadius = 8, BackgroundColor = Color.FromArgb("#EEF4FF"), TextColor = Color.FromArgb("#1E4FD8") };
		copyBtn.Clicked += async delegate
		{
			try
			{
				await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.SetTextAsync(xyDir);
				await DisplayAlert("已复制", xyDir, "好");
			}
			catch (Exception ex) { await DisplayAlert("复制失败", ex.Message, "好"); }
		};
		Button filzaBtn = new Button { Text = "用 Filza 打开", FontSize = 12, HeightRequest = 34, CornerRadius = 8, BackgroundColor = Color.FromArgb("#2F6BFF"), TextColor = Colors.White };
		filzaBtn.Clicked += async delegate
		{
			try
			{
				await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.SetTextAsync(xyDir);
			}
			catch
			{
			}
			// Filza 认 filza://<绝对路径>；先试直接定位到 XY 目录，不行再退回 Filza 首页
			bool opened = false;
			try
			{
				if (!string.IsNullOrEmpty(xyDir))
				{
					await Microsoft.Maui.ApplicationModel.Launcher.Default.OpenAsync(new Uri("filza://" + xyDir));
					opened = true;
				}
			}
			catch
			{
			}
			if (!opened)
			{
				try
				{
					await Microsoft.Maui.ApplicationModel.Launcher.Default.OpenAsync(new Uri("filza://"));
					opened = true;
				}
				catch
				{
				}
			}
			if (!opened) await DisplayAlert("打不开 Filza", "路径已复制：" + xyDir + "\n到 Filza 里粘贴即可。", "好");
		};
		HorizontalStackLayout fileBtns = new HorizontalStackLayout { Spacing = 8, Children = { copyBtn, filzaBtn } };
		Button backBtn = new Button { Text = "复制回跳链接", FontSize = 12, HeightRequest = 34, CornerRadius = 8, BackgroundColor = Color.FromArgb("#EEF2F6"), TextColor = Color.FromArgb("#1F2A36") };
		backBtn.Clicked += async delegate
		{
			try
			{
				await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.SetTextAsync("xiaobo://");
				await DisplayAlert("已复制", "在 Filza/浏览器里打开 xiaobo:// 就能跳回本 App；也可做成快捷指令/书签。", "好");
			}
			catch
			{
			}
		};
		fileBtns.Children.Add(backBtn);
		((VerticalStackLayout)fileCard.Content).Children.Add(fileBtns);
		root.Children.Add(fileCard);

		root.Children.Add(Card("统计口径", "生肖＝号码相对位（(n-1)%12+1），永不随年份变；\n肖位按「今年」推算；五行按甲子偏移逐年轮换；波色固定。\n2026 马 = 01/13/25/37/49。"));

		root.Children.Add(Card("功能", "窗口1–9 全部功能已移植：公式查询/验证/批量/统计/综合/分组/方案/随机/脚本，\n共 74 个原版功能（注册名 98 个）。"));

		Content = new ScrollView { Content = root };
	}

	private static Border Card(string title, string body)
	{
		Border b = new Border
		{
			BackgroundColor = Colors.White,
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Padding = new Thickness(14, 12)
		};
		VerticalStackLayout v = new VerticalStackLayout { Spacing = 6 };
		v.Children.Add(new Label { Text = title, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = TitleColor });
		v.Children.Add(new Label { Text = body, FontSize = 12, TextColor = SubColor, LineBreakMode = LineBreakMode.WordWrap });
		b.Content = v;
		return b;
	}
}
