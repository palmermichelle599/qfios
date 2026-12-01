using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

/// <summary>
/// 参数选择：三档（基础属性 / 扩展属性 368 / 自定参数 108），虚拟化列表 + 搜索。
///
/// 原版参数选择是一个长文本列表；这里用 CollectionView 虚拟化，
/// 否则 3332 条扩展项一次性铺开会直接卡住。
/// </summary>
public class ParamSelectPage : ContentPage
{
	private const int ModeBase = 0;
	private const int ModeAttr = 1;
	private const int ModeParam = 2;

	private int _mode = ModeBase;
	private readonly List<SelectItem> _all = new List<SelectItem>();
	private readonly Label _head = new Label { FontSize = 13, TextColor = Theme.BodyText };
	private readonly Label _headXy = new Label { FontSize = 12, TextColor = Theme.SubText };
	private readonly SearchBar _search = new SearchBar { Placeholder = "搜索名称…" };
	private readonly CollectionView _list = new CollectionView { SelectionMode = SelectionMode.None };
	private readonly Button[] _tabs = new Button[3];

	public ParamSelectPage()
	{
		Title = "选择参数";
		BackgroundColor = Theme.PageBackground;

		_search.BackgroundColor = Theme.CardBackground;
		_search.Margin = new Thickness(10, 6);
		_search.TextChanged += delegate { ApplyFilter(); };

		_list.BackgroundColor = Theme.CardBackground;
		_list.ItemTemplate = new DataTemplate(RowTemplate);

		VerticalStackLayout top = new VerticalStackLayout { Spacing = 6, Padding = new Thickness(0, 6, 0, 0) };
		top.Children.Add(new Label
		{
			Text = "选择候选参数",
			FontSize = 20,
			FontAttributes = FontAttributes.Bold,
			TextColor = Theme.TitleText,
			Margin = new Thickness(14, 4, 0, 0)
		});
		top.Children.Add(_head);
		_head.Margin = new Thickness(14, 0, 0, 0);
		top.Children.Add(_headXy);
		_headXy.Margin = new Thickness(14, 0, 0, 0);
		top.Children.Add(TabBar());
		top.Children.Add(ActionBar());

		Grid grid = new Grid
		{
			RowDefinitions =
			{
				new RowDefinition { Height = GridLength.Auto },
				new RowDefinition { Height = GridLength.Auto },
				new RowDefinition { Height = GridLength.Star },
				new RowDefinition { Height = GridLength.Auto }
			}
		};
		grid.Add(top, 0, 0);
		grid.Add(_search, 0, 1);
		grid.Add(_list, 0, 2);

		Button ok = new Button
		{
			Text = "确定",
			BackgroundColor = Theme.Primary,
			TextColor = Colors.White,
			CornerRadius = 10,
			HeightRequest = 44,
			Margin = new Thickness(14, 6, 14, 10)
		};
		ok.Clicked += async delegate { await Navigation.PopAsync(); };
		grid.Add(ok, 0, 3);

		Content = grid;

		SwitchMode(ModeBase);
	}

	private View TabBar()
	{
		HorizontalStackLayout bar = new HorizontalStackLayout { Spacing = 8, Margin = new Thickness(14, 2, 14, 2) };
		string[] texts = { "基础属性", "扩展属性 368", "自定参数 108" };
		for (int i = 0; i < 3; i++)
		{
			int captured = i;
			Button b = new Button
			{
				Text = texts[i],
				FontSize = 12,
				CornerRadius = 8,
				HeightRequest = 34,
				Padding = new Thickness(12, 0)
			};
			b.Clicked += delegate { SwitchMode(captured); };
			_tabs[i] = b;
			bar.Children.Add(b);
		}
		return bar;
	}

	private View ActionBar()
	{
		HorizontalStackLayout bar = new HorizontalStackLayout { Spacing = 8, Margin = new Thickness(14, 0, 14, 4) };
		bar.Children.Add(Btn("全选", delegate { SetAll(true); }));
		bar.Children.Add(Btn("反选", delegate { Invert(); }));
		bar.Children.Add(Btn("清空", delegate { SetAll(false); }));
		bar.Children.Add(Btn("默认", delegate { ParamPool.Reset(); ParamPool.SelectedXy.Clear(); Rebuild(); }));
		return bar;
	}

	private Button Btn(string text, EventHandler handler)
	{
		Button b = new Button
		{
			Text = text,
			BackgroundColor = Theme.PrimarySoft,
			TextColor = Theme.PrimaryDark,
			CornerRadius = 8,
			FontSize = 12,
			HeightRequest = 32,
			Padding = new Thickness(12, 0)
		};
		b.Clicked += handler;
		return b;
	}

	private void SwitchMode(int mode)
	{
		_mode = mode;
		for (int i = 0; i < 3; i++)
		{
			bool on = i == mode;
			_tabs[i].BackgroundColor = on ? Theme.Primary : Theme.PrimarySoft;
			_tabs[i].TextColor = on ? Colors.White : Theme.PrimaryDark;
		}
		_search.Text = "";
		Rebuild();
	}

