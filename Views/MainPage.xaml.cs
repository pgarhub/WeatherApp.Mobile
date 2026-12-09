using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Storage;
using WeatherApp.Mobile.Helpers;
using WeatherApp.Mobile.Services;
using WeatherApp.Mobile.ViewModels;

namespace WeatherApp.Mobile.Views;

public partial class MainPage : ContentPage
{
    private readonly MainViewModel _viewModel;
    private readonly BiometricService _biometricService;
    private readonly FirebaseAuthService _authService;
    private readonly IServiceProvider _services;

    private bool _isBiometricUnlocked;
    private bool _isMapInitialized;
    private bool _isMapFullScreen;
    private bool _isSideMenuOpen;
    private IDispatcherTimer? _gpsTimer;

    private const double DefaultLat = 49.62;
    private const double DefaultLon = 20.69;
    private const string ThemePrefKey = "AppThemePreference";
    private const string GpsAutoPrefKey = "GpsAutoRefreshPreference";

    public MainPage(
        MainViewModel viewModel,
        BiometricService biometricService,
        FirebaseAuthService authService,
        IServiceProvider services)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _biometricService = biometricService;
        _authService = authService;
        _services = services;
        BindingContext = _viewModel;

        LoadSavedTheme();
        SetupGpsTimer();
        LoadGpsPreference();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        try
        {
            await StepTrackerService.Instance.StartTrackingAsync();
            _viewModel.RefreshStepStateFromService();

            if (!_isMapInitialized)
            {
                _isMapInitialized = true;
                await InitializeLocationAndMapAsync();
            }
            else if (GpsAutoRefreshSwitch.IsToggled)
            {
                _gpsTimer?.Start();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Błąd inicjalizacji strony: {ex.Message}");
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _gpsTimer?.Stop();
    }

    protected override bool OnBackButtonPressed()
    {
        if (_isSideMenuOpen)
        {
            MainThread.BeginInvokeOnMainThread(async () => await CloseSideMenuAsync());
            return true;
        }

        if (SettingsOverlay.IsVisible)
        {
            SettingsOverlay.IsVisible = false;
            return true;
        }

        if (_isMapFullScreen)
        {
            MainThread.BeginInvokeOnMainThread(async () => await ToggleFullScreenMapAsync(false));
            return true;
        }

        return base.OnBackButtonPressed();
    }

    // --- WYSUWANE MENU BOCZNE (SWIPE LEFT / RIGHT) ---
    private async void OnSwipeLeftOpenMenu(object? sender, SwipedEventArgs e)
    {
        await OpenSideMenuAsync();
    }

    private async void OnSwipeRightCloseMenu(object? sender, SwipedEventArgs e)
    {
        await CloseSideMenuAsync();
    }

    private async void OnOpenMenuClicked(object? sender, TappedEventArgs e)
    {
        await OpenSideMenuAsync();
    }

    private async void OnCloseMenuClicked(object? sender, TappedEventArgs e)
    {
        await CloseSideMenuAsync();
    }

    private async Task OpenSideMenuAsync()
    {
        if (_isSideMenuOpen || SettingsOverlay.IsVisible || _isMapFullScreen)
            return;

        _isSideMenuOpen = true;
        SideMenuPanel.TranslationX = 310;
        SideMenuBackdrop.Opacity = 0;
        SideMenuOverlay.IsVisible = true;

        await Task.WhenAll(
            SideMenuPanel.TranslateTo(0, 0, 250, Easing.CubicOut),
            SideMenuBackdrop.FadeTo(1, 220));
    }

    private async Task CloseSideMenuAsync()
    {
        if (!_isSideMenuOpen)
            return;

        await Task.WhenAll(
            SideMenuPanel.TranslateTo(310, 0, 210, Easing.CubicIn),
            SideMenuBackdrop.FadeTo(0, 190));

        SideMenuOverlay.IsVisible = false;
        _isSideMenuOpen = false;
    }

    private async void OnMenuRefreshClicked(object? sender, TappedEventArgs e)
    {
        await CloseSideMenuAsync();
        await _viewModel.FetchWeatherAsync();
    }

    private async void OnMenuStepsClicked(object? sender, TappedEventArgs e)
    {
        await CloseSideMenuAsync();
        _viewModel.IsStepExpanded = true;
    }

    private async void OnMenuFullScreenMapClicked(object? sender, TappedEventArgs e)
    {
        await CloseSideMenuAsync();
        if (!_isMapFullScreen)
        {
            await ToggleFullScreenMapAsync(true);
        }
    }

    private async void OnMenuBiometricClicked(object? sender, TappedEventArgs e)
    {
        await ToggleBiometricStateAsync();
    }

    private async void OnMenuSettingsClicked(object? sender, TappedEventArgs e)
    {
        await CloseSideMenuAsync();
        await OpenSettingsWithBiometricCheckAsync();
    }

    private async void OnMenuLogoutClicked(object? sender, TappedEventArgs e)
    {
        await CloseSideMenuAsync();
        await PerformLogoutAsync();
    }

    // --- WYLOGOWANIE ---
    private async void OnLogoutClicked(object? sender, TappedEventArgs e)
    {
        await PerformLogoutAsync();
    }

    private async Task PerformLogoutAsync()
    {
        bool confirm = await DisplayAlert(
            "Wylogowanie",
            "Na pewno chcesz się wylogować?",
            "Tak",
            "Anuluj");

        if (!confirm)
            return;

        _gpsTimer?.Stop();
        await _authService.SignOutAsync();

        if (Application.Current?.Windows is { Count: > 0 } windows)
        {
            var loginPage = _services.GetRequiredService<LoginPage>();
            windows[0].Page = new NavigationPage(loginPage);
        }
    }

    // --- KROKI ---
    private async void OnSaveStepSettingsClicked(object? sender, EventArgs e)
    {
        await DisplayAlert("Zapisano", "Dzienny cel kroków oraz wiadomość zostały zapisane.", "OK");
    }

    // --- BIOMETRIA I USTAWIENIA ---
    private async void OnBiometricCardClicked(object? sender, TappedEventArgs e)
    {
        await ToggleBiometricStateAsync();
    }

    private async Task ToggleBiometricStateAsync()
    {
        if (_isBiometricUnlocked)
        {
            _isBiometricUnlocked = false;
            UpdateBiometricUi(false);
            return;
        }

        var authResult = await _biometricService.AuthenticateAsync("Odblokuj dostęp do ustawień aplikacji");
        if (authResult.IsAuthenticated)
        {
            _isBiometricUnlocked = true;
            UpdateBiometricUi(true);
        }
        else
        {
            string errorMsg = string.IsNullOrWhiteSpace(authResult.Message)
                ? "Nie udało się zweryfikować tożsamości."
                : authResult.Message;

            await DisplayAlert("Odmowa dostępu", errorMsg, "OK");
        }
    }

    private void UpdateBiometricUi(bool unlocked)
    {
        if (unlocked)
        {
            var green = Color.FromArgb("#10B981");
            _viewModel.BiometricStatus = "Odblokowane";
            BiometricIconLabel.Text = AppIcons.LockOpen;
            BiometricIconLabel.TextColor = green;
            BiometricStatusLabel.TextColor = green;

            MenuBiometricIcon.Text = AppIcons.LockOpen;
            MenuBiometricIcon.TextColor = green;
            MenuBiometricStatus.Text = "Odblokowane";
            MenuBiometricStatus.TextColor = green;
        }
        else
        {
            var red = Color.FromArgb("#EF4444");
            _viewModel.BiometricStatus = "Zablokowane";
            BiometricIconLabel.Text = AppIcons.Lock;
            BiometricIconLabel.TextColor = red;
            BiometricStatusLabel.TextColor = red;

            MenuBiometricIcon.Text = AppIcons.Lock;
            MenuBiometricIcon.TextColor = red;
            MenuBiometricStatus.Text = "Zablokowane";
            MenuBiometricStatus.TextColor = red;
        }
    }

    private async void OnOpenSettingsClicked(object? sender, TappedEventArgs e)
    {
        await OpenSettingsWithBiometricCheckAsync();
    }

    private async Task OpenSettingsWithBiometricCheckAsync()
    {
        if (!_isBiometricUnlocked)
        {
            await DisplayAlert("Dostęp zablokowany", "Najpierw odblokuj aplikację za pomocą kafelka Biometria lub w menu bocznym.", "OK");
            return;
        }

        UpdateThemeSelectionVisuals();
        SettingsOverlay.IsVisible = true;
    }

    private void OnCloseSettingsClicked(object? sender, TappedEventArgs e)
    {
        SettingsOverlay.IsVisible = false;
    }

    private async void OnSaveAndCloseSettingsClicked(object? sender, EventArgs e)
    {
        _viewModel.SaveStepSettings();
        SettingsOverlay.IsVisible = false;
        await _viewModel.SaveCityAndRefreshAsync();
    }

    private void OnLockBiometricFromSettingsClicked(object? sender, EventArgs e)
    {
        _isBiometricUnlocked = false;
        UpdateBiometricUi(false);
        SettingsOverlay.IsVisible = false;
    }

    // --- MOTYW APLIKACJI ---
    private void LoadSavedTheme()
    {
        string saved = Preferences.Default.Get(ThemePrefKey, "System");
        ApplyTheme(saved, savePreference: false);
    }

    private void OnLightThemeClicked(object? sender, TappedEventArgs e) => ApplyTheme("Light", true);
    private void OnDarkThemeClicked(object? sender, TappedEventArgs e) => ApplyTheme("Dark", true);
    private void OnSystemThemeClicked(object? sender, TappedEventArgs e) => ApplyTheme("System", true);

    private void ApplyTheme(string themeMode, bool savePreference)
    {
        if (Application.Current == null) return;

        Application.Current.UserAppTheme = themeMode switch
        {
            "Light" => AppTheme.Light,
            "Dark" => AppTheme.Dark,
            _ => AppTheme.Unspecified
        };

        if (savePreference)
        {
            Preferences.Default.Set(ThemePrefKey, themeMode);
        }

        UpdateThemeSelectionVisuals();
    }

    private void UpdateThemeSelectionVisuals()
    {
        string current = Preferences.Default.Get(ThemePrefKey, "System");

        LightThemeCheck.IsVisible = current == "Light";
        DarkThemeCheck.IsVisible = current == "Dark";
        SystemThemeCheck.IsVisible = current == "System";

        bool isLightEffective = current == "Light" ||
                                (current == "System" && Application.Current?.RequestedTheme == AppTheme.Light);

        var activeBorder = Color.FromArgb("#38BDF8");
        var inactiveBorder = isLightEffective ? Color.FromArgb("#CBD5E1") : Color.FromArgb("#334155");

        var activeBg = isLightEffective ? Color.FromArgb("#F0F9FF") : Color.FromArgb("#0F172A");
        var inactiveBg = isLightEffective ? Color.FromArgb("#F8FAFC") : Color.FromArgb("#172033");

        LightThemeCard.Stroke = new SolidColorBrush(current == "Light" ? activeBorder : inactiveBorder);
        LightThemeCard.BackgroundColor = current == "Light" ? activeBg : inactiveBg;

        DarkThemeCard.Stroke = new SolidColorBrush(current == "Dark" ? activeBorder : inactiveBorder);
        DarkThemeCard.BackgroundColor = current == "Dark" ? activeBg : inactiveBg;

        SystemThemeCard.Stroke = new SolidColorBrush(current == "System" ? activeBorder : inactiveBorder);
        SystemThemeCard.BackgroundColor = current == "System" ? activeBg : inactiveBg;
    }

    // --- MAPA I LOKALIZACJA GPS ---
    private void SetupGpsTimer()
    {
        _gpsTimer = Dispatcher.CreateTimer();
        _gpsTimer.Interval = TimeSpan.FromSeconds(15);
        _gpsTimer.Tick += async (s, e) => await UpdateGpsPositionAsync(centerMap: false);
    }

    private void LoadGpsPreference()
    {
        bool autoGps = Preferences.Default.Get(GpsAutoPrefKey, true);
        GpsAutoRefreshSwitch.IsToggled = autoGps;
    }

    private void OnGpsAutoRefreshToggled(object? sender, ToggledEventArgs e)
    {
        Preferences.Default.Set(GpsAutoPrefKey, e.Value);
        if (e.Value)
            _gpsTimer?.Start();
        else
            _gpsTimer?.Stop();
    }

    private async Task InitializeLocationAndMapAsync()
    {
        double lat = DefaultLat;
        double lon = DefaultLon;

        try
        {
            var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
            if (status != PermissionStatus.Granted)
            {
                status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
            }

            if (status == PermissionStatus.Granted)
            {
                var location = await Geolocation.Default.GetLocationAsync(
                    new GeolocationRequest(GeolocationAccuracy.Medium, TimeSpan.FromSeconds(5)));

                if (location != null)
                {
                    lat = location.Latitude;
                    lon = location.Longitude;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Błąd GPS przy starcie: {ex.Message}");
        }

        _viewModel.CurrentLatitude = lat;
        _viewModel.CurrentLongitude = lon;

        LoadLeafletMap(lat, lon);
        if (GpsAutoRefreshSwitch.IsToggled)
        {
            _gpsTimer?.Start();
        }
    }

    private async Task UpdateGpsPositionAsync(bool centerMap)
    {
        try
        {
            var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
            if (status != PermissionStatus.Granted) return;

            var location = await Geolocation.Default.GetLastKnownLocationAsync()
                           ?? await Geolocation.Default.GetLocationAsync(
                               new GeolocationRequest(GeolocationAccuracy.Medium, TimeSpan.FromSeconds(4)));

            if (location != null)
            {
                _viewModel.CurrentLatitude = location.Latitude;
                _viewModel.CurrentLongitude = location.Longitude;

                string latStr = location.Latitude.ToString(CultureInfo.InvariantCulture);
                string lonStr = location.Longitude.ToString(CultureInfo.InvariantCulture);
                string centerFlag = centerMap ? "true" : "false";

                await MapWebView.EvaluateJavaScriptAsync($"updatePosition({latStr}, {lonStr}, {centerFlag});");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Błąd odświeżania GPS: {ex.Message}");
        }
    }

    private void LoadLeafletMap(double lat, double lon)
    {
        string latStr = lat.ToString(CultureInfo.InvariantCulture);
        string lonStr = lon.ToString(CultureInfo.InvariantCulture);

        string html = $@"
<!DOCTYPE html>
<html>
<head>
    <meta name='viewport' content='width=device-width, initial-scale=1.0, maximum-scale=1.0, user-scalable=no' />
    <link rel='stylesheet' href='https://unpkg.com/leaflet@1.9.4/dist/leaflet.css' />
    <script src='https://unpkg.com/leaflet@1.9.4/dist/leaflet.js'></script>
    <style>
        html, body, #map {{ height: 100%; width: 100%; margin: 0; padding: 0; background: #0f172a; }}
        .leaflet-control-attribution {{ display: none; }}
    </style>
</head>
<body>
    <div id='map'></div>
    <script>
        var map = L.map('map', {{ zoomControl: false }}).setView([{latStr}, {lonStr}], 14);
        L.tileLayer('https://{{s}}.tile.openstreetmap.org/{{z}}/{{x}}/{{y}}.png', {{
            maxZoom: 19
        }}).addTo(map);

        var marker = L.circleMarker([{latStr}, {lonStr}], {{
            radius: 8,
            fillColor: '#38bdf8',
            color: '#ffffff',
            weight: 2,
            opacity: 1,
            fillOpacity: 0.9
        }}).addTo(map);

        map.on('click', function() {{
            window.location.href = 'app://fullscreen';
        }});

        function updatePosition(lat, lon, center) {{
            var pos = [lat, lon];
            marker.setLatLng(pos);
            if (center) {{
                map.setView(pos, 15);
            }}
        }}

        function invalidateMap() {{
            setTimeout(function() {{ map.invalidateSize(); }}, 150);
        }}
    </script>
</body>
</html>";

        MapWebView.Source = new HtmlWebViewSource { Html = html };
    }

    private async void MapWebView_Navigating(object? sender, WebNavigatingEventArgs e)
    {
        if (e.Url.StartsWith("app://fullscreen", StringComparison.OrdinalIgnoreCase))
        {
            e.Cancel = true;
            if (!_isMapFullScreen)
            {
                await ToggleFullScreenMapAsync(true);
            }
        }
    }

    private async void OnCloseFullScreenClicked(object? sender, TappedEventArgs e)
    {
        await ToggleFullScreenMapAsync(false);
    }

    private async void OnResetMapButtonClicked(object? sender, TappedEventArgs e)
    {
        await UpdateGpsPositionAsync(centerMap: true);
    }

    private async Task ToggleFullScreenMapAsync(bool fullScreen)
    {
        _isMapFullScreen = fullScreen;

        if (fullScreen)
        {
            SmallMapContainer.Content = null;
            MapWebView.HeightRequest = -1;
            FullScreenMapContainer.Content = MapWebView;
            FullScreenMapOverlay.IsVisible = true;
        }
        else
        {
            FullScreenMapOverlay.IsVisible = false;
            FullScreenMapContainer.Content = null;
            MapWebView.HeightRequest = 260;
            SmallMapContainer.Content = MapWebView;
        }

        await MapWebView.EvaluateJavaScriptAsync("invalidateMap();");
    }
}