using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

/// <summary>二级目录页：按原版「方案组/各类/&lt;分类&gt;」展示。</summary>
public class FolderPage : ContentPage
{
	private readonly string _prefix;
	private readonly List<string> _folders = new List<string>();
	private readonly CollectionView _list;

	public FolderPage(string title, string prefix)
	{
		Title = title;
		_prefix = prefix;
		BackgroundColor = Color.FromArgb("#EEF4F3");

		_list = new CollectionView
		{
			BackgroundColor = Colors.White,
			ItemTemplate = new DataTemplate(delegate { return Cell(); }),
			SelectionMode = SelectionMode.Single
		};
		_list.SelectionChanged += async delegate
		{
			string folder = _list.SelectedItem as string;
			_list.SelectedItem = null;
			if (folder != null)
			{
				await Navigation.PushAsync(new ListPage(folder, _prefix + "/" + folder, true));
			}
		};
		Content = _list;
	}

	private static View Cell()
	{
		Grid g = new Grid
		{
			Padding = new Thickness(16, 14),
			ColumnDefinitions =
			{
				new ColumnDefinition { Width = 30 },
				new ColumnDefinition { Width = GridLength.Star },
				new ColumnDefinition { Width = 14 }
			}
		};
		g.Add(new Label { Text = "📁", FontSize = 18, VerticalOptions = LayoutOptions.Center }, 0, 0);
		Label name = new Label { FontSize = 15, TextColor = Color.FromArgb("#1F2A36"), VerticalOptions = LayoutOptions.Center };
		name.SetBinding(Label.TextProperty, ".");
		g.Add(name, 1, 0);
		g.Add(new Label { Text = "›", FontSize = 20, TextColor = Color.FromArgb("#B8C4D2"), VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.End }, 2, 0);
		return g;
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		if (_folders.Count > 0)
		{
			return;
		}
		try
		{
			List<HpgItem> all = await HpgData.GetAllAsync();
			_folders.AddRange(all
				.Select((HpgItem x) => (x.Rel ?? "").Replace('\\', '/'))
				.Where((string r) => r.StartsWith(_prefix + "/", StringComparison.Ordinal))
				.Select((string r) => r.Substring(_prefix.Length + 1))
				.Where((string r) => r.Contains('/'))
				.Select((string r) => r.Split('/')[0])
				.Distinct()
				.OrderBy((string s) => s));
			_list.ItemsSource = _folders.ToList();
		}
		catch (Exception ex)
		{
			await DisplayAlertAsync("读取失败", ex.Message, "好");
		}
	}
}
