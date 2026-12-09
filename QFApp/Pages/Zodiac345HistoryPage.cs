using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages
{
	/// <summary>
	/// 三肖/四肖/五肖的「历史统计 + 开奖对照」：把每期存下来的统计列出来，
	/// 开奖后自动把特肖那几处标 ★，一眼看出当时排的肖中没中。
	/// </summary>
	public class Zodiac345HistoryPage : ContentPage
	{
		private static readonly Color PageColor = Color.FromArgb("#F5F6F8");
		private static readonly Color TitleColor = Color.FromArgb("#1F2A36");
		private static readonly Color SubColor = Color.FromArgb("#8A97A5");
		private static readonly Color Hit = Color.FromArgb("#E53935");

		public Zodiac345HistoryPage()
		{
			Title = "三肖统计历史";
			BackgroundColor = PageColor;
			Build();
		}

		private bool _refreshed;

		/// <summary>进页面时先联网更新开奖数据（21:36 之后开奖的期号也能取到），然后再重绘一次。</summary>
		protected override async void OnAppearing()
		{
			base.OnAppearing();
			if (_refreshed) return;
			_refreshed = true;
			try
			{
				await DrawRepo.UpdateAsync();
				await DrawStore.LoadAsync(true);
				Build();
				StartAutoStar();
			}
			catch
			{
			}
		}

		/// <summary>
		/// 21:36 以后开奖的期号要自动补上 ★：每分钟拉一次数据，
		/// 只要有哪一期还没拿到开奖号就一直重试（最多 3 小时），拿到就重绘。
		/// </summary>
		private void StartAutoStar()
		{
			try
			{
				if (_starTimer != null) { _starTimer.Stop(); _starTimer = null; }
				_starTimer = Dispatcher.CreateTimer();
				_starTimer.Interval = TimeSpan.FromSeconds(60);
				_starTimer.Tick += async delegate
				{
					try
					{
						int sh = 21, sm = 36;
						try { if (DrawRepo.Cur != null) { sh = DrawRepo.Cur.StarHour; sm = DrawRepo.Cur.StarMinute; } } catch { }
						if (DateTime.Now.Hour * 60 + DateTime.Now.Minute < sh * 60 + sm) return;   // 各彩种开奖时间之后才补星

						bool changed = await DrawRepo.UpdateAsync();
						await DrawStore.LoadAsync(true);
						if (changed) Build();
					}
					catch
					{
					}
				};
				_starTimer.Start();
			}
			catch
			{
			}
		}

		private Microsoft.Maui.Dispatching.IDispatcherTimer _starTimer;

		protected override void OnDisappearing()
		{
			base.OnDisappearing();
			try
			{
				if (_starTimer != null) { _starTimer.Stop(); _starTimer = null; }
			}
			catch
			{
			}
		}

		private void Build()
		{

			VerticalStackLayout root = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(12, 8, 12, 20) };

			Grid head = new Grid { ColumnSpacing = 8 };
			head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
			head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
			Button back = new Button
			{
				Text = "← 返回",
				FontSize = 13,
				HeightRequest = 32,
				Padding = new Thickness(10, 0),
				CornerRadius = 8,
				BackgroundColor = Color.FromArgb("#EEF2F6"),
				TextColor = TitleColor
			};
			back.Clicked += async delegate
			{
				try { await Navigation.PopAsync(); }
				catch
				{
					try { await Navigation.PopModalAsync(); } catch { }
				}
			};
			head.Add(back, 0, 0);
			head.Add(new Label
			{
				Text = "三肖统计历史（行内 ★ = 已开出的特肖；右侧 ★ = 收藏）",
				FontSize = 15,
				FontAttributes = FontAttributes.Bold,
				TextColor = TitleColor,
				VerticalOptions = LayoutOptions.Center
			}, 1, 0);
			root.Children.Add(head);

			List<Zodiac345Store.Entry> list = Zodiac345Store.List();

			// 按存档顺序从新到旧；收藏（★）的整组排到最前面，组内顺序不变
			List<Zodiac345Store.Entry> newestFirst = new List<Zodiac345Store.Entry>();
			for (int i = list.Count - 1; i >= 0; i--) newestFirst.Add(list[i]);
			List<Zodiac345Store.Entry> shown = new List<Zodiac345Store.Entry>();
			int starred = 0;
			foreach (Zodiac345Store.Entry e in newestFirst)
			{
				if (!HistoryStars.Has(IdOf(e))) continue;
				shown.Add(e);
				starred++;
			}
			foreach (Zodiac345Store.Entry e in newestFirst)
			{
				if (HistoryStars.Has(IdOf(e))) continue;
				shown.Add(e);
			}

			Label hint = new Label
			{
				Text = list.Count == 0
					? "还没有保存过统计。回到「三肖统计」跑一次，结果会自动存下来。"
					: "共 " + list.Count + " 期存档（★ 收藏 " + starred + " 期，排在最前）　目录：XY\\三肖统计",
				FontSize = 11,
				TextColor = SubColor
			};
			root.Children.Add(hint);

			// 从最新往旧列
			foreach (Zodiac345Store.Entry e in shown)
				root.Children.Add(BuildCard(e));

			Content = new ScrollView { Content = root };
		}

		private View BuildCard(Zodiac345Store.Entry e)
		{
			Border card = new Border
			{
				BackgroundColor = Colors.White,
				Stroke = Color.FromArgb("#E8ECF1"),
				StrokeThickness = 1,
				StrokeShape = new RoundRectangle { CornerRadius = 12 },
				Padding = new Thickness(10, 8)
			};
			VerticalStackLayout v = new VerticalStackLayout { Spacing = 6 };

			int period;
			int.TryParse((e.Qi ?? "").Trim(), out period);
			string sx = period > 0 ? Zodiac345Store.SpecialZodiac(period) : "";

			string title = "第" + (string.IsNullOrEmpty(e.Qi) ? "?" : e.Qi) + "期";
			if (sx.Length > 0) title += "　开奖特肖：" + sx + " ★";
			else title += "　（还没开奖 / 开奖库里没有这一期）";

			// 头行：标题 + 右侧收藏星（★ 已收藏 / ☆ 未收藏）
			Grid top = new Grid { ColumnSpacing = 8 };
			top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
			top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
			top.Add(new Label
			{
				Text = title,
				FontSize = 13,
				FontAttributes = FontAttributes.Bold,
				TextColor = sx.Length > 0 ? Hit : TitleColor,
				VerticalOptions = LayoutOptions.Center
			}, 0, 0);
			top.Add(StarButton(e), 1, 0);
			v.Children.Add(top);
			v.Children.Add(new Label { Text = "保存于 " + e.SavedAt, FontSize = 10, TextColor = SubColor });

			// 逐行显示，命中的肖后面加 ★
			foreach (string raw in (e.Text ?? "").Replace("\r", "").Split('\n'))
			{
				string line = raw.TrimEnd();
				if (line.Length == 0) continue;
				string marked = sx.Length == 0 ? line : Mark(line, sx);
				v.Children.Add(new Label { Text = marked, FontSize = 11, TextColor = TitleColor });
			}

			card.Content = v;
			return card;
		}

		/// <summary>把行里出现的特肖后面补 ★（只补一次，避免重复。）。</summary>
		private static string Mark(string line, string sx)
		{
			try
			{
				StringBuilder sb = new StringBuilder();
				bool any = false;
				foreach (char c in line)
				{
					sb.Append(c);
					if (!any && c.ToString() == sx)
					{
						sb.Append('★');
						any = true;
					}
				}
				return sb.ToString();
			}
			catch
			{
				return line;
			}
		}

		/// <summary>右侧的收藏星：★ 已收藏 / ☆ 未收藏，点一下切换并存起来。</summary>
		private View StarButton(Zodiac345Store.Entry e)
		{
			string id = IdOf(e);
			bool on = HistoryStars.Has(id);
			Button b = new Button
			{
				Text = on ? "★" : "☆",
				FontSize = 18,
				WidthRequest = 40,
				HeightRequest = 32,
				Padding = new Thickness(0),
				CornerRadius = 8,
				BackgroundColor = on ? Theme.GoldSoft : Color.FromArgb("#EEF2F6"),
				TextColor = on ? Theme.Gold : SubColor
			};
			b.Clicked += delegate
			{
				bool now = HistoryStars.Toggle(id);
				b.Text = now ? "★" : "☆";
				b.TextColor = now ? Theme.Gold : SubColor;
				b.BackgroundColor = now ? Theme.GoldSoft : Color.FromArgb("#EEF2F6");
				// ★ 的整组排最前：稍等一拍再重绘，避免在点击事件里直接换掉控件树
				Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(20), delegate
				{
					try { Build(); } catch { }
				});
			};
			return b;
		}

		/// <summary>一条存档的稳定标识：用存档文件名（同一期重存也是同一个文件）。</summary>
		private static string IdOf(Zodiac345Store.Entry e)
		{
			try
			{
				if (e != null && !string.IsNullOrEmpty(e.Path)) return System.IO.Path.GetFileName(e.Path);
			}
			catch
			{
			}
			return e == null ? "" : (e.Qi ?? "") + "@" + (e.SavedAt ?? "");
		}
	}

	/// <summary>
	/// 历史记录的「收藏星」：只存存档文件名（｜分隔），放在 Preferences 里。
	/// 不碰存档文件本身 —— 那是三肖统计的业务数据，加星不改记录内容。
	/// </summary>
	internal static class HistoryStars
	{
		private const string PrefKey = "zodiac345_history_stars";

		private static HashSet<string> Load()
		{
			HashSet<string> set = new HashSet<string>();
			try
			{
				string raw = Microsoft.Maui.Storage.Preferences.Get(PrefKey, "");
				foreach (string s in (raw ?? "").Split('|'))
				{
					if (s.Length > 0) set.Add(s);
				}
			}
			catch
			{
			}
			return set;
		}

		private static void Store(HashSet<string> set)
		{
			try
			{
				Microsoft.Maui.Storage.Preferences.Set(PrefKey, string.Join("|", set));
			}
			catch
			{
			}
		}

		public static bool Has(string id)
		{
			if (string.IsNullOrEmpty(id)) return false;
			return Load().Contains(id);
		}

		/// <summary>切换收藏状态，返回切换后的状态。</summary>
		public static bool Toggle(string id)
		{
			if (string.IsNullOrEmpty(id)) return false;
			HashSet<string> set = Load();
			bool on;
			if (set.Contains(id)) { set.Remove(id); on = false; }
			else { set.Add(id); on = true; }
			Store(set);
			return on;
		}
	}
}

