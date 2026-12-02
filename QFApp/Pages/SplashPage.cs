using System;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;

namespace QFApp.Pages;

/// <summary>
/// 启动画面：红/蓝/绿三个圆点向中间合拢，合成三色球，再淡入主界面。
/// 同时 Info.plist 里配了 UILaunchScreen（splash_ball.png），所以冷启动也不是黑屏。
/// </summary>
public class SplashPage : ContentPage
{
	private readonly BoxView _red;
	private readonly BoxView _blue;
	private readonly BoxView _green;
	private readonly Image _ball;
	private bool _started;

	public SplashPage()
	{
		BackgroundColor = Colors.White;

		_ball = new Image
		{
			Source = ImageSource.FromFile("splash_ball.png"),
			WidthRequest = 190,
			HeightRequest = 190,
			Opacity = 0,
			Scale = 0.92,
			HorizontalOptions = LayoutOptions.Center,
			VerticalOptions = LayoutOptions.Center
		};

		_red = Dot(Color.FromArgb("#E23A3A"), -118, -86);
		_blue = Dot(Color.FromArgb("#2F4FBF"), 118, -86);
		_green = Dot(Color.FromArgb("#1BA36B"), 0, 112);

		Grid stack = new Grid();
		stack.Children.Add(_red);
		stack.Children.Add(_blue);
		stack.Children.Add(_green);
		stack.Children.Add(_ball);

		VerticalStackLayout root = new VerticalStackLayout
		{
			Spacing = 6,
			VerticalOptions = LayoutOptions.Center,
			HorizontalOptions = LayoutOptions.Center
		};
		root.Children.Add(new Grid { HeightRequest = 220, WidthRequest = 220, Children = { stack } });
		root.Children.Add(new Label
		{
			Text = "小波逍遥",
			FontSize = 20,
			FontAttributes = FontAttributes.Bold,
			TextColor = Color.FromArgb("#17786C"),
			HorizontalOptions = LayoutOptions.Center,
			Margin = new Thickness(0, 6, 0, 0)
		});
		Content = root;
	}

	private static BoxView Dot(Color c, double tx, double ty)
	{
		return new BoxView
		{
			Color = c,
			WidthRequest = 74,
			HeightRequest = 74,
			CornerRadius = 37,
			HorizontalOptions = LayoutOptions.Center,
			VerticalOptions = LayoutOptions.Center,
			TranslationX = tx,
			TranslationY = ty,
			Opacity = 0.95
		};
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		if (_started) return;
		_started = true;
		try
		{
			await Task.WhenAll(
				_red.TranslateTo(0, 0, 620, Easing.CubicIn),
				_blue.TranslateTo(0, 0, 620, Easing.CubicIn),
				_green.TranslateTo(0, 0, 620, Easing.CubicIn));
			await Task.WhenAll(_red.FadeTo(0, 140), _blue.FadeTo(0, 140), _green.FadeTo(0, 140));
			await _ball.FadeTo(1, 220);
			await _ball.ScaleTo(1.0, 180, Easing.CubicOut);
			await Task.Delay(450);
		}
		catch
		{
		}
		try
		{
			if (Application.Current != null && Application.Current.Windows.Count > 0)
			{
				Application.Current.Windows[0].Page = new MainTabs();
			}
		}
		catch
		{
			if (Application.Current != null && Application.Current.Windows.Count > 0)
			{
				Application.Current.Windows[0].Page = new MainTabs();
			}
		}
	}
}
