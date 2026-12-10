using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Storage;
using WeatherApp.Mobile.Services;

namespace WeatherApp.Mobile.Views;

public partial class LoginPage : ContentPage
{
    private const string BioLoginKey = "biometric_saved_login";
    private const string BioPasswordKey = "biometric_saved_password";
    private const string BioEnabledPrefKey = "BiometricLoginEnabled";

    private readonly FirebaseAuthService _authService;
    private readonly BiometricService _biometricService;
    private readonly IServiceProvider _services;

    public LoginPage(
        FirebaseAuthService authService,
        BiometricService biometricService,
        IServiceProvider services)
    {
        InitializeComponent();
        _authService = authService;
        _biometricService = biometricService;
        _services = services;

        EnableBiometricSwitch.IsToggled = Preferences.Default.Get(BioEnabledPrefKey, true);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        var savedCreds = await GetBiometricCredentialsAsync();
        if (savedCreds != null)
        {
            BiometricLoginButton.Text = $"Zaloguj odciskiem ({savedCreds.Value.Login})";
            if (string.IsNullOrWhiteSpace(LoginEntry.Text))
            {
                LoginEntry.Text = savedCreds.Value.Login;
            }
        }
        else
        {
            BiometricLoginButton.Text = "Zaloguj odciskiem palca";
        }
    }

    private async void OnLoginClicked(object? sender, EventArgs e)
    {
        string login = LoginEntry.Text?.Trim() ?? string.Empty;
        string password = PasswordEntry.Text ?? string.Empty;

        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(password))
        {
            ShowError("Wpisz login oraz hasło.");
            return;
        }

        SetBusy(true);
        var result = await _authService.LoginAsync(login, password);
        SetBusy(false);

        if (!result.Success)
        {
            ShowError(result.ErrorMessage ?? "Błąd logowania.");
            return;
        }

        await HandleBiometricStorageAsync(login, password);
        await OpenMainShellAsync();
    }

    private async void OnRegisterClicked(object? sender, EventArgs e)
    {
        string login = LoginEntry.Text?.Trim() ?? string.Empty;
        string password = PasswordEntry.Text ?? string.Empty;

        if (string.IsNullOrWhiteSpace(login))
        {
            ShowError("Wpisz login.");
            return;
        }

        if (password.Length < 6)
        {
            ShowError("Hasło musi mieć co najmniej 6 znaków.");
            return;
        }

        SetBusy(true);
        var result = await _authService.RegisterAsync(login, password);
        SetBusy(false);

        if (!result.Success)
        {
            ShowError(result.ErrorMessage ?? "Błąd rejestracji.");
            return;
        }

        await HandleBiometricStorageAsync(login, password);
        await OpenMainShellAsync();
    }

    private async void OnBiometricLoginClicked(object? sender, EventArgs e)
    {
        var savedCreds = await GetBiometricCredentialsAsync();
        if (savedCreds == null)
        {
            ShowError("Najpierw zaloguj się raz loginem i hasłem, aby powiązać odcisk palca z kontem.");
            return;
        }

        ErrorLabel.IsVisible = false;

        // Otwiera okno czytnika dopiero po kliknięciu przycisku
        var authResult = await _biometricService.AuthenticateAsync("Przyłóż palec, aby się zalogować");
        if (!authResult.IsAuthenticated)
        {
            if (!string.IsNullOrWhiteSpace(authResult.Message))
            {
                ShowError(authResult.Message);
            }
            return;
        }

        // Po poprawnym skanie odcisku loguje użytkownika zapisanymi danymi
        string? token = await _authService.GetSavedIdTokenAsync();
        if (!string.IsNullOrWhiteSpace(token))
        {
            await OpenMainShellAsync();
            return;
        }

        SetBusy(true);
        var loginResult = await _authService.LoginAsync(savedCreds.Value.Login, savedCreds.Value.Password);
        SetBusy(false);

        if (!loginResult.Success)
        {
            ShowError(loginResult.ErrorMessage ?? "Nie udało się odnowić sesji. Zaloguj się hasłem.");
            return;
        }

        await OpenMainShellAsync();
    }

    private async Task HandleBiometricStorageAsync(string login, string password)
    {
        bool enabled = EnableBiometricSwitch.IsToggled;
        Preferences.Default.Set(BioEnabledPrefKey, enabled);

        try
        {
            if (enabled && !string.IsNullOrWhiteSpace(login) && !string.IsNullOrWhiteSpace(password))
            {
                await SecureStorage.Default.SetAsync(BioLoginKey, login);
                await SecureStorage.Default.SetAsync(BioPasswordKey, password);
            }
            else
            {
                SecureStorage.Default.Remove(BioLoginKey);
                SecureStorage.Default.Remove(BioPasswordKey);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Błąd zapisu w SecureStorage: {ex.Message}");
        }
    }

    private static async Task<(string Login, string Password)?> GetBiometricCredentialsAsync()
    {
        if (!Preferences.Default.Get(BioEnabledPrefKey, true))
            return null;

        try
        {
            string? login = await SecureStorage.Default.GetAsync(BioLoginKey);
            string? password = await SecureStorage.Default.GetAsync(BioPasswordKey);

            if (!string.IsNullOrWhiteSpace(login) && !string.IsNullOrWhiteSpace(password))
                return (login, password);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Błąd odczytu SecureStorage: {ex.Message}");
        }

        return null;
    }

    private async Task OpenMainShellAsync()
    {
        ErrorLabel.IsVisible = false;

        await Task.Delay(150);

        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (Application.Current?.Windows.FirstOrDefault() is Window window)
            {
                var oldPage = window.Page;
                window.Page = _services.GetRequiredService<AppShell>();
                oldPage?.Handler?.DisconnectHandler();
            }
        });
    }

    private void SetBusy(bool busy)
    {
        BusyIndicator.IsVisible = busy;
        BusyIndicator.IsRunning = busy;
        LoginButton.IsEnabled = !busy;
        RegisterButton.IsEnabled = !busy;
        BiometricLoginButton.IsEnabled = !busy;
        if (busy) ErrorLabel.IsVisible = false;
    }

    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorLabel.IsVisible = true;
    }
}