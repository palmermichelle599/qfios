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
				Text = "三肖统计历史（★ = 已开出的特肖）",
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

			string title = "第" + (string.IsNullOrEmpty(e.Qi) ? "?" : e.Qi) + "期";
			if (sx.Length > 0) title += "　开奖特肖：" + sx + " ★";
			else title += "　（还没开奖 / 开奖库里没有这一期）";
			v.Children.Add(new Label
			{
				Text = title,
				FontSize = 13,
				FontAttributes = FontAttributes.Bold,
				TextColor = sx.Length > 0 ? Hit : TitleColor
			});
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
	}
}
