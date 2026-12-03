using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;

namespace QFApp.Pages;

/// <summary>
/// AI 助手：填入 DeepSeek 的 API Key 后，可在 App 里直接对话（问公式、问方案、问用法）。
/// 不填 Key 也可以「复制问题 → 打开网页版」。
/// </summary>
public class AiPage : ContentPage
{
	private static readonly Color Bg = Color.FromArgb("#F3F5F7");
	private static readonly Color TitleColor = Color.FromArgb("#1F2A36");
	private static readonly Color SubColor = Color.FromArgb("#8A97A5");

	private readonly Entry _key = new Entry { Placeholder = "sk-…（DeepSeek API Key，只存在本机）", IsPassword = true, FontSize = 12 };
	private readonly Entry _model = new Entry { Text = "deepseek-chat", FontSize = 12 };
	private readonly Editor _input = new Editor { Placeholder = "问点什么，比如：帮我看这个方案的步骤对不对…", HeightRequest = 90, FontSize = 13, BackgroundColor = Colors.White };
	private readonly VerticalStackLayout _log = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(4) };
	private readonly ActivityIndicator _busy = new ActivityIndicator { IsRunning = false, IsVisible = false, Color = Color.FromArgb("#2F6BFF") };
	private readonly List<(string Role, string Content)> _msgs = new List<(string, string)>();
	private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };

	public AiPage()
	{
		Title = "AI 助手";
		BackgroundColor = Bg;

		VerticalStackLayout root = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(12, 8, 12, 24) };
		root.Children.Add(new Label { Text = "🤖 AI 助手", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = TitleColor });
		root.Children.Add(new Label { Text = "填 DeepSeek API Key 后可直接对话；不填也能复制问题去网页版", FontSize = 11, TextColor = SubColor });

		Border card = new Border
		{
			BackgroundColor = Colors.White,
			Stroke = Color.FromArgb("#E8ECF1"),
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Padding = new Thickness(12)
		};
		VerticalStackLayout form = new VerticalStackLayout { Spacing = 8 };
		form.Children.Add(new Label { Text = "API Key（可留空）", FontSize = 11, TextColor = SubColor });
		form.Children.Add(_key);
		form.Children.Add(new Label { Text = "模型", FontSize = 11, TextColor = SubColor });
		form.Children.Add(_model);

		Grid btns = new Grid { ColumnSpacing = 8 };
		btns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		btns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		Button save = Btn("💾 记住 Key", false, delegate
		{
			Microsoft.Maui.Storage.Preferences.Set("ai_key", _key.Text ?? "");
			Microsoft.Maui.Storage.Preferences.Set("ai_model", _model.Text ?? "deepseek-chat");
			_ = DisplayAlert("已保存", "Key 只保存在本机。", "好");
		});
		Button web = Btn("🌐 打开网页版", false, delegate
		{
			_ = Microsoft.Maui.ApplicationModel.Launcher.Default.OpenAsync(new Uri("https://chat.deepseek.com"));
		});
		btns.Add(save, 0, 0);
		btns.Add(web, 1, 0);
		form.Children.Add(btns);
		card.Content = form;
		root.Children.Add(card);

		Border logBox = new Border
		{
			BackgroundColor = Colors.White,
			Stroke = Color.FromArgb("#E8ECF1"),
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Padding = new Thickness(10)
		};
		logBox.Content = new ScrollView { Content = _log, HeightRequest = 300 };
		root.Children.Add(logBox);

		root.Children.Add(_input);
		Grid sendRow = new Grid { ColumnSpacing = 8 };
		sendRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		sendRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
		sendRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		Button send = Btn("发送", true, delegate { _ = SendAsync(); });
		Button clear = Btn("清空对话", false, delegate
		{
			_msgs.Clear();
			_log.Children.Clear();
			_input.Text = "";
		});
		sendRow.Add(send, 0, 0);
		sendRow.Add(clear, 1, 0);
		sendRow.Add(_busy, 2, 0);
		root.Children.Add(sendRow);

		Content = new ScrollView { Content = root };

		try
		{
			_key.Text = Microsoft.Maui.Storage.Preferences.Get("ai_key", "");
			_model.Text = Microsoft.Maui.Storage.Preferences.Get("ai_model", "deepseek-chat");
		}
		catch
		{
		}
		AddBubble("assistant", "你好，我是数据大师里的 AI 助手。填了 API Key 就能直接问；没填可点「复制问题」，去网页版粘贴。");
	}

	private static Button Btn(string text, bool primary, EventHandler click)
	{
		Button b = new Button
		{
			Text = text,
			FontSize = 12,
			HeightRequest = 36,
			CornerRadius = 10,
			BackgroundColor = primary ? Color.FromArgb("#2F6BFF") : Color.FromArgb("#EEF2F6"),
			TextColor = primary ? Colors.White : TitleColor
		};
		b.Clicked += click;
		return b;
	}

	private void AddBubble(string role, string text)
	{
		bool user = role == "user";
		Border b = new Border
		{
			BackgroundColor = user ? Color.FromArgb("#E8F0FF") : Color.FromArgb("#F7F9FC"),
			Stroke = Color.FromArgb("#E3E9F2"),
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 10 },
			Padding = new Thickness(10, 8),
			HorizontalOptions = user ? LayoutOptions.End : LayoutOptions.Start
		};
		VerticalStackLayout inner = new VerticalStackLayout { Spacing = 4 };
		inner.Children.Add(new Label
		{
			Text = text ?? "",
			FontSize = 13,
			TextColor = TitleColor,
			LineBreakMode = LineBreakMode.WordWrap
		});
		b.Content = inner;
		_log.Children.Add(b);
	}

	private async Task SendAsync()
	{
		string text = (_input.Text ?? "").Trim();
		if (text.Length == 0) return;
		string key = (_key.Text ?? "").Trim();
		AddBubble("user", text);
		_msgs.Add(("user", text));
		_input.Text = "";

		if (key.Length == 0)
		{
			_msgs.RemoveAt(_msgs.Count - 1);
			AddBubble("assistant", "还没有填 API Key。可以点上面「打开网页版」把问题贴过去，或填入 Key 后重发。");
			return;
		}

		_busy.IsVisible = true;
		_busy.IsRunning = true;
		try
		{
			string model = string.IsNullOrWhiteSpace(_model.Text) ? "deepseek-chat" : _model.Text.Trim();
			var payload = new
			{
				model = model,
				messages = BuildMessages(),
				stream = false
			};
			string json = JsonSerializer.Serialize(payload);
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, "https://api.deepseek.com/chat/completions");
			req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
			req.Content = new StringContent(json, Encoding.UTF8, "application/json");
			using HttpResponseMessage resp = await Http.SendAsync(req);
			string body = await resp.Content.ReadAsStringAsync();
			if (!resp.IsSuccessStatusCode)
			{
				AddBubble("assistant", "接口返回 " + (int)resp.StatusCode + "：" + Trunc(body, 300));
				return;
			}
			string reply = "";
			try
			{
				using JsonDocument doc = JsonDocument.Parse(body);
				reply = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
			}
			catch
			{
				reply = "解析失败：" + Trunc(body, 300);
			}
			AddBubble("assistant", reply);
			_msgs.Add(("assistant", reply));
		}
		catch (Exception ex)
		{
			AddBubble("assistant", "请求失败：" + ex.Message);
		}
		finally
		{
			_busy.IsRunning = false;
			_busy.IsVisible = false;
		}
	}

	private List<object> BuildMessages()
	{
		List<object> list = new List<object>();
		int start = Math.Max(0, _msgs.Count - 20);
		for (int i = start; i < _msgs.Count; i++)
		{
			list.Add(new { role = _msgs[i].Role, content = _msgs[i].Content });
		}
		return list;
	}

	private static string Trunc(string s, int n)
	{
		if (string.IsNullOrEmpty(s)) return "";
		return s.Length <= n ? s : s.Substring(0, n) + "…";
	}
}
