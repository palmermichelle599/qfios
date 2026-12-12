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
	///   〖1次〗:龙,蛇,猴,鸡,狗,猪,(6码)
	///   〖2次〗:兔,龙,猴,猪,(4码)
	/// 次数顺序、条目顺序、码数都不改；★ 只标特肖（特码那个球，最多 1 个），没开奖的期次只排版不标星。
	///
	/// 顶部有「期号，如 342」输入框 + 「抓取」按钮（+「刷新最新」）：
	/// 填哪一期就只去开奖源抓那一期（年份按存档年份，2026 的 342，不会抓到去年的 342），
	/// 抓到就写进开奖库并立刻标 ★；抓不到就在框下面红字说清原因，绝不填假数据。
	///
	/// 列表顺序按用户要求：旧的在上、最新的在最下面，进页面自动滚到最新一期。
	/// 排版按用户要求压紧：卡片内边距/字号/行距都收小，一屏至少看 1.5~2 期。
	/// </summary>
	public class Zodiac345HistoryPage : ContentPage
	{
		private static readonly Color PageColor = Color.FromArgb("#F5F6F8");
		private static readonly Color TitleColor = Color.FromArgb("#1F2A36");
		private static readonly Color SubColor = Color.FromArgb("#8A97A5");
		private static readonly Color Hit = Color.FromArgb("#E53935");
		private static readonly Color Ok = Color.FromArgb("#2E9E7E");
		private static readonly string[] Zodiacs = { "鼠", "牛", "虎", "兔", "龙", "蛇", "马", "羊", "猴", "鸡", "狗", "猪" };

		// 字号/间距集中在这里，方便一眼看出「压紧」到什么程度
		private const double FontTitle = 13;
		private const double FontBody = 12;
		private const double FontAux = 10;
		private const double FontTiny = 9;

		/// <summary>最近一次刷新的结果，例如「拉到第 341 期，还差 2 期」。</summary>
		private string _refreshMsg = "";
		/// <summary>抓单期的结果（成功=抓到哪期；失败=原因），显示在输入框下面。</summary>
		private string _fetchMsg = "";
		private bool _fetchFailed;
		/// <summary>进页面只自动刷新一次，免得每次回来都联网。</summary>
		private bool _autoRefreshed;

		/// <summary>当前这屏的滚动容器 + 要滚到的那张卡片（进页面/抓完要把它滚进视野）。</summary>
		private ScrollView _scroll;
		private View _lastCard;
		/// <summary>自动滚到底失败时的保险：干脆把最新一期放到最上面。</summary>
		private bool _newestFirst;
		/// <summary>抓完某一期后，下次重排完把这张卡片滚到眼前。</summary>
		private int _scrollToPeriod;

		// 输入框和结果标签留着，抓取后原地更新，不重建页面（免得输入框失焦、文字被清）
		private Entry _periodEntry;
		private string _periodText = "";
		private Button _fetchBtn;
		private Button _latestBtn;
		private Button _fillBtn;
		private Button _clearBtn;
		private Label _localLatestLabel;
		private Label _fetchLabel;
		private Label _hintLabel;
		private Label _refreshLabel;
		private Label _failLabel;
		private Label _basisLabel;
		private Label _staleLabel;
		private VerticalStackLayout _cardsHost;
		/// <summary>当前类型："" = 3-5肖，一肖，七尾。三个类型分目录存档、分开显示。</summary>
		private string _kind = "";
		private int _kindIndex;
		private Label _titleLabel;

		public Zodiac345HistoryPage()
		{
			Title = "肖统计历史";
			BackgroundColor = PageColor;
			Build();
		}

		/// <summary>
		/// 进页面：先用本地开奖库把对得上的期次标好 ★（页面立刻有内容）；
		/// 只要还有哪一期在开奖库里查不到，就自动刷新一次，
		/// 刷新后仍没有才在顶部把「拉到哪一期、缺哪几期、为什么失败」写清楚。
		/// </summary>
		protected override async void OnAppearing()
		{
		long __uiT = QFApp.Services.UiPerf.Begin();
			base.OnAppearing();
			try
			{
				await DrawStore.LoadAsync(true);
				Build();
				if (MissingCount() > 0 && !_autoRefreshed)
				{
					_autoRefreshed = true;
					await RefreshAllAsync(false);
					UpdateChrome();
					RebuildCards();
				}
				ScrollLatestIntoView();   // 最新一期第一眼就要在屏幕里
				StartAutoStar();
			}
			catch
			{
			}
		QFApp.Services.UiPerf.End("肖统计历史页", __uiT);
		}

		// ---------- 刷新（联网拉最新） ----------

		/// <summary>
		/// ⟳ / 刷新最新：强制联网重新拉一遍，再把本地开奖记录重读重解析，最后重新装进内存。
		/// 失败会把原因（含地址）留给 UpdateChrome() 显示，并已写进 XY\崩溃日志.txt。
		/// </summary>
		private async System.Threading.Tasks.Task RefreshAllAsync(bool manual)
		{
			bool changed = false;
			try
			{
				changed = await DrawRepo.UpdateAsync(true);
			}
			catch (Exception ex)
			{
				DrawRepo.LastFailText = "刷新开奖数据抛异常：" + ex.GetType().Name + " " + ex.Message;
			}
			try { await DrawStore.ReloadLocalAsync(); } catch { }

			int latest = LatestPeriod();
			int missing = MissingCount();
			string msg = "拉到第 " + (latest > 0 ? latest.ToString() : "?") + " 期，"
				+ (missing > 0 ? "还差 " + missing + " 期" : "已对上全部期次");
			if (changed) msg += "　·　有更新";
			msg += "　·　" + DateTime.Now.ToString("HH:mm:ss");
			_refreshMsg = msg;
		}

		/// <summary>输入期号 → 只抓那一期（成功即写库并标 ★）。</summary>
		private async System.Threading.Tasks.Task FetchEnteredPeriodAsync()
		{
			int period = ParsePeriod(_periodEntry != null ? _periodEntry.Text : _periodText);
			if (period <= 0)
			{
				ShowFetch("期号请填数字，比如 342。", true);
				return;
			}
			int year = GuessYear(period);
			SetBusy(true, true);
			DrawRepo.FetchResult r;
			try
			{
				r = await DrawRepo.FetchPeriodAsync(period, year, true);
			}
			catch (Exception ex)
			{
				r = new DrawRepo.FetchResult { Ok = false, Message = "抓取异常：" + ex.GetType().Name + " " + ex.Message };
			}
			SetBusy(false, true);
			if (r == null)
			{
				ShowFetch("抓取失败：没有返回结果。", true);
			}
			else
			{
				ShowFetch(r.Message, !r.Ok);
				if (r.Ok)
				{
					_scrollToPeriod = period;
					_refreshMsg = "已抓到第 " + period + " 期（" + year + " 年）并写入开奖库";
				}
			}
			UpdateChrome();
			RebuildCards();
			ScrollLatestIntoView();
		}

		/// <summary>「刷新最新」：直接拉最后一期（等同首页的更新到最新）。</summary>
		private async System.Threading.Tasks.Task RefreshLatestAsync()
		{
			SetBusy(true, false);
			bool changed = false;
			try
			{
				changed = await DrawRepo.UpdateAsync(true);
			}
			catch (Exception ex)
			{
				DrawRepo.LastFailText = "刷新开奖数据抛异常：" + ex.GetType().Name + " " + ex.Message;
			}
			try { await DrawStore.ReloadLocalAsync(); } catch { }
			SetBusy(false, false);

			int latest = LatestPeriod();
			int missing = MissingCount();
			_refreshMsg = "拉到第 " + (latest > 0 ? latest.ToString() : "?") + " 期，"
				+ (missing > 0 ? "还差 " + missing + " 期" : "已对上全部期次")
				+ (changed ? "　·　有更新" : "　·　没有新数据");
			if (!string.IsNullOrEmpty(DrawRepo.LastFailText)) ShowFetch(DrawRepo.LastFailText, true);
			else ShowFetch(_refreshMsg, false);
			UpdateChrome();
			RebuildCards();
			ScrollLatestIntoView();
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
						bool changed = await DrawRepo.UpdateAsync();   // 定时补星尊重离线模式
						await DrawStore.LoadAsync(true);
						if (changed || missing)
						{
							UpdateChrome();
							RebuildCards();
							if (changed) ScrollLatestIntoView();
						}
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

		// ---------- 界面 ----------

		private void Build()
		{
			VerticalStackLayout root = new VerticalStackLayout { Spacing = 6, Padding = new Thickness(12, 6, 12, 20) };
			root.Children.Add(BuildHead());
			root.Children.Add(BuildKindRow());
			root.Children.Add(BuildStatusRow());

			// 「基准 2026-343（最新开出）→ 算 344 期」：统一口径（查询/统计/方案都按这个基准算）
			_basisLabel = new Label { FontSize = FontAux, TextColor = TitleColor, LineBreakMode = LineBreakMode.WordWrap, IsVisible = false };
			root.Children.Add(_basisLabel);

			root.Children.Add(BuildFetchRow());
			root.Children.Add(BuildCopyRow());

			// 抓取结果（成功绿字 / 失败红字）
			_fetchLabel = new Label { FontSize = FontAux, TextColor = SubColor, LineBreakMode = LineBreakMode.WordWrap, IsVisible = false };
			root.Children.Add(_fetchLabel);

			_hintLabel = new Label { FontSize = FontAux, TextColor = SubColor, LineBreakMode = LineBreakMode.WordWrap };
			root.Children.Add(_hintLabel);

			_refreshLabel = new Label { FontSize = FontAux, TextColor = SubColor, LineBreakMode = LineBreakMode.WordWrap, IsVisible = false };
			root.Children.Add(_refreshLabel);

			// 刷新失败（网络/解析/源站变更）的具体原因 + 尝试过的地址
			_failLabel = new Label { FontSize = FontTiny, TextColor = Hit, LineBreakMode = LineBreakMode.WordWrap, IsVisible = false };
			root.Children.Add(_failLabel);

			// 开奖时间已过、但库里还没补到应开的那一期：醒目红字，绝不静默用旧数据
			_staleLabel = new Label { FontSize = FontAux, TextColor = Hit, LineBreakMode = LineBreakMode.WordWrap, IsVisible = false };
			root.Children.Add(_staleLabel);

			_cardsHost = new VerticalStackLayout { Spacing = 4 };
			root.Children.Add(_cardsHost);

			ScrollView sv = new ScrollView { Content = root };
			_scroll = sv;
			Content = sv;

			UpdateChrome();
			RebuildCards();
		}

		private View BuildHead()
		{
			Grid head = new Grid { ColumnSpacing = 8 };
			head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
			head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
			head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
			head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });   // 「清空历史」用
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
			_titleLabel = new Label
			{
				Text = "肖统计历史 · " + KindLabel,
				FontSize = 15,
				FontAttributes = FontAttributes.Bold,
				TextColor = TitleColor,
				VerticalOptions = LayoutOptions.Center,
				LineBreakMode = LineBreakMode.TailTruncation
			};
			head.Add(_titleLabel, 1, 0);
			// 右上角刷新：强制联网重新拉最新（失败原因会显示在下面红字里）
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
					refresh.Text = "…";
					await RefreshAllAsync(true);
					UpdateChrome();
					RebuildCards();
					ScrollLatestIntoView();
					// 点了按钮就得给个明确结果：拉到第几期、还差几期、为什么失败
					try
					{
						string detail = _refreshMsg;
						if (!string.IsNullOrEmpty(DrawRepo.LastFailText)) detail += "\n\n" + DrawRepo.LastFailText;
						await DisplayAlertAsync("刷新完成", detail, "好");
					}
					catch
					{
					}
				}
				catch
				{
				}
				finally
				{
					try { refresh.IsEnabled = true; refresh.Text = "⟳"; } catch { }
				}
			};
			head.Add(refresh, 2, 0);

			// 「清空历史」：低调的灰字小按钮，和 ⟳ 同一排、紧挨着它右边；没有存档时置灰
			Button clear = new Button
			{
				Text = "🗑 清空",
				FontSize = 12,
				HeightRequest = 32,
				Padding = new Thickness(10, 0),
				CornerRadius = 8,
				BackgroundColor = Color.FromArgb("#F1F3F5"),
				TextColor = SubColor,
				IsEnabled = CurrentEntries().Count > 0
			};
			_clearBtn = clear;
			clear.Clicked += async delegate { await ClearHistoryAsync(); };
			head.Add(clear, 3, 0);
			return head;
		}

		/// <summary>分段选择：3-5肖 / 一肖 / 尾数（七尾），三个目录分开显示。</summary>
		private View BuildKindRow()
		{
			Grid g = new Grid { ColumnSpacing = 8 };
			g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
			g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
			g.Add(new Label { Text = "类型", FontSize = 11, TextColor = SubColor, VerticalOptions = LayoutOptions.Center }, 0, 0);
			Picker pick = new Picker { Title = "类型", FontSize = 12, HorizontalOptions = LayoutOptions.Fill };
			pick.Items.Add("3-5肖");
			pick.Items.Add("一肖");
			pick.Items.Add("尾数（七尾）");
			pick.SelectedIndex = _kindIndex;
			pick.SelectedIndexChanged += delegate
			{
				_kindIndex = pick.SelectedIndex;
				_kind = _kindIndex == 1 ? "一肖" : (_kindIndex == 2 ? "七尾" : "");
				if (_titleLabel != null) _titleLabel.Text = "肖统计历史 · " + KindLabel;
				_scrollToPeriod = 0;
				_newestFirst = false;
				UpdateChrome();
				RebuildCards();
				ScrollLatestIntoView();
			};
			g.Add(pick, 1, 0);
			return g;
		}

		private string KindLabel => _kind == "一肖" ? "一肖" : (_kind == "七尾" ? "尾数（七尾）" : "3-5肖");

		/// <summary>当前类型的存档（3-5肖 → 三肖统计；一肖 → 一肖统计；七尾 → 尾数统计）。</summary>
		private List<Zodiac345Store.Entry> CurrentEntries()
		{
			return Zodiac345Store.List(_kind);
		}
		/// <summary>
		/// 清空历史：只删当前类型目录（XY\三肖统计\ / XY\一肖统计\ / XY\尾数统计\）下那些「N 期存档」文件，
		/// 开奖数据（XY\开奖数据）、料记录子目录、统计器/挑码的数据一律不动。
		/// </summary>
		private async System.Threading.Tasks.Task ClearHistoryAsync()
		{
			try
			{
				List<Zodiac345Store.Entry> list = CurrentEntries();
				int n = list.Count;
				if (n <= 0)
				{
					ShowFetch("还没有存档，不用清。", false);
					UpdateChrome();
					return;
				}
				bool ok = false;
				try
				{
					ok = await DisplayAlertAsync("清空历史记录",
						"将删除全部 " + n + " 期存档（不可恢复），确定继续？", "清空", "取消");
				}
				catch
				{
					ok = false;
				}
				if (!ok) return;

				int cleared = 0;
				int failed = 0;
				foreach (Zodiac345Store.Entry e in CurrentEntries())
				{
					try
					{
						if (string.IsNullOrEmpty(e.Path)) { failed++; continue; }
						System.IO.File.Delete(e.Path);
						cleared++;
					}
					catch
					{
						failed++;
					}
				}

				if (failed > 0) ShowFetch("已清空 " + cleared + " 期，" + failed + " 个文件删不掉（权限？）", true);
				else ShowFetch("已清空 " + cleared + " 期（开奖数据没动，存档目录 " + Zodiac345Store.DirOf(_kind) + "）", false);
				_refreshMsg = "已清空 " + cleared + " 期存档";
				UpdateChrome();
				RebuildCards();
				ScrollLatestIntoView();
			}
			catch (Exception ex)
			{
				ShowFetch("清空失败：" + ex.GetType().Name + " " + ex.Message, true);
			}
		}

		/// <summary>
		/// 「本地开奖库最新第 N 期」+ 显眼的「补齐到最新」按钮：一眼看出库里有多旧，一键补到最新。
		/// </summary>
		private View BuildStatusRow()
		{
			Grid g = new Grid { ColumnSpacing = 8 };
			g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
			g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

			_localLatestLabel = new Label
			{
				Text = "本地开奖库最新第 ? 期",
				FontSize = FontTitle,
				FontAttributes = FontAttributes.Bold,
				TextColor = TitleColor,
				LineBreakMode = LineBreakMode.WordWrap,
				VerticalOptions = LayoutOptions.Center
			};
			g.Add(_localLatestLabel, 0, 0);

			_fillBtn = new Button
			{
				Text = "补齐到最新",
				FontSize = 13,
				FontAttributes = FontAttributes.Bold,
				HeightRequest = 40,
				Padding = new Thickness(16, 0),
				CornerRadius = 9,
				BackgroundColor = Color.FromArgb("#E5533D"),
				TextColor = Colors.White
			};
			_fillBtn.Clicked += async delegate { await FillToLatestAsync(); };
			g.Add(_fillBtn, 1, 0);
			return g;
		}

		/// <summary>
		/// 一键补齐：从源站把整份记录拉回来，从本地最新那期往后逐期写进开奖库，
		/// 进度显示在框下面（「已补到第 335 期（7/14）」），补完 342 的卡片立刻带 ★。
		/// </summary>
		private async System.Threading.Tasks.Task FillToLatestAsync()
		{
			SetBusy(true, false);
			ShowFetch("正在连接开奖源…", false);
			DrawRepo.FetchResult r;
			try
			{
				r = await DrawRepo.FillToLatestAsync(delegate (string s)
				{
					// 逐期进度：可能在后台线程回调，切回界面线程再写标签
					try { Dispatcher.DispatchSafe("Zodiac345HistoryPage", delegate { ShowFetch(s, false); }); } catch { }
				});
			}
			catch (Exception ex)
			{
				r = new DrawRepo.FetchResult { Ok = false, Message = "补齐异常：" + ex.GetType().Name + " " + ex.Message };
			}
			SetBusy(false, false);
			if (r == null)
			{
				ShowFetch("补齐失败：没有返回结果。", true);
			}
			else
			{
				ShowFetch(r.Message, !r.Ok);
				_refreshMsg = r.Message;
				if (r.Ok) _scrollToPeriod = LatestPeriod();
			}
			UpdateChrome();
			RebuildCards();
			ScrollLatestIntoView();
		}

		/// <summary>「期号，如 342」输入框 + 抓取 + 刷新最新。</summary>
		private View BuildFetchRow()
		{
			Grid g = new Grid { ColumnSpacing = 6 };
			g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
			g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
			g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

			_periodEntry = new Entry
			{
				Placeholder = "期号，如 342",
				Keyboard = Keyboard.Numeric,
				FontSize = 13,
				HeightRequest = 38,
				Text = _periodText ?? "",
				BackgroundColor = Colors.White,
				TextColor = TitleColor,
				ClearButtonVisibility = ClearButtonVisibility.WhileEditing
			};
			_periodEntry.TextChanged += delegate { _periodText = _periodEntry.Text; };
			_periodEntry.Completed += async delegate { await FetchEnteredPeriodAsync(); };
			g.Add(_periodEntry, 0, 0);

			_fetchBtn = new Button
			{
				Text = "抓取",
				FontSize = 12,
				HeightRequest = 38,
				Padding = new Thickness(12, 0),
				CornerRadius = 8,
				BackgroundColor = Ok,
				TextColor = Colors.White
			};
			_fetchBtn.Clicked += async delegate { await FetchEnteredPeriodAsync(); };
			g.Add(_fetchBtn, 1, 0);

			_latestBtn = new Button
			{
				Text = "刷新最新",
				FontSize = 12,
				HeightRequest = 38,
				Padding = new Thickness(12, 0),
				CornerRadius = 8,
				BackgroundColor = Color.FromArgb("#4A6FA5"),
				TextColor = Colors.White
			};
			_latestBtn.Clicked += async delegate { await RefreshLatestAsync(); };
			g.Add(_latestBtn, 2, 0);
			return g;
		}

		private void SetBusy(bool busy, bool fetch)
		{
			try
			{
				if (_fetchBtn != null) _fetchBtn.IsEnabled = !busy;
				if (_latestBtn != null) _latestBtn.IsEnabled = !busy;
				if (_fillBtn != null) _fillBtn.IsEnabled = !busy;
				if (fetch && _fetchBtn != null) _fetchBtn.Text = busy ? "抓取中…" : "抓取";
			}
			catch
			{
			}
		}

		private void ShowFetch(string text, bool failed)
		{
			_fetchMsg = text ?? "";
			_fetchFailed = failed;
			try
			{
				if (_fetchLabel == null) return;
				_fetchLabel.Text = _fetchMsg;
				_fetchLabel.TextColor = failed ? Hit : Ok;
				_fetchLabel.IsVisible = _fetchMsg.Length > 0;
			}
			catch
			{
			}
		}

		/// <summary>更新顶部提示文字（不重建控件，抓取后原地刷新）。</summary>
		private void UpdateChrome()
		{
			List<Zodiac345Store.Entry> list = CurrentEntries();
			int missing = MissingCount();
			int latest = LatestPeriod();

			string hintText;
			if (list.Count == 0)
			{
				hintText = "还没有保存过「" + KindLabel + "」统计。回到「三肖统计」页跑一次，结果会自动存下来。";
			}
			else if (missing > 0)
			{
				List<int> lack = MissingPeriods();
				// 说清具体数字：拉到第 X 期、缺 341、342，而不是笼统的「还差 2 期」
				hintText = "共 " + list.Count + " 期存档　｜　开奖库里还差 " + missing + " 期："
					+ (latest > 0 ? "拉到第 " + latest + " 期，" : "本地开奖库是空的，")
					+ (lack.Count > 0 ? "缺 " + JoinPeriods(lack) + "。" : "。");
			}
			else
			{
				hintText = "共 " + list.Count + " 期存档　｜　开奖库已对上全部期次"
					+ (latest > 0 ? "（最新第 " + latest + " 期）" : "");
			}
			try
			{
				// 没有存档时「清空历史」置灰
				if (_clearBtn != null) _clearBtn.IsEnabled = list.Count > 0;
				if (_localLatestLabel != null)
				{
					int arch = ArchiveLatestPeriod();
					string t = "本地开奖库最新第 " + (latest > 0 ? latest.ToString() : "无") + " 期";
					if (arch > 0) t += "　｜　" + KindLabel + "存档最新第 " + arch + " 期";
					_localLatestLabel.Text = t;
					// 库里跟不上存档就标红，一眼看出「旧了，该点补齐」
					_localLatestLabel.TextColor = (latest <= 0 || (arch > 0 && latest < arch)) ? Hit : TitleColor;
				}
				if (_hintLabel != null)
				{
					_hintLabel.Text = hintText;
					_hintLabel.TextColor = missing > 0 ? Hit : SubColor;
				}
				if (_refreshLabel != null)
				{
					_refreshLabel.Text = _refreshMsg ?? "";
					_refreshLabel.TextColor = missing > 0 ? Hit : Ok;
					_refreshLabel.IsVisible = !string.IsNullOrEmpty(_refreshMsg);
				}
				if (_failLabel != null)
				{
					_failLabel.Text = DrawRepo.LastFailText ?? "";
					_failLabel.IsVisible = !string.IsNullOrEmpty(DrawRepo.LastFailText);
				}
				if (_basisLabel != null)
				{
					string basis = DrawStore.BasisText();
					_basisLabel.Text = basis;
					_basisLabel.IsVisible = basis.Length > 0;
				}
				if (_staleLabel != null)
				{
					bool stale = DrawStore.AutoStale && !string.IsNullOrEmpty(DrawStore.AutoNote);
					_staleLabel.Text = stale ? DrawStore.AutoNote : "";
					_staleLabel.IsVisible = stale;
				}
			}
			catch
			{
			}
		}

		/// <summary>只重排卡片（★ 变了就调这个，输入框不会失焦）。</summary>
		private int _cardShow = 100;

		private void RebuildCards()
		{
			// 读历史条目放后台（可能读 XML/JSON），回主线程只建卡片；卡片分页：前 100 条 + 「加载更多」
			_ = System.Threading.Tasks.Task.Run(delegate
			{
				List<Zodiac345Store.Entry> list = null;
				try { list = CurrentEntries(); } catch { }
				Dispatcher.DispatchSafe("肖统计历史页·历史卡片", delegate
				{
					try { BuildCards(list ?? new List<Zodiac345Store.Entry>()); } catch { }
				});
			});
		}

		private void BuildCards(List<Zodiac345Store.Entry> list)
		{
			if (_cardsHost == null) return;
			_cardsHost.Children.Clear();
			View last = null;
			View wanted = null;
			int total = list.Count;
			int show = Math.Min(_cardShow, total);
			if (_newestFirst)
			{
				int start = total - 1;
				int end = Math.Max(-1, total - show - 1);
				for (int i = start; i > end; i--)
				{
					View card = BuildCard(list[i]);
					_cardsHost.Children.Add(card);
					if (i == start) last = card;
					if (_scrollToPeriod > 0 && PeriodOf(list[i].Qi) == _scrollToPeriod) wanted = card;
				}
			}
			else
			{
				int end = Math.Min(total, show);
				for (int i = 0; i < end; i++)
				{
					View card = BuildCard(list[i]);
					_cardsHost.Children.Add(card);
					if (i == end - 1) last = card;
					if (_scrollToPeriod > 0 && PeriodOf(list[i].Qi) == _scrollToPeriod) wanted = card;
				}
			}
			if (total > show)
			{
				Button more = new Button
				{
					Text = "加载更多（已显示 " + show + " / 共 " + total + " 条）",
					FontSize = 12,
					HeightRequest = 34,
					CornerRadius = 8,
					BackgroundColor = Color.FromArgb("#EEF2F6"),
					TextColor = Color.FromArgb("#1F2A36")
				};
				more.Clicked += delegate { _cardShow += 100; RebuildCards(); };
				_cardsHost.Children.Add(more);
			}
			_lastCard = wanted ?? last;
			_scrollToPeriod = 0;
		}

		/// <summary>
		/// 把目标卡片（默认最新一期）滚进视野（用户原话：新的要第一眼看到，不用上下拉）。
		/// 布局还没算完时滚动会落空，所以隔一会儿重试几次；实在滚不动就翻成「最新在最上」。
		/// </summary>
		private void ScrollLatestIntoView()
		{
			try
			{
				Dispatcher.DispatchSafe("Zodiac345HistoryPage", async delegate
				{
					bool ok = false;
					try
					{
						for (int attempt = 0; attempt < 8; attempt++)
						{
							await System.Threading.Tasks.Task.Delay(attempt == 0 ? 80 : 120);
							ScrollView sv = _scroll;
							if (sv == null) return;
							double viewH = sv.Height;
							double contentH = sv.ContentSize.Height;
							if (contentH <= 0 && sv.Content != null) contentH = sv.Content.Height;
							if (viewH <= 0 || contentH <= 0) continue;      // 还在布局，等下一轮

							if (contentH <= viewH + 2)
							{
								ok = true;                                   // 一屏就装下了，不用滚
								break;
							}
							if (_lastCard != null)
							{
								try
								{
									await sv.ScrollToAsync(_lastCard, ScrollToPosition.End, false);
								}
								catch
								{
								}
							}
							// 兜底再按坐标滚一次到底
							try { await sv.ScrollToAsync(0, contentH, false); } catch { }
							if (sv.ScrollY > 1) { ok = true; break; }
						}
					}
					catch
					{
					}
					// 滚不动（平台差异/布局时序）→ 保险：把最新一期翻到最上面重新排一次
					if (!ok && !_newestFirst)
					{
						try
						{
							_newestFirst = true;
							RebuildCards();
						}
						catch
						{
						}
					}
				});
			}
			catch
			{
			}
		}

		/// <summary>紧凑卡片：标题 13 + 保存时间同行，正文 12，辅助行（校验/人数）10 号灰字。</summary>
		private View BuildCard(Zodiac345Store.Entry e)
		{
			Border card = new Border
			{
				BackgroundColor = Colors.White,
				Stroke = Color.FromArgb("#E8ECF1"),
				StrokeThickness = 1,
				StrokeShape = new RoundRectangle { CornerRadius = 10 },
				Padding = new Thickness(8, 4)
			};
			VerticalStackLayout v = new VerticalStackLayout { Spacing = 1 };

			// 存档期号是「342期」这种写法，先取出数字；年份用存档年份，避免拿去年同号的那一期
			int period = PeriodOf(e.Qi);
			int year = SavedYear(e.SavedAt);
			bool tailKind = _kind == "七尾";
			// 3-5肖/一肖：特肖 = 特码（第 7 个球）的生肖；七尾：特码尾数 = 特码 % 10。
			// 都用 Zodiac345Store 的口径（MxyEngine.ShengXiaoOf / SpecialZodiac），拿不到就不标星。
			string sx = "";
			int specialTail = -1;
			if (period > 0)
			{
				if (tailKind) specialTail = Zodiac345Store.SpecialTail(period, year);
				else sx = Zodiac345Store.SpecialZodiac(period, year);
			}
			// ★ 最多 1 个：只标本期特肖（一肖/3-5肖）或本期特码尾（七尾），不标平码、不标全部。
			HashSet<string> drawn = new HashSet<string>();
			if (sx.Length > 0) drawn.Add(sx);

			string title = period > 0
				? "第" + QiText(e.Qi) + "期"
				: "期号 " + (string.IsNullOrEmpty(e.Qi) ? "?" : e.Qi.Trim());
			// 一份存档标了类型（例如「一肖」「七尾」）就在期号前戴上，和别的类型一眼分开
			if (!string.IsNullOrEmpty(e.Type)) title = "【" + e.Type + "】" + title;
			if (tailKind)
			{
				if (specialTail >= 0) title += "　已开奖：特码尾 " + specialTail;
				else if (period <= 0) title += "　（期号认不出来，没法对照开奖）";
				else title += "　开奖库里没有这一期";
			}
			else
			{
				if (sx.Length > 0) title += "　已开奖：特肖 " + sx;
				else if (period <= 0) title += "　（期号认不出来，没法对照开奖）";
				else title += "　开奖库里没有这一期";
			}

			// 标题 + 保存时间挤同一行，省一行高度
			Grid line1 = new Grid { ColumnSpacing = 6 };
			line1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
			line1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
			line1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });   // 📋 复制这一条
			line1.Add(new Label
			{
				Text = title,
				FontSize = FontTitle,
				FontAttributes = FontAttributes.Bold,
				TextColor = (tailKind ? specialTail >= 0 : sx.Length > 0) ? Hit : TitleColor,
				LineBreakMode = LineBreakMode.WordWrap
			}, 0, 0);
			line1.Add(new Label
			{
				Text = ShortTime(e.SavedAt),
				FontSize = FontTiny,
				TextColor = SubColor,
				VerticalOptions = LayoutOptions.Center
			}, 1, 0);
			Button copyOne = SmallBtn("📋");
			copyOne.FontSize = 12;
			copyOne.WidthRequest = 34;
			copyOne.HeightRequest = 24;
			copyOne.Padding = new Thickness(0);
			copyOne.CornerRadius = 6;
			copyOne.VerticalOptions = LayoutOptions.Center;
			copyOne.Clicked += async delegate { await CopyOneAsync(e); };
			line1.Add(copyOne, 2, 0);
			v.Children.Add(line1);

			// 逐行显示：统计行排成逍遥版式，本期开出的肖前面加 ★
			foreach (string raw in (e.Text ?? "").Replace("\r", "").Split('\n'))
			{
				string line = raw.TrimEnd();
				if (line.Length == 0) continue;
				string shown = tailKind ? MarkTail(line, specialTail) : Mark(line, drawn);
				bool aux = IsAux(line);      // 校验/人数这类辅助行：小字灰字，不占主角
				v.Children.Add(new Label
				{
					Text = shown,
					FontSize = aux ? FontAux : FontBody,
					TextColor = aux ? SubColor : TitleColor,
					LineHeight = 1.05,
					LineBreakMode = LineBreakMode.WordWrap
				});
			}

			card.Content = v;
			return card;
		}

		/// <summary>辅助行（校验 / 人数 / 合计）：压成 10 号灰字，一屏能多显示几期。</summary>
		private static bool IsAux(string line)
		{
			try
			{
				string s = (line ?? "").TrimStart();
				return s.StartsWith("校验", StringComparison.Ordinal)
					|| s.StartsWith("人数", StringComparison.Ordinal)
					|| s.StartsWith("合计", StringComparison.Ordinal);
			}
			catch
			{
				return false;
			}
		}

		/// <summary>把「2026-12-07 21:40:00」缩成「12-07 21:40」，跟标题同行时不抢地方。</summary>
		private static string ShortTime(string savedAt)
		{
			try
			{
				string s = (savedAt ?? "").Trim();
				if (s.Length >= 16) return s.Substring(5, 11).TrimEnd();
				return s;
			}
			catch
			{
				return "";
			}
		}

		/// <summary>
		/// 一行按逍遥版式标星：
		///   存档里的「1次：鼠、牛、虎（3）」→「〖1次〗:★鼠,牛,虎,(3码)」
		/// 次数、条目顺序、码数照原样；★ 只加在本期特肖前面，紧贴该肖、不空格。
		/// 不是统计行（期号 / 人数 / 校验那些）就只在出现特肖时补 ★，其余一个字不动。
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

		/// <summary>非统计行：只把特肖前面补 ★（不改变别的字符、不影响任何计数）。</summary>
				/// <summary>
		/// 七尾存档标星：只在统计行（〖N次〗:…）里，把本期特码尾前面加 ★（最多 1 个，如 ★7尾）。
		/// 拿不到该期特码（tail &lt; 0）就原样返回，不标空星、不标全部。
		/// </summary>
		private static string MarkTail(string line, int tail)
		{
			try
			{
				if (tail < 0 || string.IsNullOrEmpty(line)) return line;
				if (!Regex.IsMatch(line, @"^\s*〖?\d+次〗?\s*[：:]")) return line;
				string token = tail + "尾";
				if (line.Contains("★" + token)) return line;
				return Regex.Replace(line, "(?<!\\d)" + token, "★" + token);
			}
			catch
			{
				return line;
			}
		}

		// ---------- 复制 / 粘贴 ----------

		/// <summary>顶部两个低调小按钮：复制全部（当前类型）、从剪贴板粘贴导入。</summary>
		private View BuildCopyRow()
		{
			HorizontalStackLayout row = new HorizontalStackLayout { Spacing = 6 };
			Button all = SmallBtn("📋 全部");
			all.Clicked += async delegate { await CopyAllAsync(); };
			row.Children.Add(all);
			Button paste = SmallBtn("📥 粘贴");
			paste.Clicked += async delegate { await PasteAsync(); };
			row.Children.Add(paste);
			return row;
		}

		/// <summary>灰底 12 号小按钮（低调，不抢 ⟳ / 🗑 的风头）。</summary>
		private static Button SmallBtn(string text)
		{
			return new Button
			{
				Text = text,
				FontSize = 12,
				HeightRequest = 30,
				Padding = new Thickness(10, 0),
				CornerRadius = 8,
				BackgroundColor = Color.FromArgb("#F1F3F5"),
				TextColor = SubColor
			};
		}

		/// <summary>一条记录渲染后的统计行（和卡片上看到的完全一致：★ 只标特肖 / 特码尾）。</summary>
		private List<string> RenderedLines(Zodiac345Store.Entry e)
		{
			List<string> lines = new List<string>();
			try
			{
				int period = PeriodOf(e.Qi);
				int year = SavedYear(e.SavedAt);
				bool tailKind = _kind == "七尾";
				string sx = "";
				int specialTail = -1;
				if (period > 0)
				{
					if (tailKind) specialTail = Zodiac345Store.SpecialTail(period, year);
					else sx = Zodiac345Store.SpecialZodiac(period, year);
				}
				HashSet<string> drawn = new HashSet<string>();
				if (sx.Length > 0) drawn.Add(sx);
				foreach (string raw in (e.Text ?? "").Replace("\r", "").Split('\n'))
				{
					string line = raw.TrimEnd();
					if (line.Length == 0) continue;
					lines.Add(tailKind ? MarkTail(line, specialTail) : Mark(line, drawn));
				}
			}
			catch
			{
			}
			return lines;
		}

		/// <summary>当前类型对应的存档前缀：一肖→「一肖」，七尾→「七尾」，3-5肖→空。</summary>
		private string KindPrefix
		{
			get { return _kind == "一肖" ? "一肖" : (_kind == "七尾" ? "七尾" : ""); }
		}

		/// <summary>
		/// 复制格式：类型= / 期号= / 渲染后的统计行（〖N次〗:…(M码)）。
		/// 粘贴时按同一套格式解析回来，所以复制→粘贴是逐字符一致的。
		/// </summary>
		private string RecordText(Zodiac345Store.Entry e)
		{
			StringBuilder sb = new StringBuilder();
			string type = !string.IsNullOrEmpty(e.Type) ? e.Type : KindPrefix;
			if (type.Length > 0) sb.Append("类型=").Append(type).Append('\n');
			int p = PeriodOf(e.Qi);
			string qi = p > 0 ? p + "期" : (e.Qi ?? "");
			sb.Append("期号=").Append(qi).Append('\n');
			foreach (string line in RenderedLines(e)) sb.Append(line).Append('\n');
			return sb.ToString().TrimEnd('\n');
		}

		/// <summary>复制这一条（卡片右上角 📋）。</summary>
		private async System.Threading.Tasks.Task CopyOneAsync(Zodiac345Store.Entry e)
		{
			try
			{
				if (e == null) return;
				await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.SetTextAsync(RecordText(e));
				ShowFetch("已复制 1 条（" + (e.Qi ?? "") + "）", false);
			}
			catch (Exception ex)
			{
				ShowFetch("复制失败：" + ex.GetType().Name + " " + ex.Message, true);
			}
		}

		/// <summary>复制当前类型的全部记录：按时间顺序，每期之间空一行。</summary>
		private async System.Threading.Tasks.Task CopyAllAsync()
		{
			try
			{
				List<Zodiac345Store.Entry> list = CurrentEntries();
				if (list.Count == 0)
				{
					ShowFetch("没有可复制的记录。", false);
					return;
				}
				StringBuilder sb = new StringBuilder();
				for (int i = 0; i < list.Count; i++)
				{
					if (i > 0) sb.Append("\n\n");
					sb.Append(RecordText(list[i]));
				}
				await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.SetTextAsync(sb.ToString());
				ShowFetch("已复制 " + list.Count + " 条", false);
			}
			catch (Exception ex)
			{
				ShowFetch("复制失败：" + ex.GetType().Name + " " + ex.Message, true);
			}
		}

		/// <summary>从剪贴板粘贴：解析 → 弹确认 → 写进当前类型目录（和正常存档同一套格式）。</summary>
		private async System.Threading.Tasks.Task PasteAsync()
		{
			try
			{
				string text = "";
				try { text = await Microsoft.Maui.ApplicationModel.DataTransfer.Clipboard.GetTextAsync(); } catch { }
				if (string.IsNullOrWhiteSpace(text))
				{
					ShowFetch("剪贴板是空的。", true);
					return;
				}
				List<ParsedRec> recs = ParseRecords(text);
				if (recs.Count == 0)
				{
					ShowFetch("剪贴板里没有可识别的统计记录", true);
					return;
				}
				int min = recs[0].Period;
				int max = recs[0].Period;
				foreach (ParsedRec r in recs)
				{
					if (r.Period < min) min = r.Period;
					if (r.Period > max) max = r.Period;
				}
				string type = "";
				foreach (ParsedRec r in recs)
				{
					if (!string.IsNullOrEmpty(r.Type)) { type = r.Type; break; }
				}
				if (type.Length == 0) type = KindLabel;
				// 目标目录跟着记录自带的类型走（一肖 → 一肖统计，七尾 → 尾数统计，其余 → 三肖统计）
				string targetPrefix = PrefixOf(type);
				if (targetPrefix.Length == 0) targetPrefix = KindPrefix;
				string targetDir = Zodiac345Store.DirOf(targetPrefix);
				string targetName = System.IO.Path.GetFileName(targetDir);

				bool ok = false;
				try
				{
					ok = await DisplayAlertAsync("粘贴记录",
						"识别到 " + recs.Count + " 期记录（期号 " + min + "~" + max + "，类型 " + type + "），导入到当前类型（" + targetName + "）？",
						"导入", "取消");
				}
				catch
				{
					ok = false;
				}
				if (!ok) return;

				int done = 0;
				foreach (ParsedRec r in recs)
				{
					string prefix = PrefixOf(r.Type);
					if (prefix.Length == 0) prefix = KindPrefix;
					string path = Zodiac345Store.Save(r.Qi, string.Join("\n", r.Lines.ToArray()), prefix);
					if (!string.IsNullOrEmpty(path)) done++;
				}
				if (done > 0)
				{
					ShowFetch("已导入 " + done + " 期到 " + targetDir, false);
					UpdateChrome();
					RebuildCards();
					ScrollLatestIntoView();
				}
				else
				{
					ShowFetch("导入失败：一个文件都没写成（目录不可写？）", true);
				}
			}
			catch (Exception ex)
			{
				ShowFetch("粘贴失败：" + ex.GetType().Name + " " + ex.Message, true);
			}
		}

		/// <summary>解析出来的一条记录。</summary>
		private sealed class ParsedRec
		{
			public string Qi = "";
			public string Type = "";
			public int Period;
			public List<string> Lines = new List<string>();
		}

		/// <summary>类型 → 存档前缀（三/四/五肖、3-5肖 都进「三肖统计」，不带前缀）。</summary>
		private static string PrefixOf(string type)
		{
			if (string.IsNullOrEmpty(type)) return "";
			if (type.Contains("一肖")) return "一肖";
			if (type.Contains("尾")) return "七尾";
			return "";
		}

		/// <summary>全角/半角、〖〗【】[]、★☆ 统一，方便宽容解析。</summary>
		private static string NormalizeLine(string line)
		{
			if (line == null) return "";
			string s = line.Replace('　', ' ').TrimEnd();
			s = s.Replace('【', '〖').Replace('】', '〗').Replace('[', '〖').Replace(']', '〗');
			s = s.Replace('☆', '★');
			s = s.Replace('，', ',').Replace('：', ':');
			return s;
		}

		/// <summary>去掉已有的 ★/☆，导入后用卡片自己的规则重新标（避免出现 ★★）。</summary>
		private static string Strip(string line)
		{
			if (string.IsNullOrEmpty(line)) return "";
			return line.Replace("★", "").Replace("☆", "").TrimEnd();
		}

		/// <summary>这一块里有没有统计行（〖N次〗:… / N次：…）。</summary>
		private static bool HasStat(ParsedRec r)
		{
			if (r == null || r.Lines == null) return false;
			foreach (string l in r.Lines)
			{
				if (Regex.IsMatch(l, "^\\s*〖?\\d+次〗?\\s*[：:]")) return true;
			}
			return false;
		}

		private static int PeriodFromLine(string line)
		{
			if (string.IsNullOrEmpty(line)) return 0;
			Match m = Regex.Match(line, "(?:📊\\s*)?(\\d{1,3})\\s*期");
			if (m.Success)
			{
				int p;
				if (int.TryParse(m.Groups[1].Value, out p) && p > 0 && p < 1000) return p;
			}
			return 0;
		}

		private static int PeriodFromLines(List<string> lines)
		{
			foreach (string l in lines)
			{
				int p = PeriodFromLine(l);
				if (p > 0) return p;
			}
			return 0;
		}

		/// <summary>从正文里认类型：一肖 / 七尾 / 三肖 / 四肖 / 五肖。</summary>
		private static string TypeFromLines(List<string> lines)
		{
			string t = "";
			foreach (string l in lines)
			{
				if (l.Contains("一肖")) return "一肖";
				if (l.Contains("七尾") || l.Contains("尾数")) t = "七尾";
				else if (t.Length == 0 && l.Contains("三肖")) t = "三肖";
				else if (t.Length == 0 && l.Contains("四肖")) t = "四肖";
				else if (t.Length == 0 && l.Contains("五肖")) t = "五肖";
			}
			return t;
		}

		/// <summary>
		/// 宽容解析：认「期号= / 类型=」头，也认「📊 342期」「第342期」这种行；
		/// 〖N次〗/【N次】/[N次]、全角半角逗号、★/☆ 都吃。没有统计行的块直接丢。
		/// </summary>
		private static List<ParsedRec> ParseRecords(string text)
		{
			List<ParsedRec> list = new List<ParsedRec>();
			if (string.IsNullOrEmpty(text)) return list;

			List<string> lines = new List<string>();
			foreach (string raw in text.Replace("\r", "").Split('\n')) lines.Add(NormalizeLine(raw));

			bool hasHeader = false;
			foreach (string l in lines)
			{
				if (l.StartsWith("期号=", StringComparison.Ordinal)) { hasHeader = true; break; }
			}

			List<ParsedRec> blocks = new List<ParsedRec>();
			if (hasHeader)
			{
				ParsedRec cur = null;
				string pendingType = "";
				foreach (string l in lines)
				{
					if (l.StartsWith("类型=", StringComparison.Ordinal))
					{
						pendingType = l.Substring(3).Trim();
						continue;
					}
					if (l.StartsWith("期号=", StringComparison.Ordinal))
					{
						if (cur != null) blocks.Add(cur);
						cur = new ParsedRec();
						cur.Type = pendingType;
						pendingType = "";
						cur.Qi = l.Substring(3).Trim();
						continue;
					}
					if (l.StartsWith("保存时间=", StringComparison.Ordinal) || l == "----") continue;
					if (l.Trim().Length == 0) continue;
					if (cur == null) { cur = new ParsedRec(); cur.Type = pendingType; pendingType = ""; }
					cur.Lines.Add(Strip(l));
				}
				if (cur != null) blocks.Add(cur);
			}
			else
			{
				// 没有 期号= 头：先按空行分块，只有一块时再按「📊 x期」「第x期」切
				List<ParsedRec> byBlank = new List<ParsedRec>();
				ParsedRec c = null;
				foreach (string l in lines)
				{
					if (l.Trim().Length == 0)
					{
						if (c != null) { byBlank.Add(c); c = null; }
						continue;
					}
					if (c == null) c = new ParsedRec();
					c.Lines.Add(Strip(l));
				}
				if (c != null) byBlank.Add(c);

				if (byBlank.Count > 1)
				{
					blocks = byBlank;
				}
				else
				{
					ParsedRec cur = null;
					foreach (string l in lines)
					{
						if (l.Trim().Length == 0) continue;
						int p = PeriodFromLine(l);
						if (p > 0 && cur != null && HasStat(cur)) { blocks.Add(cur); cur = null; }
						if (cur == null) { cur = new ParsedRec(); if (p > 0) cur.Period = p; }
						if (p > 0 && cur.Period <= 0) cur.Period = p;
						cur.Lines.Add(Strip(l));
					}
					if (cur != null) blocks.Add(cur);
				}
			}

			foreach (ParsedRec r in blocks)
			{
				if (r.Lines == null || r.Lines.Count == 0) continue;
				if (!HasStat(r)) continue;                        // 没有「N次:…」就不算统计记录
				if (r.Period <= 0) r.Period = PeriodOf(r.Qi);
				if (r.Period <= 0) r.Period = PeriodFromLines(r.Lines);
				if (r.Period <= 0) continue;                      // 期号认不出也不要
				if (string.IsNullOrEmpty(r.Qi) || PeriodOf(r.Qi) <= 0) r.Qi = r.Period + "期";
				if (string.IsNullOrEmpty(r.Type)) r.Type = TypeFromLines(r.Lines);
				list.Add(r);
			}
			return list;
		}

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

		/// <summary>从输入框里取期号数字：「342」「342期」「2026342」都取 342。</summary>
		private static int ParsePeriod(string text)
		{
			try
			{
				if (string.IsNullOrEmpty(text)) return 0;
				Match m = Regex.Match(text, @"\d+");
				if (!m.Success) return 0;
				string digits = m.Value;
				if (digits.Length > 3) digits = digits.Substring(digits.Length - 3);
				int p;
				if (int.TryParse(digits, out p) && p > 0 && p < 1000) return p;
			}
			catch
			{
			}
			return 0;
		}

		/// <summary>
		/// 这一期属于哪一年：优先用「三肖统计存档」里同一期的存档年份（例如存档是 2026 年 342 期），
		/// 没存过就按今年 —— 保证抓的是 2026 年的 342，不会抓到往年同号的 342。
		/// </summary>
		private int GuessYear(int period)
		{
			try
			{
				if (period > 0)
				{
					foreach (Zodiac345Store.Entry e in CurrentEntries())
					{
						if (PeriodOf(e.Qi) != period) continue;
						int y = SavedYear(e.SavedAt);
						if (y >= 2000 && y <= 3000) return y;
					}
				}
			}
			catch
			{
			}
			return DateTime.Now.Year;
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

		/// <summary>开奖库里目前最新的期号（取最近一条记录；本地库空的时候返回 0）。</summary>
		private static int LatestPeriod()
		{
			try
			{
				Draw d = DrawStore.Latest(DrawStore.Rows);
				return d != null ? d.Period : 0;
			}
			catch
			{
				return 0;
			}
		}

		/// <summary>三肖统计存档里最新的期号（用来和本地开奖库对比，看出库有多旧）。</summary>
		private int ArchiveLatestPeriod()
		{
			int max = 0;
			try
			{
				foreach (Zodiac345Store.Entry e in CurrentEntries())
				{
					int p = PeriodOf(e.Qi);
					if (p > max) max = p;
				}
			}
			catch
			{
			}
			return max;
		}

		/// <summary>开奖库里还查不到的期号（去重、从小到大）；期号认不出来的不算，因为本来就没法查。</summary>
		private List<int> MissingPeriods()
		{
			List<int> list = new List<int>();
			try
			{
				foreach (Zodiac345Store.Entry e in CurrentEntries())
				{
					int period = PeriodOf(e.Qi);
					if (period <= 0) continue;
					if (Zodiac345Store.FindDraw(period, SavedYear(e.SavedAt)) == null && !list.Contains(period)) list.Add(period);
				}
				list.Sort();
			}
			catch
			{
			}
			return list;
		}

		private static string JoinPeriods(List<int> list)
		{
			try
			{
				if (list == null || list.Count == 0) return "";
				List<string> parts = new List<string>(list.Count);
				foreach (int p in list) parts.Add(p.ToString());
				return string.Join("、", parts.ToArray());
			}
			catch
			{
				return "";
			}
		}

		/// <summary>开奖库里还查不到的期次数量（期号认不出来的不算，因为本来就没法查）。</summary>
		private int MissingCount()
		{
			return MissingPeriods().Count;
		}
	}
}
