using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages
{
	/// <summary>
	/// 三肖/四肖/五肖的「历史统计 + 开奖对照」：把每期存下来的统计列出来。
	/// 开奖后按逍遥的排版，把本期开出的肖前面直接标 ★：
	///   〖1次〗:★龙,蛇,猴,鸡,狗,猪,(6码)
	///   〖2次〗:★兔,龙,猴,猪,(4码)
	/// 次数顺序、条目顺序、码数都不改；没开奖的期次只排版不标星。
	/// </summary>
	public class Zodiac345HistoryPage : ContentPage
	{
		private static readonly Color PageColor = Color.FromArgb("#F5F6F8");
		private static readonly Color TitleColor = Color.FromArgb("#1F2A36");
		private static readonly Color SubColor = Color.FromArgb("#8A97A5");
		private static readonly Color Hit = Color.FromArgb("#E53935");
		private static readonly string[] Zodiacs = { "鼠", "牛", "虎", "兔", "龙", "蛇", "马", "羊", "猴", "鸡", "狗", "猪" };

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
				Text = "三肖统计历史（★ = 本期开出的肖）",
				FontSize = 15,
				FontAttributes = FontAttributes.Bold,
				TextColor = TitleColor,
				VerticalOptions = LayoutOptions.Center
			}, 1, 0);
			root.Children.Add(head);

			List<Zodiac345Store.Entry> list = Zodiac345Store.List();
			Label hint = new Label
			{
				Text = list.Count == 0
					? "还没有保存过统计。回到「三肖统计」跑一次，结果会自动存下来。"
					: "共 " + list.Count + " 期存档，目录：XY\\三肖统计",
				FontSize = 11,
				TextColor = SubColor
			};
			root.Children.Add(hint);

			// 从最新往旧列
			for (int i = list.Count - 1; i >= 0; i--)
				root.Children.Add(BuildCard(list[i]));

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
			HashSet<string> drawn = DrawnZodiacs(period);

			string title = "第" + (string.IsNullOrEmpty(e.Qi) ? "?" : e.Qi) + "期";
			if (sx.Length > 0) title += "　开奖特肖：" + sx;
			else title += "　（还没开奖 / 开奖库里没有这一期）";
			v.Children.Add(new Label
			{
				Text = title,
				FontSize = 13,
				FontAttributes = FontAttributes.Bold,
				TextColor = sx.Length > 0 ? Hit : TitleColor
			});
			v.Children.Add(new Label { Text = "保存于 " + e.SavedAt, FontSize = 10, TextColor = SubColor });

			// 逐行显示：统计行排成逍遥版式，本期开出的肖前面加 ★
			foreach (string raw in (e.Text ?? "").Replace("\r", "").Split('\n'))
			{
				string line = raw.TrimEnd();
				if (line.Length == 0) continue;
				v.Children.Add(new Label { Text = Mark(line, drawn), FontSize = 11, TextColor = TitleColor });
			}

			card.Content = v;
			return card;
		}

		/// <summary>
		/// 一行按逍遥版式标星：
		///   存档里的「1次：鼠、牛、虎（3）」→「〖1次〗:★鼠,牛,虎,(3码)」
		/// 次数、条目顺序、码数照原样；★ 只加在本期开奖开出的肖前面，紧贴该肖、不空格。
		/// 不是统计行（期号 / 人数 / 校验那些）就只在出现开出的肖时补 ★，其余一个字不动。
		/// </summary>
		private static string Mark(string line, HashSet<string> drawn)
		{
			try
			{
				if (line.Length == 0) return line;

				Match m = Regex.Match(line, @"^\s*〖?(\d+)次〗?\s*[：:]\s*(.*)$");
				if (m.Success)
				{
					List<string> zs = ZodiacList(m.Groups[2].Value);
					if (zs.Count > 0)
					{
						StringBuilder sb = new StringBuilder();
						sb.Append('〖').Append(m.Groups[1].Value).Append("次〗:");
						foreach (string z in zs)
						{
							if (drawn != null && drawn.Contains(z)) sb.Append('★');
							sb.Append(z).Append(',');
						}
						sb.Append('(').Append(zs.Count).Append("码)");
						return sb.ToString();
					}
				}
				return MarkInline(line, drawn);
			}
			catch
			{
				return line;
			}
		}

		/// <summary>非统计行：只把开出的肖前面补 ★（不改变别的字符）。</summary>
		private static string MarkInline(string line, HashSet<string> drawn)
		{
			try
			{
				if (drawn == null || drawn.Count == 0 || line.Length == 0) return line;
				StringBuilder sb = new StringBuilder(line.Length + 8);
				foreach (char c in line)
				{
					if (Array.IndexOf(Zodiacs, c.ToString()) >= 0 && drawn.Contains(c.ToString())) sb.Append('★');
					sb.Append(c);
				}
				return sb.ToString();
			}
			catch
			{
				return line;
			}
		}

		/// <summary>从一段文本里按出现顺序取出生肖（去重）。</summary>
		private static List<string> ZodiacList(string text)
		{
			List<string> list = new List<string>();
			try
			{
				foreach (char c in text ?? "")
				{
					string s = c.ToString();
					if (Array.IndexOf(Zodiacs, s) < 0) continue;
					if (!list.Contains(s)) list.Add(s);
				}
			}
			catch
			{
			}
			return list;
		}

		/// <summary>
		/// 该期开奖开出的生肖集合：7 个球（6 平码 + 特码）各自的肖，开出几个算几个；
		/// 开奖库里没有这一期就返回空集合（那样只排版、不标 ★）。
		/// </summary>
		private static HashSet<string> DrawnZodiacs(int period)
		{
			HashSet<string> set = new HashSet<string>();
			try
			{
				if (period <= 0) return set;
				List<Draw> rows = DrawStore.Rows;
				if (rows == null) return set;
				for (int i = rows.Count - 1; i >= 0 && i >= rows.Count - 200; i--)
				{
					Draw d = rows[i];
					if (d.Period != period) continue;
					int year = 2026;
					if (!string.IsNullOrEmpty(d.Date) && d.Date.Length >= 4) int.TryParse(d.Date.Substring(0, 4), out year);
					string[] sxs = MxyEngine.ShengXiaoNames(year);
					if (sxs.Length < 12) return set;
					int count = d.BallCount > 0 ? d.BallCount : 7;
					for (int k = 0; k < count && k < d.Balls.Length; k++)
					{
						int idx = MxyEngine.ShengXiaoOf(d.Balls[k]);
						if (idx < 1 || idx > 12) continue;
						string z = sxs[idx - 1];
						if (!string.IsNullOrEmpty(z) && z.Length == 1) set.Add(z);
					}
					break;
				}
			}
			catch
			{
			}
			return set;
		}
	}
}
