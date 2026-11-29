using System;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using QFApp.Services;

namespace QFApp.Pages;

public class HomePage : ContentPage
{
	public HomePage()
	{
		Title = "清风逍遥";
		BackgroundColor = Color.FromArgb("#EEF3F8");

		Label title = new Label
		{
			Text = "清风逍遥 · iOS 版",
			FontSize = 26,
			FontAttributes = FontAttributes.Bold,
			TextColor = Color.FromArgb("#0B4F8A"),
			HorizontalOptions = LayoutOptions.Center,
			Margin = new Thickness(0, 20, 0, 4)
		};
		Label sub = new Label
		{
			Text = "v0.1 数据查看版（分公式 / 开奖数据 / 方案组）",
			FontSize = 13,
			TextColor = Color.FromArgb("#7C8A99"),
			HorizontalOptions = LayoutOptions.Center,
			Margin = new Thickness(0, 0, 0, 24)
		};

		VerticalStackLayout stack = new VerticalStackLayout
		{
			Spacing = 12,
			Padding = new Thickness(20, 10)
		};
		stack.Children.Add(title);
		stack.Children.Add(sub);
		stack.Children.Add(MakeButton("📑  方案组", "328 个 .fan 方案（二进制，仅列名）", async () =>
			await Navigation.PushAsync(new ListPage("方案组", HpgData.GroupPlan))));
		stack.Children.Add(MakeButton("🧮  分公式", "F000期 ~ 分公式文本", async () =>
			await Navigation.PushAsync(new ListPage("分公式", HpgData.GroupAttr))));
		stack.Children.Add(MakeButton("🏆  开奖数据", "香港彩 / 新澳门 历史记录", async () =>
			await Navigation.PushAsync(new ListPage("开奖数据", HpgData.GroupRecord))));
		stack.Children.Add(MakeButton("🧩  参数与固定号码", "参数选择(.csx) / 固定号码(.dat)", async () =>
			await Navigation.PushAsync(new ListPage("参数与固定号码", HpgData.GroupFormula, HpgData.GroupMagic))));

		Content = new ScrollView { Content = stack };
	}

	private View MakeButton(string text, string desc, Func<Task> onClick)
	{
		Button button = new Button
		{
			Text = text,
			FontSize = 17,
			HeightRequest = 56,
			CornerRadius = 12,
			BackgroundColor = Colors.White,
			TextColor = Color.FromArgb("#1F2A36"),
			BorderColor = Color.FromArgb("#D5E0EA"),
			BorderWidth = 1,
			HorizontalOptions = LayoutOptions.Fill
		};
		button.Clicked += async delegate { await onClick(); };
		return button;
	}
}
