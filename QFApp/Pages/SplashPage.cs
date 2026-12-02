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
	private readonly Image _red;
	private readonly Image _blue;
	private readonly Image _green;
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

		_red = Piece("splash_red.png", 40, 210);
		_blue = Piece("splash_blue.png", 210, -150);
		_green = Piece("splash_green.png", -215, 40);
		_red.Rotation = 140;
		_blue.Rotation = -170;
		_green.Rotation = 150;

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
			Text = "数据大师",
			FontSize = 20,
			FontAttributes = FontAttributes.Bold,
			TextColor = Color.FromArgb("#17786C"),
			HorizontalOptions = LayoutOptions.Center,
			Margin = new Thickness(0, 6, 0, 0)
		});
		Grid page = new Grid();
		page.Children.Add(root);
		page.Children.Add(new Label
		{
			Text = "数据大师启动中…",
			FontSize = 13,
			TextColor = Color.FromArgb("#8A97A5"),
			HorizontalOptions = LayoutOptions.Center,
			VerticalOptions = LayoutOptions.End,
			Margin = new Thickness(0, 0, 0, 64)
		});
		Content = page;
	}

	private static Image Piece(string file, double tx, double ty)
	{
		return new Image
		{
			Source = ImageSource.FromFile(file),
			WidthRequest = 190,
			HeightRequest = 190,
			HorizontalOptions = LayoutOptions.Center,
			VerticalOptions = LayoutOptions.Center,
			TranslationX = tx,
			TranslationY = ty,
			Scale = 0.92,
			Opacity = 0.98
		};
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		if (_started) return;
		_started = true;
		try
		{
			// 像 Win7 开机那样：三块带旋转、沿着弧线慢慢收拢，最后合成一个球
			_ball.Opacity = 0;
			await Task.WhenAll(
				_green.TranslateTo(-60, 30, 520, Easing.CubicOut),
				_blue.TranslateTo(50, -40, 520, Easing.CubicOut),
				_red.TranslateTo(-20, 60, 520, Easing.CubicOut));
			await Task.WhenAll(
				_green.TranslateTo(0, 0, 900, Easing.CubicInOut),
				_blue.TranslateTo(0, 0, 900, Easing.CubicInOut),
				_red.TranslateTo(0, 0, 900, Easing.CubicInOut),
				_green.RotateTo(0, 900, Easing.CubicInOut),
				_blue.RotateTo(0, 900, Easing.CubicInOut),
				_red.RotateTo(0, 900, Easing.CubicInOut));
			await Task.WhenAll(
				_green.ScaleTo(1.05, 260, Easing.CubicOut),
				_blue.ScaleTo(1.05, 260, Easing.CubicOut),
				_red.ScaleTo(1.05, 260, Easing.CubicOut));
			// 合成：三块淡出、完整球淡入，再轻轻弹一下
			await Task.WhenAll(_red.FadeTo(0, 300), _blue.FadeTo(0, 300), _green.FadeTo(0, 300), _ball.FadeTo(1, 300));
			await _ball.ScaleTo(1.06, 240, Easing.CubicOut);
			await _ball.ScaleTo(1.0, 200, Easing.CubicInOut);
			await Task.Delay(650);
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
