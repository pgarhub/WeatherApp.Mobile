using System.Diagnostics;
using System.Globalization;
using WeatherApp.Mobile.Services;
using WeatherApp.Mobile.ViewModels;

namespace WeatherApp.Mobile.Views;

public partial class MainPage : ContentPage
{
    private readonly MainViewModel _viewModel;
    private readonly BiometricService _biometricService = new();
    private bool _isBiometricUnlocked;
    private bool _isMapInitialized;
    private bool _isMapLoaded;
    private bool _hasRealGpsFix;
    private bool _isFullScreen;
    private IDispatcherTimer? _gpsTimer;

    private double _userLatitude = 49.6218;
    private double _userLongitude = 20.6970;

    private const double DefaultLat = 49.6218;
    private const double DefaultLon = 20.6970;

    public MainPage(MainViewModel viewModel)
    {
        InitializeComponent();
        ConfigureWebViewTouchForAndroid();

        _viewModel = viewModel;
        BindingContext = _viewModel;

        LoadSavedTheme();

        _viewModel.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.CurrentLatitude) ||
                e.PropertyName == nameof(MainViewModel.CurrentLongitude))
            {
                MainThread.BeginInvokeOnMainThread(async () =>
                {
                    await UpdateMapPositionAsync(_viewModel.CurrentLatitude, _viewModel.CurrentLongitude);
                });
            }
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        try
        {
            if (!_isMapInitialized)
            {
                _isMapInitialized = true;
                await InitializeLocationAndMapAsync();
            }
            else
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
        if (SettingsOverlay.IsVisible)
        {
            SettingsOverlay.IsVisible = false;
            return true;
        }

        if (_isFullScreen)
        {
            MainThread.BeginInvokeOnMainThread(async () => await CloseFullScreenMapAsync());
            return true;
        }

        return base.OnBackButtonPressed();
    }

    private static void ConfigureWebViewTouchForAndroid()
    {
#if ANDROID
        Microsoft.Maui.Handlers.WebViewHandler.Mapper.AppendToMapping("AllowMapPanning", (handler, view) =>
        {
            handler.PlatformView.Touch += (s, e) =>
            {
                if (e.Event?.Action == Android.Views.MotionEventActions.Down ||
                    e.Event?.Action == Android.Views.MotionEventActions.Move)
                {
                    handler.PlatformView.Parent?.RequestDisallowInterceptTouchEvent(true);
                }
                else if (e.Event?.Action == Android.Views.MotionEventActions.Up ||
                         e.Event?.Action == Android.Views.MotionEventActions.Cancel)
                {
                    handler.PlatformView.Parent?.RequestDisallowInterceptTouchEvent(false);
                }

                e.Handled = false;
            };
        });
#endif
    }

    private async Task InitializeLocationAndMapAsync()
    {
        await UpdateUserCoordinatesFromGpsAsync();

        _viewModel.CurrentLatitude = _userLatitude;
        _viewModel.CurrentLongitude = _userLongitude;

        RenderMap(_userLatitude, _userLongitude);

        _gpsTimer = Dispatcher.CreateTimer();
        _gpsTimer.Interval = TimeSpan.FromSeconds(4);
        _gpsTimer.Tick += async (s, e) => await RefreshLiveDotAsync();
        _gpsTimer.Start();
    }

    private async Task<bool> UpdateUserCoordinatesFromGpsAsync()
    {
        try
        {
            var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
            if (status != PermissionStatus.Granted)
            {
                status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
            }

            if (status != PermissionStatus.Granted)
                return false;

            var location = await Geolocation.Default.GetLastKnownLocationAsync()
                           ?? await Geolocation.Default.GetLocationAsync(
                               new GeolocationRequest(GeolocationAccuracy.Medium, TimeSpan.FromSeconds(5)));

            if (location != null)
            {
                _userLatitude = location.Latitude;
                _userLongitude = location.Longitude;
                _hasRealGpsFix = true;
                return true;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Błąd GPS: {ex.Message}");
        }

        return false;
    }

    private async Task SafeEvaluateJsAsync(string script)
    {
        if (!_isMapLoaded) return;

        try
        {
            await MapWebView.EvaluateJavaScriptAsync(script);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Błąd JS mapy: {ex.Message}");
        }
    }

    private async Task RefreshLiveDotAsync()
    {
        bool wasFirstFix = !_hasRealGpsFix;
        if (await UpdateUserCoordinatesFromGpsAsync())
        {
            string latStr = _userLatitude.ToString(CultureInfo.InvariantCulture);
            string lonStr = _userLongitude.ToString(CultureInfo.InvariantCulture);
            await SafeEvaluateJsAsync($"if(typeof updateUserDot === 'function') updateUserDot({latStr}, {lonStr});");

            if (wasFirstFix)
            {
                await SafeEvaluateJsAsync($"if(typeof updateMapCenter === 'function') updateMapCenter({latStr}, {lonStr});");
            }
        }
    }

    private async Task UpdateMapPositionAsync(double lat, double lon)
    {
        if (!_isMapLoaded) return;

        string latStr = lat.ToString(CultureInfo.InvariantCulture);
        string lonStr = lon.ToString(CultureInfo.InvariantCulture);
        await SafeEvaluateJsAsync($"if(typeof updateMapCenter === 'function') updateMapCenter({latStr}, {lonStr});");
    }

    private void RenderMap(double lat, double lon)
    {
        double targetLat = (lat == 0 && lon == 0) ? DefaultLat : lat;
        double targetLon = (lat == 0 && lon == 0) ? DefaultLon : lon;

        string latStr = targetLat.ToString(CultureInfo.InvariantCulture);
        string lonStr = targetLon.ToString(CultureInfo.InvariantCulture);

        _isMapLoaded = false;
        MapWebView.Navigated -= OnMapWebViewNavigated;
        MapWebView.Navigated += OnMapWebViewNavigated;

        MapWebView.Source = new HtmlWebViewSource
        {
            Html = $@"
            <!DOCTYPE html>
            <html>
            <head>
                <meta charset='utf-8' />
                <meta name='viewport' content='width=device-width, initial-scale=1.0, maximum-scale=1.0, user-scalable=no' />
                <link rel='stylesheet' href='https://unpkg.com/leaflet@1.9.4/dist/leaflet.css' />
                <style>
                    body, html {{ margin: 0; padding: 0; height: 100%; background: #F1F5F9; }}
                    #map {{ width: 100%; height: 100%; touch-action: pan-x pan-y; }}
                </style>
            </head>
            <body>
                <div id='map'></div>
                <script src='https://unpkg.com/leaflet@1.9.4/dist/leaflet.js'></script>
                <script>
                    var isFullScreen = false;
                    var userLat = {latStr};
                    var userLon = {lonStr};

                    var map = L.map('map', {{
                        zoomControl: false,
                        attributionControl: false,
                        dragging: true,
                        tap: true
                    }}).setView([userLat, userLon], 14);

                    L.tileLayer('https://{{s}}.tile.openstreetmap.org/{{z}}/{{x}}/{{y}}.png', {{
                        maxZoom: 19
                    }}).addTo(map);

                    var marker = L.marker([userLat, userLon]).addTo(map);
                    var userDot = L.circleMarker([userLat, userLon], {{
                        radius: 6,
                        fillColor: '#3B82F6',
                        color: '#FFFFFF',
                        weight: 2,
                        fillOpacity: 1
                    }}).addTo(map);

                    map.on('click', function(e) {{
                        if (!isFullScreen) {{
                            window.location.href = 'maui://fullscreen';
                        }} else {{
                            marker.setLatLng(e.latlng);
                            window.location.href = 'maui://mapclick?lat=' + e.latlng.lat + '&lon=' + e.latlng.lng;
                        }}
                    }});

                    function setFullScreenMode(full) {{
                        isFullScreen = full;
                        setTimeout(function() {{ map.invalidateSize(); }}, 150);
                    }}

                    function updateMapCenter(lat, lon) {{
                        map.setView([lat, lon], map.getZoom());
                        marker.setLatLng([lat, lon]);
                    }}

                    function updateUserDot(lat, lon) {{
                        userLat = lat;
                        userLon = lon;
                        userDot.setLatLng([lat, lon]);
                    }}

                    function resetToUserLocation() {{
                        updateMapCenter(userLat, userLon);
                    }}
                </script>
            </body>
            </html>"
        };
    }

    private void OnMapWebViewNavigated(object? sender, WebNavigatedEventArgs e)
    {
        _isMapLoaded = true;
    }

    private async Task OpenFullScreenMapAsync()
    {
        if (_isFullScreen) return;
        _isFullScreen = true;

        SmallMapContainer.Content = null;
        MapWebView.HeightRequest = -1;
        FullScreenMapContainer.Content = MapWebView;
        FullScreenMapOverlay.IsVisible = true;

        await Task.Delay(100);
        await SafeEvaluateJsAsync("setFullScreenMode(true);");
    }

    private async Task CloseFullScreenMapAsync()
    {
        if (!_isFullScreen) return;
        _isFullScreen = false;

        FullScreenMapOverlay.IsVisible = false;
        FullScreenMapContainer.Content = null;
        MapWebView.HeightRequest = 260;
        SmallMapContainer.Content = MapWebView;

        await Task.Delay(100);
        await SafeEvaluateJsAsync("setFullScreenMode(false);");
    }

    private async void OnCloseFullScreenClicked(object? sender, TappedEventArgs e)
    {
        await CloseFullScreenMapAsync();
    }

    private async void OnResetMapButtonClicked(object? sender, TappedEventArgs e)
    {
        _viewModel.CurrentLatitude = _userLatitude;
        _viewModel.CurrentLongitude = _userLongitude;

        await SafeEvaluateJsAsync("resetToUserLocation();");
    }

    private async void MapWebView_Navigating(object? sender, WebNavigatingEventArgs e)
    {
        try
        {
            if (e.Url.StartsWith("maui://fullscreen"))
            {
                e.Cancel = true;
                await OpenFullScreenMapAsync();
                return;
            }

            if (e.Url.StartsWith("maui://mapclick"))
            {
                e.Cancel = true;

                var uri = new Uri(e.Url);
                var queryParams = uri.Query.TrimStart('?').Split('&');

                double? clickedLat = null;
                double? clickedLon = null;

                foreach (var param in queryParams)
                {
                    var parts = param.Split('=');
                    if (parts.Length == 2)
                    {
                        if (parts[0] == "lat" && double.TryParse(parts[1], NumberStyles.Any, CultureInfo.InvariantCulture, out double lat))
                            clickedLat = lat;
                        if (parts[0] == "lon" && double.TryParse(parts[1], NumberStyles.Any, CultureInfo.InvariantCulture, out double lon))
                            clickedLon = lon;
                    }
                }

                if (clickedLat.HasValue && clickedLon.HasValue)
                {
                    _viewModel.CurrentLatitude = clickedLat.Value;
                    _viewModel.CurrentLongitude = clickedLon.Value;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Błąd nawigacji mapy: {ex.Message}");
        }
    }

    private async void OnBiometricCardClicked(object? sender, TappedEventArgs e)
    {
        try
        {
            var (isAuthenticated, message) = await _biometricService.AuthenticateAsync();

            _viewModel.BiometricStatus = message;

            if (isAuthenticated)
            {
                _isBiometricUnlocked = true;
                BiometricIconLabel.Text = "🔓";
                BiometricStatusLabel.TextColor = Color.FromArgb("#22C55E");
            }
            else
            {
                _isBiometricUnlocked = false;
                BiometricIconLabel.Text = "🔒";
                BiometricStatusLabel.TextColor = Color.FromArgb("#EF4444");
            }
        }
        catch (Exception ex)
        {
            _isBiometricUnlocked = false;
            Debug.WriteLine($"Błąd biometrii: {ex.Message}");
            _viewModel.BiometricStatus = "Błąd biometrii";
        }
    }

    private async void OnOpenSettingsClicked(object? sender, TappedEventArgs e)
    {
        if (!_isBiometricUnlocked)
        {
            await DisplayAlert(
                "Wymagana biometria",
                "Aby otworzyć ustawienia, wpierw odblokuj biometrię na ekranie głównym.",
                "OK");
            return;
        }

        SettingsOverlay.IsVisible = true;
    }

    private void OnCloseSettingsClicked(object? sender, TappedEventArgs e)
    {
        SettingsOverlay.IsVisible = false;
    }

    private void OnLightThemeClicked(object? sender, TappedEventArgs e)
    {
        ApplyTheme(AppTheme.Light, "Light");
    }

    private void OnDarkThemeClicked(object? sender, TappedEventArgs e)
    {
        ApplyTheme(AppTheme.Dark, "Dark");
    }

    private void OnSystemThemeClicked(object? sender, TappedEventArgs e)
    {
        ApplyTheme(AppTheme.Unspecified, "System");
    }

    private void LoadSavedTheme()
    {
        try
        {
            string savedTheme = Preferences.Default.Get("SavedAppTheme", "Dark");

            AppTheme theme = savedTheme switch
            {
                "Light" => AppTheme.Light,
                "Dark" => AppTheme.Dark,
                _ => AppTheme.Unspecified
            };

            if (Application.Current != null)
            {
                Application.Current.UserAppTheme = theme;
            }

            UpdateThemeCardsVisuals(savedTheme);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Błąd ładowania motywu: {ex.Message}");
        }
    }

    private void ApplyTheme(AppTheme theme, string themeKey)
    {
        if (Application.Current != null)
        {
            Application.Current.UserAppTheme = theme;
        }

        Preferences.Default.Set("SavedAppTheme", themeKey);
        UpdateThemeCardsVisuals(themeKey);
    }

    private void UpdateThemeCardsVisuals(string activeKey)
    {
        bool isLight = activeKey == "Light";
        bool isDark = activeKey == "Dark";
        bool isSystem = activeKey == "System";

        LightThemeCheck.IsVisible = isLight;
        DarkThemeCheck.IsVisible = isDark;
        SystemThemeCheck.IsVisible = isSystem;

        bool effectiveLight = isLight || (isSystem && Application.Current?.RequestedTheme == AppTheme.Light);

        Color activeStroke = Color.FromArgb("#38BDF8");
        Color inactiveStroke = effectiveLight ? Color.FromArgb("#E2E8F0") : Color.FromArgb("#334155");

        Color activeBg = effectiveLight ? Color.FromArgb("#F0F9FF") : Color.FromArgb("#0F172A");
        Color inactiveBg = effectiveLight ? Color.FromArgb("#F8FAFC") : Color.FromArgb("#172033");

        LightThemeCard.Stroke = new SolidColorBrush(isLight ? activeStroke : inactiveStroke);
        LightThemeCard.BackgroundColor = isLight ? activeBg : inactiveBg;

        DarkThemeCard.Stroke = new SolidColorBrush(isDark ? activeStroke : inactiveStroke);
        DarkThemeCard.BackgroundColor = isDark ? activeBg : inactiveBg;

        SystemThemeCard.Stroke = new SolidColorBrush(isSystem ? activeStroke : inactiveStroke);
        SystemThemeCard.BackgroundColor = isSystem ? activeBg : inactiveBg;
    }
}