	private void Rebuild()
	{
		_all.Clear();

		if (_mode == ModeBase)
		{
			foreach (ParamPool.Group g in ParamPool.Groups)
			{
				_all.Add(new SelectItem { Name = "— " + g.Name + " —", Header = true });
				foreach (int id in g.Ids)
				{
					string name = MxyEngine.Names[id];
					_all.Add(new SelectItem
					{
						Name = name,
						Id = id,
						IsXy = false,
						Checked = ParamPool.Selected.Contains(id)
					});
				}
			}
		}
		else if (_mode == ModeAttr)
		{
			for (int a = 0; a < XyAttr.Count; a++)
			{
				_all.Add(new SelectItem { Name = "— " + XyAttr.Name(a) + " · 模" + XyAttr.Mo(a) + " —", Header = true });
				for (int p = 0; p < 7; p++)
				{
					int id = a * 7 + p;
					_all.Add(new SelectItem
					{
						Name = XyAttr.AllNames[id],
						Id = id,
						IsXy = true,
						Checked = ParamPool.SelectedXy.Contains(id)
					});
				}
			}
		}
		else
		{
			int baseId = XyAttr.Count * 7;
			for (int q = 0; q < XyAttr.ParamCount; q++)
			{
				_all.Add(new SelectItem { Name = "— " + XyAttr.ParamName(q) + " · 模" + XyAttr.ParamMo(q) + " —", Header = true });
				for (int p = 0; p < 7; p++)
				{
					int id = baseId + q * 7 + p;
					_all.Add(new SelectItem
					{
						Name = XyAttr.AllNames[id],
						Id = id,
						IsXy = true,
						Checked = ParamPool.SelectedXy.Contains(id)
					});
				}
			}
		}

		ApplyFilter();
		UpdateHead();
	}

	private void ApplyFilter()
	{
		string q = (_search.Text ?? "").Trim();
		IEnumerable<SelectItem> data = _all;
		if (!string.IsNullOrEmpty(q))
		{
			data = _all.Where(x => x.Header || x.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
		}
		_list.ItemsSource = data.ToList();
	}

	private void SetAll(bool on)
	{
		if (_mode == ModeBase)
		{
			if (on) foreach (ParamPool.Group g in ParamPool.Groups) foreach (int id in g.Ids) ParamPool.Selected.Add(id);
			else ParamPool.Selected.Clear();
		}
		else if (_mode == ModeAttr)
		{
			if (on) for (int i = 0; i < XyAttr.Count * 7; i++) ParamPool.SelectedXy.Add(i);
			else ParamPool.SelectedXy.Clear();
		}
		else
		{
			int baseId = XyAttr.Count * 7;
			if (on) for (int i = 0; i < XyAttr.ParamCount * 7; i++) ParamPool.SelectedXy.Add(baseId + i);
			else for (int i = 0; i < XyAttr.ParamCount * 7; i++) ParamPool.SelectedXy.Remove(baseId + i);
		}
		Rebuild();
	}

	private void Invert()
	{
		foreach (SelectItem it in _all)
		{
			if (it.Header) continue;
			Toggle(it);
		}
		UpdateHead();
	}

	private void Toggle(SelectItem it)
	{
		bool now = !it.Checked;
		it.Checked = now;
		HashSet<int> set = it.IsXy ? ParamPool.SelectedXy : ParamPool.Selected;
		if (now) set.Add(it.Id);
		else set.Remove(it.Id);
	}

	private void UpdateHead()
	{
		_head.Text = "基础已选 " + ParamPool.Count + " 个 · 可组合 " + ParamPool.ComboCount.ToString("N0") + " 条";
		_headXy.Text = "扩展已选 " + ParamPool.CountXy + " 个（共 3332 条可选）";
	}

	private View RowTemplate()
	{
		Grid g = new Grid
		{
			Padding = new Thickness(14, 9),
			ColumnDefinitions =
			{
				new ColumnDefinition { Width = 26 },
				new ColumnDefinition { Width = GridLength.Star }
			}
		};

		Label mark = new Label { FontSize = 16, TextColor = Theme.Primary, VerticalOptions = LayoutOptions.Center };
		mark.SetBinding(Label.TextProperty, "CheckMark");

		Label name = new Label { FontSize = 14, TextColor = Theme.TitleText, VerticalOptions = LayoutOptions.Center };
		name.SetBinding(Label.TextProperty, "Name");

		g.Add(mark, 0, 0);
		g.Add(name, 1, 0);

		TapGestureRecognizer tap = new TapGestureRecognizer();
		tap.Tapped += delegate
		{
			SelectItem it = (g.BindingContext as SelectItem);
			if (it == null) return;
			if (it.Header) return;
			Toggle(it);
			UpdateHead();
		};
		g.GestureRecognizers.Add(tap);
		return g;
	}
}

public class SelectItem : INotifyPropertyChanged
{
	private bool _checked;

	public string Name { get; set; }
	public bool Header { get; set; }
	public bool IsXy { get; set; }
	public int Id { get; set; }

	public bool Checked
	{
		get { return _checked; }
		set
		{
			if (_checked == value) return;
			_checked = value;
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CheckMark)));
		}
	}

	public string CheckMark
	{
		get
		{
			if (Header) return "";
			return _checked ? "☑" : "☐";
		}
	}

	public event PropertyChangedEventHandler PropertyChanged;
}
