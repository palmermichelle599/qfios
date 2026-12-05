using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

/// <summary>模型管理：下载 / 删除本地模型（GGUF）。</summary>
public class ModelPage : ContentPage
{
	private static readonly Color PageColor = Color.FromArgb("#F5F6F8");
	private static readonly Color TitleColor = Color.FromArgb("#1F2A36");
	private static readonly Color SubColor = Color.FromArgb("#8A97A5");
	private static readonly Color Accent = Color.FromArgb("#2F6BFF");

	private readonly VerticalStackLayout _list = new VerticalStackLayout { Spacing = 10 };
	private readonly Label _hint = new Label { FontSize = 11, TextColor = SubColor, LineBreakMode = LineBreakMode.WordWrap };
	private readonly Dictionary<string, (ProgressBar bar, Label txt, Button btn)> _rows = new();
	private CancellationTokenSource _cts;

	public ModelPage()
	{
		Title = "模型管理";
		BackgroundColor = PageColor;

		VerticalStackLayout root = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(14) };
		root.Children.Add(new Label
		{
			Text = "本地模型",
			FontSize = 16,
			FontAttributes = FontAttributes.Bold,
			TextColor = TitleColor
		});
		_hint.Text = "下载后保存在本机（App 数据目录 models 下），供本地推理使用。\n" +
			"推理引擎接入后，这里下载的模型会被自动使用；没接入之前也可以先下好备用。";
		root.Children.Add(_hint);

		foreach (LocalModelStore.ModelInfo m in LocalModelStore.Builtin) root.Children.Add(BuildRow(m));
		root.Children.Add(_list);

		Button refresh = new Button
		{
			Text = "⟳ 刷新状态",
			FontSize = 13,
			HeightRequest = 38,
			CornerRadius = 10,
			BackgroundColor = Color.FromArgb("#EEF2F6"),
			TextColor = TitleColor
		};
		refresh.Clicked += delegate { Refresh(); };
		root.Children.Add(refresh);

		Content = new ScrollView { Content = root };
		Refresh();
	}

	private View BuildRow(LocalModelStore.ModelInfo m)
	{
		Border card = new Border
		{
			BackgroundColor = Colors.White,
			Stroke = Color.FromArgb("#E3E9F2"),
			StrokeThickness = 1,
			StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
			Padding = new Thickness(12)
		};

		VerticalStackLayout v = new VerticalStackLayout { Spacing = 6 };
		v.Children.Add(new Label { Text = m.Name, FontSize = 14, TextColor = TitleColor, FontAttributes = FontAttributes.Bold });
		v.Children.Add(new Label { Text = m.Note, FontSize = 11, TextColor = SubColor });

		ProgressBar bar = new ProgressBar { Progress = 0, HeightRequest = 4, ProgressColor = Accent, IsVisible = false };
		Label txt = new Label { Text = "", FontSize = 11, TextColor = SubColor };

		Button btn = new Button
		{
			Text = "下载",
			FontSize = 13,
			HeightRequest = 36,
			WidthRequest = 96,
			CornerRadius = 18,
			BackgroundColor = Accent,
			TextColor = Colors.White,
			HorizontalOptions = LayoutOptions.Start
		};
		btn.Clicked += async delegate { await ToggleAsync(m); };

		v.Children.Add(bar);
		v.Children.Add(txt);
		v.Children.Add(btn);
		card.Content = v;
		_rows[m.FileName] = (bar, txt, btn);
		return card;
	}

	private void Refresh()
	{
		foreach (LocalModelStore.ModelInfo m in LocalModelStore.Builtin)
		{
			if (!_rows.TryGetValue(m.FileName, out var r)) continue;
			if (LocalModelStore.IsDownloaded(m))
			{
				long mb = LocalModelStore.DownloadedBytes(m) / 1048576;
				r.txt.Text = "已下载 " + mb + " MB";
				r.btn.Text = "删除";
				r.btn.BackgroundColor = Color.FromArgb("#EEF2F6");
				r.btn.TextColor = TitleColor;
				r.bar.IsVisible = false;
			}
			else
			{
				long have = LocalModelStore.DownloadedBytes(m);
				r.txt.Text = have > 0 ? ("已下 " + (have / 1048576) + " MB，可继续") : "未下载";
				r.btn.Text = have > 0 ? "继续下载" : "下载";
				r.btn.BackgroundColor = Accent;
				r.btn.TextColor = Colors.White;
				r.bar.IsVisible = have > 0;
			}
		}
		List<string> installed = LocalModelStore.Installed();
		_hint.Text = "模型目录：" + LocalModelStore.Dir + "\n已装 " + installed.Count + " 个模型文件。";
	}

	private async Task ToggleAsync(LocalModelStore.ModelInfo m)
	{
		if (LocalModelStore.IsDownloaded(m))
		{
			bool ok = await DisplayAlert("删除模型", "确定删除 " + m.Name + " ？", "删除", "取消");
			if (!ok) return;
			LocalModelStore.Delete(m);
			Refresh();
			return;
		}

		_cts?.Cancel();
		_cts = new CancellationTokenSource();
		if (_rows.TryGetValue(m.FileName, out var r))
		{
			r.bar.IsVisible = true;
			r.btn.IsEnabled = false;
			r.btn.Text = "下载中…";
		}
		Progress<double> p = new Progress<double>(v =>
		{
			if (!_rows.TryGetValue(m.FileName, out var rr)) return;
			rr.bar.Progress = v;
			rr.txt.Text = (v * 100).ToString("0.0") + "%";
		});
		try
		{
			await LocalModelStore.DownloadAsync(m, p, _cts.Token);
			if (_rows.TryGetValue(m.FileName, out var rr2)) rr2.txt.Text = "下载完成";
		}
		catch (OperationCanceledException)
		{
			if (_rows.TryGetValue(m.FileName, out var rr3)) rr3.txt.Text = "已取消，可继续";
		}
		catch (Exception ex)
		{
			if (_rows.TryGetValue(m.FileName, out var rr4)) rr4.txt.Text = "失败：" + ex.Message;
		}
		finally
		{
			if (_rows.TryGetValue(m.FileName, out var rr5))
			{
				rr5.btn.IsEnabled = true;
				rr5.bar.IsVisible = false;
			}
			Refresh();
		}
	}
}
