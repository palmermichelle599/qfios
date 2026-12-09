using System;
using System.CodeDom.Compiler;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Xml;
using CommunityToolkit.Mvvm.ComponentModel;
using MauiIcons.Core;
using MauiIcons.Core.Base;
using MauiIcons.Material;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml;
using Microsoft.Maui.Controls.Xaml.Internals;
using Microsoft.Maui.Graphics;
using QFApp.Services.HeCai.mvcs.model.enums.tm_tool;
using QFApp.Services.HeCai.mvcs.model.tm_tool;
using QFApp.Services.HeCai.mvcs.view.componts;
using QFApp.Services.HeCai.mvcs.view.componts.tm_tool;
using QFApp.Services.HeCai.mvcs.view.componts.tm_tool.tool_mode;
using QFApp.Services.HeCai.utils;

using QFApp.Services.HeCai;
namespace QFApp.Pages.HeCai;

[XamlFilePath("mvcs\\view\\pages\\MainPage.xaml")]
public class MainPage : ContentPage
{
	public static readonly BindableProperty LoadingProperty = BindableProperty.Create("Loading", typeof(bool), typeof(MainPage), (object)false, (BindingMode)1);

	private CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();

	// 三种工具模式的入口按钮：原来藏在标题栏的「工具 » 挑码模式」下拉里，
	// 用户看不到也懒得点，改成一进页面就平铺在顶部、横排三颗大按钮。
	private static readonly ToolModeEnum[] ToolModeValues = new ToolModeEnum[3]
	{
		ToolModeEnum.挑码,
		ToolModeEnum.统计器,
		ToolModeEnum.筛选
	};

	private static readonly string[] ToolModeTexts = new string[3] { "挑码模式", "统计器模式", "筛选模式" };

	private readonly Button[] toolModeButtons = new Button[3];

	[GeneratedCode("Microsoft.Maui.Controls.SourceGen", "1.0.0.0")]
	private ContentPage me;

	[GeneratedCode("Microsoft.Maui.Controls.SourceGen", "1.0.0.0")]
	private Grid toolBox;

	public Lazy<ObservableCollection<SelectedInfo<uint>>> CategoryNumForTongJiList { get; } = new Lazy<ObservableCollection<SelectedInfo<uint>>>();

	public bool Loading
	{
		get
		{
			return (bool)GetValue(LoadingProperty);
		}
		set
		{
			SetValue(LoadingProperty, (object)value);
		}
	}

	public MainPage()
	{
		InitializeComponent();
	}

	private void ContentPage_Loaded(object sender, EventArgs e)
	{
		SingleInstance<ToolModeFactory>.Instance.ToolBox = toolBox;
		reloadFroToolMode();
		UpdateToolModeButtons();
		((ObservableObject)SettingOption.Instance).PropertyChanged += Instance_PropertyChanged;
	}

