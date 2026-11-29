using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

public class ListPage : ContentPage
{
	private readonly string[] _groups;
	private readonly List<HpgItem> _all = new List<HpgItem>();
	private readonly CollectionView _list;
	private readonly SearchBar _search;

	public ListPage(string title, params string[] groups)
	{
		Title = title;
		_groups = groups;
		BackgroundColor = Color.FromArgb("#F6F2EA");

		_search = new SearchBar { Placeholder = "搜索名称…", Margin = new Thickness(10, 6) };
		_search.TextChanged += delegate { ApplyFilter(); };

		_list = new CollectionView
		{
			ItemTemplate = new DataTemplate(delegate
			{
				Label name = new Label { FontSize = 15, TextColor = Color.FromArgb("#3A2E2A") };
				name.SetBinding(Label.TextProperty, "Name");
				Label size = new Label { FontSize = 11, TextColor = Color.FromArgb("#9A8F80") };
				VerticalStackLayout cell = new VerticalStackLayout { Padding = new Thickness(14, 10), Spacing = 2 };
				cell.Children.Add(name);
				cell.Children.Add(size);
				return new ViewCell { View = cell };
			}),
			SelectionMode = SelectionMode.Single
		};
		_list.SelectionChanged += async delegate
		{
			HpgItem item = _list.SelectedItem as HpgItem;
			_list.SelectedItem = null;
			if (item != null && Navigation != null)
			{
				await Navigation.PushAsync(new TextPage(item));
			}
		};

		Grid grid = new Grid
		{
			RowDefinitions =
			{
				new RowDefinition { Height = GridLength.Auto },
				new RowDefinition { Height = GridLength.Star }
			}
		};
		grid.Add(_search, 0, 0);
		grid.Add(_list, 0, 1);
		Content = grid;
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		if (_all.Count == 0)
		{
			_all.AddRange(await HpgData.GetGroupAsync(_groups));
			ApplyFilter();
		}
	}

	private void ApplyFilter()
	{
		string q = (_search.Text ?? "").Trim();
		IEnumerable<HpgItem> data = string.IsNullOrEmpty(q)
			? _all
			: _all.Where((HpgItem x) => x.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
		_list.ItemsSource = data.ToList();
	}
}
