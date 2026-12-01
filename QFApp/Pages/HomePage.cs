using System;
using System.Collections.Generic;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

public class HomePage : ContentPage
{
	private readonly VerticalStackLayout _drawSlots = new VerticalStackLayout { Spacing = 0 };
	private readonly Label _drawTitle = new Label
	{
		Text = "正在加载开奖数据…",
		FontSize = Theme.FontSub,
		TextColor = Theme.SubText
	};

	public HomePage()
	{
		Title = Theme.AppTitle;
		BackgroundColor = Theme.PageBackground;

		VerticalStackLayout root = new VerticalStackLayout
		{
			Spacing = 0,
			Padding = new Thickness(0, 8, 0, 28)
		};

		root.Children.Add(Header());
		root.Children.Add(DrawCard());

		// 计算
		root.Children.Add(Section("计算"));
		root.Children.Add(Row("🧮", "本地计算", "属性 → 公式池 → 分组 → 结果综合", delegate
		{
			_ = Navigation.PushAsync(new LocalCalcPage());
		}));
		root.Children.Add(Row("🔍", "公式查询", "窗口1 · X 期内命中 Y 期 / 级别挑选", delegate { Open("query"); }));
		root.Children.Add(Row("📋", "公式验证", "窗口2 · 命中 / 连中 / 批量验证", delegate { Open("verify"); }));
		root.Children.Add(Row("📚", "批量计算", "窗口3 · 16 功能批量 / 分公式", delegate { Open("batch"); }));
		root.Children.Add(Row("📊", "号码统计", "窗口4 · 属性号码统计分析", delegate { Open("stats"); }));
		root.Children.Add(Row("🧩", "结果综合", "窗口5 · 多窗口结果综合提取", delegate { Open("synth"); }));
		root.Children.Add(Row("📅", "分组功能", "窗口6 · 公式分组 / 同位提取", delegate { Open("group"); }));

		// 方案与公式
		root.Children.Add(Section("方案与公式"));
		root.Children.Add(Row("📐", "方案设计", "窗口7 · 多步方案设计与步骤翻译", delegate
		{
			_ = Navigation.PushAsync(new FolderPage("方案组", "方案组"));
		}));
		root.Children.Add(Row("🎲", "随机公式", "窗口8 · 随机生成公式库", delegate { Open("random"); }));
		root.Children.Add(Row("🛠", "方案运算", "窗口7 · 按 .fan 逐步执行 / 目录连算", delegate { Open("fangan"); }));
		root.Children.Add(Row("📜", "Lua 脚本", "窗口9 · 编写运行 Lua 脚本", delegate { NotReady("Lua 脚本"); }, "即将开放"));

		// 数据与设置
		root.Children.Add(Section("数据与设置"));
		root.Children.Add(Row("🎱", "开奖数据", "香港 / 新澳门 历史开奖（只读）", delegate
		{
			_ = Navigation.PushAsync(new ListPage("开奖数据", HpgData.GroupRecord));
		}));
		root.Children.Add(Row("⚙️", "自定义属性", "大年初一变肖 · 属性库 368 条", delegate
		{
			_ = Navigation.PushAsync(new XyAttrPage(0));
		}));
		root.Children.Add(Row("📏", "自定义参数", "参数库 108 条 · 一X~六X / 特X", delegate
		{
			_ = Navigation.PushAsync(new XyAttrPage(1));
		}));
		root.Children.Add(Row("🎨", "主题外观", "配色 / 字号 / 显示密度", delegate { NotReady("主题外观"); }, "即将开放"));

		Content = new ScrollView { Content = root };

		_ = RefreshDrawsAsync();
		_ = XyDirs.EnsureAsync();   // 首次运行把包内 .fan 方案导入 Xy\方案组
	}

	// ---------- 顶部：品牌 ----------
	private View Header()
	{
		Grid g = new Grid
		{
			ColumnDefinitions =
			{
				new ColumnDefinition { Width = 56 },
				new ColumnDefinition { Width = GridLength.Star }
			},
			Padding = new Thickness(Theme.PagePadding, 6, Theme.PagePadding, 14)
		};

		Border logoBox = new Border
		{
			BackgroundColor = Theme.CardBackground,
			Stroke = Theme.PrimaryLine,
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 14 },
			WidthRequest = 48,
			HeightRequest = 48,
			VerticalOptions = LayoutOptions.Center
		};
		logoBox.Content = new Image
		{
			Source = "logo.png",
			Aspect = Aspect.AspectFit,
			Margin = new Thickness(4)
		};

		VerticalStackLayout txt = new VerticalStackLayout { Spacing = 3, VerticalOptions = LayoutOptions.Center };
		txt.Children.Add(new Label
		{
			Text = Theme.AppTitle,
			FontSize = Theme.FontHero,
			FontAttributes = FontAttributes.Bold,
			TextColor = Theme.TitleText
		});
		txt.Children.Add(new Label
		{
			Text = Theme.AppSlogan + "  ·  " + Theme.BuildStamp,
			FontSize = Theme.FontSub,
			TextColor = Theme.SubText
		});

