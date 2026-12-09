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

		/// <summary>
		/// 进页面：先用本地开奖库把对得上的期次标好 ★（页面立刻有内容）；
		/// 只要还有哪一期在开奖库里查不到（本地库太旧，比如只到 341），就自动联网刷新一次，
		/// 刷新后仍没有才在卡片上提示「开奖库里没有这一期」。
		/// </summary>
		protected override async void OnAppearing()
		{
			base.OnAppearing();
			try
			{
				await DrawStore.LoadAsync(true);
				Build();
				if (MissingCount() > 0)
				{
					await RefreshDrawsAsync();
					Build();
				}
				StartAutoStar();
			}
			catch
			{
			}
		}

		/// <summary>联网更新开奖数据再重新装进 DrawStore；失败也不抛，界面照样能画。</summary>
		private async System.Threading.Tasks.Task RefreshDrawsAsync()
		{
			try { await DrawRepo.UpdateAsync(); } catch { }
			try { await DrawStore.LoadAsync(true); } catch { }
		}

		/// <summary>
		/// 21:36 以后开奖的期号要自动补上 ★：每分钟拉一次数据，
		/// 只要哪一期还没拿到开奖号就继续重试，拿到就重绘。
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

						bool missing = MissingCount() > 0;
						bool changed = await DrawRepo.UpdateAsync();
						await DrawStore.LoadAsync(true);
						if (changed || missing) Build();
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
			head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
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
			// 右上角刷新开奖数据：卡片提示里说的「点右上角刷新」就是这个按钮
			Button refresh = new Button
			{
				Text = "⟳",
				FontSize = 18,
				WidthRequest = 40,
				HeightRequest = 32,
				Padding = new Thickness(0),
				CornerRadius = 8,
				BackgroundColor = Color.FromArgb("#EEF2F6"),
				TextColor = TitleColor
			};
			refresh.Clicked += async delegate
			{
				try
				{
					refresh.IsEnabled = false;
					await RefreshDrawsAsync();
					Build();
				}
				catch
				{
				}
			};
			head.Add(refresh, 2, 0);
			root.Children.Add(head);

			List<Zodiac345Store.Entry> list = Zodiac345Store.List();
			int missing = MissingCount();
			string hintText;
			if (list.Count == 0)
			{
				hintText = "还没有保存过统计。回到「三肖统计」跑一次，结果会自动存下来。";
			}
			else if (missing > 0)
			{
				hintText = "共 " + list.Count + " 期存档，目录：XY\\三肖统计　｜　开奖库里还差 " + missing + " 期（已自动刷新一次，可点右上角 ⟳ 再试）";
			}
			else
			{
				hintText = "共 " + list.Count + " 期存档，目录：XY\\三肖统计　｜　开奖库已对上全部期次";
			}
			Label hint = new Label
			{
				Text = hintText,
				FontSize = 11,
				TextColor = missing > 0 ? Hit : SubColor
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

			// 存档期号是「342期」这种写法，先取出数字；年份用存档年份，避免拿去年同号的那一期
			int period = PeriodOf(e.Qi);
			int year = SavedYear(e.SavedAt);
			string sx = period > 0 ? Zodiac345Store.SpecialZodiac(period, year) : "";
			HashSet<string> drawn = period > 0 ? Zodiac345Store.DrawnZodiacs(period, year) : new HashSet<string>();

			string title = period > 0
				? "第" + QiText(e.Qi) + "期"
				: "期号 " + (string.IsNullOrEmpty(e.Qi) ? "?" : e.Qi.Trim());
			if (sx.Length > 0) title += "　开奖特肖：" + sx;
			else if (period <= 0) title += "　（期号认不出来，没法对照开奖）";
			else title += "　开奖库里没有这一期（可点右上角刷新开奖数据）";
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
		/// 存档里的期号文本取数字：「342」「342期」「第342期」「2026/342」都取 342。
		/// 历史存档的期号写的是「342期」，直接 int.TryParse 整串会失败（期号=0 → 永远查不到开奖）。
		/// </summary>
		private static int PeriodOf(string qi)
		{
			try
			{
				if (string.IsNullOrEmpty(qi)) return 0;
				MatchCollection ms = Regex.Matches(qi, @"\d+");
				if (ms.Count == 0) return 0;
				string digits = ms[ms.Count - 1].Value;                 // 多段数字取最后一段
				if (digits.Length > 4) digits = digits.Substring(digits.Length - 3);   // 2026342 → 342
				int p;
				if (int.TryParse(digits, out p) && p > 0 && p < 1000) return p;
			}
			catch
			{
			}
			return 0;
		}

		/// <summary>期号显示：去掉「第」「期」，避免出现「第342期期」。</summary>
		private static string QiText(string qi)
		{
			try
			{
				string s = (qi ?? "").Trim().Replace(" ", "").Replace("　", "");
				if (s.StartsWith("第", StringComparison.Ordinal)) s = s.Substring(1);
				if (s.EndsWith("期", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 1);
				return s.Length == 0 ? "?" : s;
			}
			catch
			{
				return "?";
			}
		}

		/// <summary>存档年份（保存时间前 4 位）：期号每年从 001 重来，靠它区分去年同号的期。</summary>
		private static int SavedYear(string savedAt)
		{
			try
			{
				if (!string.IsNullOrEmpty(savedAt) && savedAt.Length >= 4)
				{
					int y;
					if (int.TryParse(savedAt.Substring(0, 4), out y) && y >= 2000 && y <= 3000) return y;
				}
			}
			catch
			{
			}
			return DateTime.Now.Year;
		}

		/// <summary>开奖库里还查不到的期次数量（期号认不出来的不算，因为本来就没法查）。</summary>
		private int MissingCount()
		{
			int n = 0;
			try
			{
				foreach (Zodiac345Store.Entry e in Zodiac345Store.List())
				{
					int period = PeriodOf(e.Qi);
					if (period <= 0) continue;
					if (Zodiac345Store.FindDraw(period, SavedYear(e.SavedAt)) == null) n++;
				}
			}
			catch
			{
			}
			return n;
		}
	}
}