	private void Instance_PropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == "ToolMode")
		{
			reloadFroToolMode();
			UpdateToolModeButtons();
		}
	}

	private async void handlerToAboutPage(object sender, TappedEventArgs e)
	{
		await HeCaiNav.GoAsync("MoreMenu");
	}

	private void reloadFroToolMode()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		ToolModeEnum toolMode = SettingOption.Instance.ToolMode;
		SingleInstance<ToolModeFactory>.Instance.ShowTool(toolMode);
	}

	/// <summary>
	/// 顶部「挑码模式 / 统计器模式 / 筛选模式」三颗平铺按钮。
	/// 横排等分一行三个，每颗最小高度 44（实际 52），点了直接切模式，
	/// 不再需要先展开「工具」下拉。
	/// </summary>
	private Grid CreateToolModeBar()
	{
		Grid bar = new Grid
		{
			Margin = new Thickness(10.0, 6.0, 10.0, 6.0),
			ColumnSpacing = 8.0,
			HorizontalOptions = LayoutOptions.Fill,
			VerticalOptions = LayoutOptions.Center,
			MaximumWidthRequest = 800.0
		};
		for (int i = 0; i < 3; i++)
		{
			bar.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
			ToolModeEnum mode = ToolModeValues[i];
			Button button = new Button
			{
				Text = ToolModeTexts[i],
				FontSize = 16.0,
				FontAttributes = FontAttributes.Bold,
				HeightRequest = 52.0,
				MinimumHeightRequest = 44.0,
				CornerRadius = 10,
				BorderWidth = 1,
				Padding = new Thickness(2.0, 0.0),
				LineBreakMode = LineBreakMode.NoWrap,
				HorizontalOptions = LayoutOptions.Fill,
				VerticalOptions = LayoutOptions.Center
			};
			button.Clicked += (sender, args) => SelectToolMode(mode);
			Grid.SetColumn(button, i);
			bar.Children.Add(button);
			toolModeButtons[i] = button;
		}
		UpdateToolModeButtons();
		return bar;
	}

	private void SelectToolMode(ToolModeEnum mode)
	{
		if (SettingOption.Instance.ToolMode == mode)
		{
			UpdateToolModeButtons();
			return;
		}
		SettingOption.Instance.ToolMode = mode;
		UpdateToolModeButtons();
	}

	private void UpdateToolModeButtons()
	{
		ToolModeEnum current = SettingOption.Instance.ToolMode;
		for (int i = 0; i < toolModeButtons.Length; i++)
		{
			Button button = toolModeButtons[i];
			if (button == null)
			{
				continue;
			}
			bool selected = ToolModeValues[i] == current;
			button.BackgroundColor = selected ? Colors.YellowGreen : Color.FromArgb("#2E2D2D");
			button.TextColor = selected ? Colors.Black : Colors.White;
			button.BorderColor = selected ? Colors.YellowGreen : Color.FromArgb("#5A5A5A");
		}
	}

	private void TapGestureRecognizer_Tapped(object sender, TappedEventArgs e)
	{
	}

	private async void handlerRouteNotePage(object sender, TappedEventArgs e)
	{
		await HeCaiNav.GoAsync("NotePage");
	}

	private async void handlerRouteLotteryResultPage(object sender, TappedEventArgs e)
	{
		await HeCaiNav.GoAsync("LotteryTypeListPage");
	}

	[GeneratedCode("Microsoft.Maui.Controls.SourceGen", "1.0.0.0")]
	[MemberNotNull("me")]
	[MemberNotNull("toolBox")]
	private void InitializeComponent()
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Expected Obj, but got Unknown
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Expected Obj, but got Unknown
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Expected Obj, but got Unknown
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		//IL_0019: Expected Obj, but got Unknown
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_0020: Expected Obj, but got Unknown
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Expected Obj, but got Unknown
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_002e: Expected Obj, but got Unknown
		//IL_002e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Expected Obj, but got Unknown
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		//IL_003c: Expected Obj, but got Unknown
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Expected Obj, but got Unknown
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_004a: Expected Obj, but got Unknown
		//IL_004a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Expected Obj, but got Unknown
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_0058: Expected Obj, but got Unknown
		//IL_0058: Unknown result type (might be due to invalid IL or missing references)
		//IL_005f: Expected Obj, but got Unknown
		//IL_005f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0066: Expected Obj, but got Unknown
		//IL_0066: Unknown result type (might be due to invalid IL or missing references)
		//IL_006d: Expected Obj, but got Unknown
		//IL_0074: Unknown result type (might be due to invalid IL or missing references)
		//IL_007b: Expected Obj, but got Unknown
		//IL_007b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0082: Expected Obj, but got Unknown
		//IL_0082: Unknown result type (might be due to invalid IL or missing references)
		//IL_0089: Expected Obj, but got Unknown
		//IL_0089: Unknown result type (might be due to invalid IL or missing references)
		//IL_0090: Expected Obj, but got Unknown
		//IL_0090: Unknown result type (might be due to invalid IL or missing references)
		//IL_0097: Expected Obj, but got Unknown
		//IL_0097: Unknown result type (might be due to invalid IL or missing references)
		//IL_009e: Expected Obj, but got Unknown
		//IL_009e: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a5: Expected Obj, but got Unknown
		//IL_00a5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ac: Expected Obj, but got Unknown
		//IL_00b9: Unknown result type (might be due to invalid IL or missing references)
		//IL_0223: Unknown result type (might be due to invalid IL or missing references)
		//IL_022d: Expected Obj, but got Unknown
		//IL_0228: Unknown result type (might be due to invalid IL or missing references)
		//IL_0232: Expected Obj, but got Unknown
		//IL_0273: Unknown result type (might be due to invalid IL or missing references)
		//IL_0278: Unknown result type (might be due to invalid IL or missing references)
		//IL_027e: Expected Obj, but got Unknown
		//IL_0280: Unknown result type (might be due to invalid IL or missing references)
		//IL_0285: Unknown result type (might be due to invalid IL or missing references)
		//IL_028b: Expected Obj, but got Unknown
		//IL_028d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0292: Unknown result type (might be due to invalid IL or missing references)
		//IL_0298: Expected Obj, but got Unknown
		//IL_0298: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a2: Expected Obj, but got Unknown
		//IL_02cd: Unknown result type (might be due to invalid IL or missing references)
		//IL_02eb: Unknown result type (might be due to invalid IL or missing references)
		//IL_02f0: Unknown result type (might be due to invalid IL or missing references)
		//IL_02f6: Expected Obj, but got Unknown
		//IL_02f8: Unknown result type (might be due to invalid IL or missing references)
		//IL_02fd: Unknown result type (might be due to invalid IL or missing references)
		//IL_0303: Expected Obj, but got Unknown
		//IL_0305: Unknown result type (might be due to invalid IL or missing references)
		//IL_030a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0310: Expected Obj, but got Unknown
		//IL_0310: Unknown result type (might be due to invalid IL or missing references)
		//IL_031a: Expected Obj, but got Unknown
		//IL_0357: Unknown result type (might be due to invalid IL or missing references)
		//IL_036d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0393: Unknown result type (might be due to invalid IL or missing references)
		//IL_0398: Unknown result type (might be due to invalid IL or missing references)
		//IL_03aa: Unknown result type (might be due to invalid IL or missing references)
		//IL_03b4: Expected Obj, but got Unknown
		//IL_03b4: Unknown result type (might be due to invalid IL or missing references)
		//IL_03c3: Unknown result type (might be due to invalid IL or missing references)
		//IL_03cd: Expected Obj, but got Unknown
		//IL_03c8: Unknown result type (might be due to invalid IL or missing references)
		//IL_03d2: Expected Obj, but got Unknown
		//IL_03d7: Expected Obj, but got Unknown
		//IL_04af: Unknown result type (might be due to invalid IL or missing references)
		//IL_04e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_0555: Unknown result type (might be due to invalid IL or missing references)
		//IL_056b: Unknown result type (might be due to invalid IL or missing references)
		//IL_05d7: Unknown result type (might be due to invalid IL or missing references)
		//IL_05dc: Unknown result type (might be due to invalid IL or missing references)
		//IL_05ee: Unknown result type (might be due to invalid IL or missing references)
		//IL_05f8: Expected Obj, but got Unknown
		//IL_05fd: Expected Obj, but got Unknown
		//IL_0779: Unknown result type (might be due to invalid IL or missing references)
		//IL_077e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0790: Unknown result type (might be due to invalid IL or missing references)
		//IL_079a: Expected Obj, but got Unknown
		//IL_079a: Unknown result type (might be due to invalid IL or missing references)
		//IL_07a9: Unknown result type (might be due to invalid IL or missing references)
		//IL_07b3: Expected Obj, but got Unknown
		//IL_07ae: Unknown result type (might be due to invalid IL or missing references)
		//IL_07b8: Expected Obj, but got Unknown
		//IL_07bd: Expected Obj, but got Unknown
		//IL_07e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_084a: Unknown result type (might be due to invalid IL or missing references)
		//IL_084f: Unknown result type (might be due to invalid IL or missing references)
		//IL_085a: Unknown result type (might be due to invalid IL or missing references)
		//IL_085f: Unknown result type (might be due to invalid IL or missing references)
		//IL_086f: Unknown result type (might be due to invalid IL or missing references)
		//IL_087f: Unknown result type (might be due to invalid IL or missing references)
		//IL_088f: Unknown result type (might be due to invalid IL or missing references)
		//IL_089f: Unknown result type (might be due to invalid IL or missing references)
		//IL_08af: Unknown result type (might be due to invalid IL or missing references)
		//IL_08bf: Unknown result type (might be due to invalid IL or missing references)
		//IL_08e3: Expected Obj, but got Unknown
		//IL_08de: Unknown result type (might be due to invalid IL or missing references)
		//IL_08e8: Expected Obj, but got Unknown
		//IL_08ed: Expected Obj, but got Unknown
		//IL_0904: Unknown result type (might be due to invalid IL or missing references)
		//IL_091a: Unknown result type (might be due to invalid IL or missing references)
		//IL_095b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0960: Unknown result type (might be due to invalid IL or missing references)
		//IL_0972: Unknown result type (might be due to invalid IL or missing references)
		//IL_097c: Expected Obj, but got Unknown
		//IL_0981: Expected Obj, but got Unknown
		//IL_09fc: Unknown result type (might be due to invalid IL or missing references)
		BackButtonBehavior val = new BackButtonBehavior();
		OnIdiomExtension val2 = new OnIdiomExtension();
		TapGestureRecognizer val3 = new TapGestureRecognizer();
		Image val4 = new Image();
		PickerToolNumMode val6 = new PickerToolNumMode();
		HorizontalStackLayout val7 = new HorizontalStackLayout();
		MaterialExtension val8 = new MaterialExtension();
		TapGestureRecognizer val9 = new TapGestureRecognizer();
		Image val10 = new Image();
		TapGestureRecognizer val11 = new TapGestureRecognizer();
		Image val12 = new Image();
		HorizontalStackLayout val13 = new HorizontalStackLayout();
		Grid val14 = new Grid();
		OnIdiomExtension val15 = new OnIdiomExtension();
		Grid val16 = new Grid();
		MyGlobalData instance = MyGlobalData.Instance;
		BindingExtension val17 = new BindingExtension();
		MaterialExtension val18 = new MaterialExtension();
		Image val19 = new Image();
		Label val20 = new Label();
		VerticalStackLayout val21 = new VerticalStackLayout();
		NavigationBarView val22 = new NavigationBarView();
		Grid val23 = new Grid();
		Grid val24 = new Grid();
		MainPage mainPage;
		NameScope val25 = (NameScope)(((object)NameScope.GetNameScope((BindableObject)(object)(mainPage = this))) ?? ((object)new NameScope()));
		NameScope.SetNameScope((BindableObject)(object)mainPage, (INameScope)(object)val25);
		((INameScope)val25).RegisterName("me", (object)mainPage);
		if (((Element)mainPage).StyleId == null)
		{
			((Element)mainPage).StyleId = "me";
		}
		((Element)val24).transientNamescope = (INameScope)(object)val25;
		((Element)val23).transientNamescope = (INameScope)(object)val25;
		((Element)val14).transientNamescope = (INameScope)(object)val25;
		((Element)val4).transientNamescope = (INameScope)(object)val25;
		((Element)val3).transientNamescope = (INameScope)(object)val25;
		((Element)val7).transientNamescope = (INameScope)(object)val25;
		((Element)val6).transientNamescope = (INameScope)(object)val25;
		((Element)val13).transientNamescope = (INameScope)(object)val25;
		((Element)val10).transientNamescope = (INameScope)(object)val25;
		((Element)val9).transientNamescope = (INameScope)(object)val25;
		((Element)val12).transientNamescope = (INameScope)(object)val25;
		((Element)val11).transientNamescope = (INameScope)(object)val25;
		((Element)val16).transientNamescope = (INameScope)(object)val25;
		((INameScope)val25).RegisterName("toolBox", (object)val16);
		if (((Element)val16).StyleId == null)
		{
			((Element)val16).StyleId = "toolBox";
		}
		((Element)val21).transientNamescope = (INameScope)(object)val25;
		((Element)val19).transientNamescope = (INameScope)(object)val25;
		((Element)val20).transientNamescope = (INameScope)(object)val25;
		((Element)val22).transientNamescope = (INameScope)(object)val25;
		me = (ContentPage)(object)mainPage;
		toolBox = val16;
		((BindableObject)mainPage).SetValue(ContentPage.HideSoftInputOnTappedProperty, (object)true);
		((BindableObject)mainPage).SetValue(Shell.NavBarIsVisibleProperty, (object)false);
		((BindableObject)mainPage).SetValue(Shell.PresentationModeProperty, (object)(PresentationMode)2);
		((BindableObject)mainPage).SetValue(Page.TitleProperty, (object)"Main");
		((BindableObject)mainPage).SetValue(VisualElement.BackgroundProperty, (object)new SolidColorBrush(new Color(32f / 255f, 31f / 255f, 31f / 255f, 1f)));
		((VisualElement)mainPage).Loaded += mainPage.ContentPage_Loaded;
		((BindableObject)val).SetValue(BackButtonBehavior.IsVisibleProperty, (object)false);
		((BindableObject)mainPage).SetValue(Shell.BackButtonBehaviorProperty, (object)val);
		((BindableObject)val23).SetValue(Grid.RowDefinitionsProperty, (object)new RowDefinitionCollection(new RowDefinition[4]
		{
			new RowDefinition(GridLength.Auto),
			new RowDefinition(GridLength.Auto),
			new RowDefinition(GridLength.Star),
			new RowDefinition(GridLength.Auto)
		}));
		((BindableObject)val23).SetValue(View.MarginProperty, (object)new Thickness(0.0, 0.0, 0.0, 0.0));
		((BindableObject)val14).SetValue(Grid.ColumnDefinitionsProperty, (object)new ColumnDefinitionCollection(new ColumnDefinition[3]
		{
			new ColumnDefinition(GridLength.Auto),
			new ColumnDefinition(GridLength.Star),
			new ColumnDefinition(GridLength.Auto)
		}));
		((BindableObject)val14).SetValue(Grid.RowProperty, (object)0);
		((BindableObject)val14).SetValue(View.MarginProperty, (object)new Thickness(10.0, 0.0, 10.0, 0.0));
		((BindableObject)val14).SetValue(View.HorizontalOptionsProperty, (object)LayoutOptions.Fill);
		val2.Default = "True";
		val2.Desktop = "False";
		XamlServiceProvider val26 = new XamlServiceProvider();
		val26.Add(typeof(IProvideValueTarget), (object)new ValueTargetProvider((object)val14, (object)VisualElement.IsVisibleProperty));
		val26.Add(typeof(IXmlLineInfoProvider), (object)new XmlLineInfoProvider((IXmlLineInfo)new XmlLineInfo(27, 19)));
		object obj = ((IMarkupExtension)val2).ProvideValue((IServiceProvider)val26);
		((BindableObject)val14).SetValue(VisualElement.IsVisibleProperty, (obj == null || !typeof(BindingBase).IsAssignableFrom(obj.GetType())) ? ((object)(bool)obj) : obj);
		((BindableObject)val4).SetValue(Image.SourceProperty, (object)ImageSource.FromFile("menu.png"));
		((BindableObject)val4).SetValue(VisualElement.BackgroundProperty, (object)Brush.Transparent);
		((BindableObject)val4).SetValue(VisualElement.WidthRequestProperty, (object)25.0);
		((BindableObject)val4).SetValue(VisualElement.HeightRequestProperty, (object)25.0);
		val3.Tapped += mainPage.handlerToAboutPage;
		((View)val4).GestureRecognizers.Add((IGestureRecognizer)(object)val3);
		((Layout)val14).Children.Add((IView)(object)val4);
		((BindableObject)val7).SetValue(Grid.ColumnProperty, (object)1);
		((BindableObject)val7).SetValue(View.HorizontalOptionsProperty, (object)LayoutOptions.Center);
		((BindableObject)val7).SetValue(View.MarginProperty, (object)new Thickness(10.0, 0.0, 0.0, 0.0));
		((BindableObject)val7).SetValue(StackBase.SpacingProperty, (object)10.0);
		((Layout)val7).Children.Add((IView)(object)val6);
		((Layout)val14).Children.Add((IView)(object)val7);
		((BindableObject)val13).SetValue(Grid.ColumnProperty, (object)2);
		((BindableObject)val13).SetValue(View.HorizontalOptionsProperty, (object)LayoutOptions.End);
		((BindableObject)val13).SetValue(View.VerticalOptionsProperty, (object)LayoutOptions.Center);
		((BindableObject)val13).SetValue(StackBase.SpacingProperty, (object)15.0);
		((BindableObject)val8).SetValue(BaseIconExtension<MaterialIcons>.IconProperty, (object)(MaterialIcons)701);
		((BindableObject)val8).SetValue(BaseIcon.IconColorProperty, (object)Colors.YellowGreen);
		((BindableObject)val8).SetValue(BaseIcon.IconSizeProperty, (object)20.0);
		XamlServiceProvider val27 = new XamlServiceProvider();
		val27.Add(typeof(IProvideValueTarget), (object)new ValueTargetProvider((object)val10, (object)Image.SourceProperty));
		BindingBase val28 = ((IMarkupExtension<BindingBase>)(object)val8).ProvideValue((IServiceProvider)val27);
		((BindableObject)val10).SetBinding(Image.SourceProperty, val28);
		((BindableObject)val10).SetValue(Image.AspectProperty, (object)(Aspect)0);
		((BindableObject)val10).SetValue(VisualElement.BackgroundProperty, (object)Brush.Transparent);
		((BindableObject)val10).SetValue(VisualElement.WidthRequestProperty, (object)25.0);
		((BindableObject)val10).SetValue(VisualElement.HeightRequestProperty, (object)25.0);
		val9.Tapped += mainPage.handlerRouteNotePage;
		((View)val10).GestureRecognizers.Add((IGestureRecognizer)(object)val9);
		((Layout)val13).Children.Add((IView)(object)val10);
		((BindableObject)val12).SetValue(Image.SourceProperty, (object)ImageSource.FromFile("lottery.png"));
		((BindableObject)val12).SetValue(Image.AspectProperty, (object)(Aspect)0);
		((BindableObject)val12).SetValue(VisualElement.BackgroundProperty, (object)Brush.Transparent);
		((BindableObject)val12).SetValue(VisualElement.WidthRequestProperty, (object)25.0);
		((BindableObject)val12).SetValue(VisualElement.HeightRequestProperty, (object)25.0);
		val11.Tapped += mainPage.handlerRouteLotteryResultPage;
		((View)val12).GestureRecognizers.Add((IGestureRecognizer)(object)val11);
		((Layout)val13).Children.Add((IView)(object)val12);
		((Layout)val14).Children.Add((IView)(object)val13);
		((Layout)val23).Children.Add((IView)(object)val14);
		Grid toolModeBar = CreateToolModeBar();
		((BindableObject)toolModeBar).SetValue(Grid.RowProperty, (object)1);
		((Layout)val23).Children.Add((IView)(object)toolModeBar);
		((BindableObject)val16).SetValue(Grid.RowProperty, (object)2);
		val15.Default = "0,0,0,0";
		val15.Desktop = "0,20,0,0";
		XamlServiceProvider val29 = new XamlServiceProvider();
		val29.Add(typeof(IProvideValueTarget), (object)new ValueTargetProvider((object)val16, (object)View.MarginProperty));
		val29.Add(typeof(IXmlLineInfoProvider), (object)new XmlLineInfoProvider((IXmlLineInfo)new XmlLineInfo(57, 52)));
		object obj2 = ((IMarkupExtension)val15).ProvideValue((IServiceProvider)val29);
		((BindableObject)val16).SetValue(View.MarginProperty, (obj2 == null || !typeof(BindingBase).IsAssignableFrom(obj2.GetType())) ? ((object)(Thickness)obj2) : obj2);
		((BindableObject)val16).SetValue(VisualElement.MaximumWidthRequestProperty, (object)800.0);
		((Layout)val23).Children.Add((IView)(object)val16);
		((BindableObject)val21).SetValue(Grid.RowProperty, (object)2);
		val17.Source = instance;
		val17.Path = "ToolModeChanging";
		XamlServiceProvider val30 = new XamlServiceProvider();
		Type? typeFromHandle = typeof(IXamlTypeResolver);
		XmlNamespaceResolver val31 = new XmlNamespaceResolver();
		val31.Add("", "http://schemas.microsoft.com/dotnet/2021/maui");
		val31.Add("x", "http://schemas.microsoft.com/winfx/2009/xaml");
		val31.Add("QFApp.Services.HeCai", "clr-namespace:QFApp.Services.HeCai.mvcs.view.componts;assembly=QFApp");
		val31.Add("tmToolComponents", "clr-namespace:QFApp.Services.HeCai.mvcs.view.componts.tm_tool;assembly=QFApp");
		val31.Add("mi", "http://www.aathifmahir.com/dotnet/2022/maui/icons");
		val31.Add("model", "clr-namespace:QFApp.Services.HeCai.mvcs.model.tm_tool;assembly=QFApp");
		val31.Add("controller", "clr-namespace:QFApp.Services.HeCai.mvcs.controller.tm_tool;assembly=QFApp");
		val30.Add(typeFromHandle, (object)new XamlTypeResolver((IXmlNamespaceResolver)val31, typeof(MainPage).Assembly));
		BindingBase val32 = ((IMarkupExtension<BindingBase>)(object)val17).ProvideValue((IServiceProvider)val30);
		((BindableObject)val21).SetBinding(VisualElement.IsVisibleProperty, val32);
		((BindableObject)val21).SetValue(View.VerticalOptionsProperty, (object)LayoutOptions.Center);
		((BindableObject)val19).SetValue(View.HorizontalOptionsProperty, (object)LayoutOptions.Center);
		((BindableObject)val18).SetValue(BaseIconExtension<MaterialIcons>.IconProperty, (object)(MaterialIcons)386);
		((BindableObject)val18).SetValue(BaseIcon.IconSizeProperty, (object)40.0);
		XamlServiceProvider val33 = new XamlServiceProvider();
		val33.Add(typeof(IProvideValueTarget), (object)new ValueTargetProvider((object)val19, (object)Image.SourceProperty));
		BindingBase val34 = ((IMarkupExtension<BindingBase>)(object)val18).ProvideValue((IServiceProvider)val33);
		((BindableObject)val19).SetBinding(Image.SourceProperty, val34);
		((BindableObject)val19).SetValue(VisualElement.HeightRequestProperty, (object)40.0);
		((BindableObject)val19).SetValue(VisualElement.WidthRequestProperty, (object)40.0);
		((Layout)val21).Children.Add((IView)(object)val19);
		((BindableObject)val20).SetValue(Label.TextProperty, (object)"模式正在切换");
		((BindableObject)val20).SetValue(Label.TextColorProperty, (object)Colors.White);
		((BindableObject)val20).SetValue(View.HorizontalOptionsProperty, (object)LayoutOptions.Center);
		((BindableObject)val20).SetValue(Label.HorizontalTextAlignmentProperty, (object)(TextAlignment)1);
		((BindableObject)val20).SetValue(Label.VerticalTextAlignmentProperty, (object)(TextAlignment)1);
		((BindableObject)val20).SetValue(Label.FontSizeProperty, (object)16.0);
		((Layout)val21).Children.Add((IView)(object)val20);
		((Layout)val23).Children.Add((IView)(object)val21);
		((BindableObject)val22).SetValue(Grid.RowProperty, (object)3);
		((Layout)val23).Children.Add((IView)(object)val22);
		((Layout)val24).Children.Add((IView)(object)val23);
		((BindableObject)mainPage).SetValue(ContentPage.ContentProperty, (object)val24);
	}
}
