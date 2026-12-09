using WeatherApp.Mobile.Services;

namespace WeatherApp.Mobile.Views;

public partial class LoginPage : ContentPage
{
    private readonly FirebaseAuthService _authService;
    private readonly IServiceProvider _services;

    public LoginPage(FirebaseAuthService authService, IServiceProvider services)
    {
        InitializeComponent();
        _authService = authService;
        _services = services;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        string? token = await _authService.GetSavedIdTokenAsync();
        string? login = await _authService.GetSavedLoginAsync();
        if (!string.IsNullOrWhiteSpace(token) && !string.IsNullOrWhiteSpace(login))
        {
            OpenMainShell();
        }
    }

    private async void OnLoginClicked(object? sender, EventArgs e)
    {
        SetBusy(true);
        var result = await _authService.LoginAsync(LoginEntry.Text, PasswordEntry.Text);
        SetBusy(false);

        if (!result.Success)
        {
            ShowError(result.ErrorMessage ?? "Błąd logowania.");
            return;
        }

        OpenMainShell();
    }

    private async void OnRegisterClicked(object? sender, EventArgs e)
    {
        SetBusy(true);
        var result = await _authService.RegisterAsync(LoginEntry.Text, PasswordEntry.Text);
        SetBusy(false);

        if (!result.Success)
        {
            ShowError(result.ErrorMessage ?? "Błąd rejestracji.");
            return;
        }

        OpenMainShell();
    }

    private void OpenMainShell()
    {
        ErrorLabel.IsVisible = false;

        if (Application.Current?.Windows.FirstOrDefault() is Window window)
        {
            window.Page = _services.GetRequiredService<AppShell>();
        }
    }

    private void SetBusy(bool busy)
    {
        BusyIndicator.IsVisible = busy;
        BusyIndicator.IsRunning = busy;
        LoginButton.IsEnabled = !busy;
        RegisterButton.IsEnabled = !busy;
        if (busy) ErrorLabel.IsVisible = false;
    }

    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorLabel.IsVisible = true;
    }
}