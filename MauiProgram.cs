using Microsoft.Extensions.Logging;
using WeatherApp.Mobile.Services;
using WeatherApp.Mobile.ViewModels;
using WeatherApp.Mobile.Views;

namespace WeatherApp.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                fonts.AddFont("MaterialIcons-Regular.ttf", "MaterialIcons");
            });

        // Rejestracja Serwisów
        builder.Services.AddSingleton<WeatherApiService>();
        builder.Services.AddSingleton<BiometricService>();
        builder.Services.AddSingleton(StepTrackerService.Instance);
        builder.Services.AddSingleton<FirebaseAuthService>();
        builder.Services.AddSingleton<FirebaseAuthService>();
        builder.Services.AddSingleton<StepHistoryService>();
        builder.Services.AddSingleton<LightSensorService>();

        // Rejestracja ViewModeli i Widoków
        builder.Services.AddSingleton<MainViewModel>();
        builder.Services.AddTransient<LoginPage>();
        builder.Services.AddTransient<MainPage>();
        builder.Services.AddTransient<AppShell>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}