		g.Add(logoBox, 0, 0);
		g.Add(txt, 1, 0);
		return g;
	}

	// ---------- 顶部：最新开奖 ----------
	private View DrawCard()
	{
		Border card = new Border
		{
			BackgroundColor = Theme.Primary,
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = Theme.RadiusCard },
			Margin = new Thickness(Theme.PagePadding, 0, Theme.PagePadding, 4),
			Padding = new Thickness(14, 12)
		};

		VerticalStackLayout col = new VerticalStackLayout { Spacing = 8 };
		_drawTitle.TextColor = Color.FromArgb("#CFE7DE");
		col.Children.Add(_drawTitle);
		col.Children.Add(_drawSlots);
		card.Content = col;
		return card;
	}

	private async System.Threading.Tasks.Task RefreshDrawsAsync()
	{
		try
		{
			await DrawStore.LoadAsync(false);
			FillDraws();
		}
		catch (Exception)
		{
			_drawTitle.Text = "开奖数据未就绪";
			_drawSlots.Children.Clear();
		}
	}

	private void FillDraws()
	{
		List<Draw> rows = DrawStore.Rows;
		if (rows == null || rows.Count == 0)
		{
			_drawTitle.Text = "暂无开奖数据";
			_drawSlots.Children.Clear();
			return;
		}

		Draw latest = rows[rows.Count - 1];
		_drawTitle.Text = string.Format("{0} · 第 {1} 期 · 总分 {2}", latest.Label, latest.Period, latest.Total);

		HorizontalStackLayout balls = new HorizontalStackLayout { Spacing = 6 };
		for (int i = 0; i < 7; i++)
		{
			balls.Children.Add(Ball(latest.Balls[i], i == 6));
		}
		_drawSlots.Children.Clear();
		_drawSlots.Children.Add(balls);
	}

	private View Ball(int n, bool special)
	{
		Border b = new Border
		{
			BackgroundColor = special ? Theme.Gold : BallColor(n),
			Stroke = special ? Color.FromArgb("#F6E6B4") : Color.FromArgb("#FFFFFF"),
			StrokeThickness = 2,
			StrokeShape = new RoundRectangle { CornerRadius = 18 },
			WidthRequest = 34,
			HeightRequest = 34,
			VerticalOptions = LayoutOptions.Center
		};
		b.Content = new Label
		{
			Text = n.ToString("00"),
			FontSize = 13,
			FontAttributes = FontAttributes.Bold,
			TextColor = Colors.White,
			HorizontalOptions = LayoutOptions.Center,
			VerticalOptions = LayoutOptions.Center
		};
		return b;
	}

	private static Color BallColor(int n)
	{
		switch (MxyEngine.Wave(n))
		{
			case 0: return Theme.BallRed;
			case 1: return Theme.BallBlue;
			default: return Theme.BallGreen;
		}
	}

	// ---------- 通用 ----------
	private View Section(string text)
	{
		return new Label
		{
			Text = text,
			FontSize = Theme.FontSub,
			FontAttributes = FontAttributes.Bold,
			TextColor = Theme.SubText,
			Margin = new Thickness(Theme.PagePadding + 4, 14, 0, 2)
		};
	}

	private void Open(string mode)
	{
		_ = Navigation.PushAsync(new WorkbenchPage(mode));
	}

	private async void NotReady(string name)
	{
		await DisplayAlert(name, "这个功能还在做，先按已有模块用。", "好");
	}

	private View Row(string icon, string title, string desc, Action onTap, string chip = null)
	{
		Border box = new Border
		{
			BackgroundColor = Theme.CardBackground,
			Stroke = Theme.CardStroke,
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = Theme.RadiusCard },
			Margin = new Thickness(Theme.PagePadding, 4),
			Padding = new Thickness(14, 13)
		};

		Grid g = new Grid
		{
			ColumnDefinitions =
			{
				new ColumnDefinition { Width = 44 },
				new ColumnDefinition { Width = GridLength.Star },
				new ColumnDefinition { Width = GridLength.Auto }
			}
		};

		Border iconBox = new Border
		{
			BackgroundColor = Theme.PrimarySoft,
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = Theme.RadiusIcon },
			WidthRequest = 38,
			HeightRequest = 38,
			VerticalOptions = LayoutOptions.Center
		};
		iconBox.Content = new Label
		{
			Text = icon,
			FontSize = 20,
			HorizontalOptions = LayoutOptions.Center,
			VerticalOptions = LayoutOptions.Center
		};

		VerticalStackLayout txt = new VerticalStackLayout { Spacing = 3, VerticalOptions = LayoutOptions.Center };
		txt.Children.Add(new Label { Text = title, FontSize = Theme.FontTitle, TextColor = Theme.TitleText });
		txt.Children.Add(new Label { Text = desc, FontSize = Theme.FontSub, TextColor = Theme.SubText });

		g.Add(iconBox, 0, 0);
		g.Add(txt, 1, 0);
		g.Add(chip == null ? (View)Arrow() : Chip(chip), 2, 0);

		TapGestureRecognizer tap = new TapGestureRecognizer();
		tap.Tapped += delegate { onTap(); };
		g.GestureRecognizers.Add(tap);
		box.Content = g;
		return box;
	}

	private View Arrow()
	{
		return new Label
		{
			Text = "›",
			FontSize = 22,
			TextColor = Theme.MutedText,
			VerticalOptions = LayoutOptions.Center,
			HorizontalOptions = LayoutOptions.End
		};
	}

	private View Chip(string text)
	{
		Border b = new Border
		{
			BackgroundColor = Theme.GoldSoft,
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = Theme.RadiusChip },
			Padding = new Thickness(7, 3),
			VerticalOptions = LayoutOptions.Center
		};
		b.Content = new Label
		{
			Text = text,
			FontSize = 11,
			TextColor = Theme.Gold
		};
		return b;
	}
}
