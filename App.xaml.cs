using Microsoft.Maui.Storage;
using WeatherApp.Mobile.Views;

namespace WeatherApp.Mobile;

public partial class App : Application
{
    private readonly IServiceProvider _services;

    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;

        string savedTheme = Preferences.Default.Get("AppThemePreference", "System");
        UserAppTheme = savedTheme switch
        {
            "Light" => AppTheme.Light,
            "Dark" => AppTheme.Dark,
            _ => AppTheme.Unspecified
        };
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var loginPage = _services.GetRequiredService<LoginPage>();
        return new Window(new NavigationPage(loginPage));
    }
}