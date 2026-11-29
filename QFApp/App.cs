using System;
using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace QFApp;

public class App : Application
{
	protected override Window CreateWindow(IActivationState activationState)
	{
		return new Window((Microsoft.Maui.Controls.Page)new NavigationPage(new Pages.HomePage()));
	}
}
