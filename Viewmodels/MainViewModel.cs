using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Input;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Storage;
using WeatherApp.Mobile.Models;
using WeatherApp.Mobile.Services;

namespace WeatherApp.Mobile.ViewModels;

public class MainViewModel : INotifyPropertyChanged
{
    private const string CityPrefKey = "PreferredWeatherCity";

    private readonly WeatherApiService _weatherService;
    private readonly StepHistoryService _stepHistoryService;
    private readonly FirebaseAuthService _authService;
    private readonly StepTrackerService _stepTracker = StepTrackerService.Instance;

    private Dictionary<string, int> _cachedHistory = new();
    private int _lastSyncedSteps = -1;

    private WeatherData _currentWeather = new();
    private string _weatherBackgroundImage = "weather_partly_cloudy.jpg";
    private string _preferredCity = "Nowy Sącz";
    private string _preferredCityInput = "Nowy Sącz";

    private bool _isBrightEnvironment = true;
    private string _ambientLightIcon = "☀️";
    private string _ambientLightText = "Jasno";

    private int _stepCount;
    private int _stepGoal;
    private string _stepGoalInput = "10000";
    private string _goalMessageInput = string.Empty;
    private bool _isStepExpanded;
    private bool _goalBannerVisible;
    private string _goalBannerText = string.Empty;

    private int _weeklyStepCount;
    private string _recordStepSummary = "Brak rekordów";

    private DateTime _selectedHistoryDate = DateTime.Today;
    private string _selectedDateFormatted = DateTime.Today.ToString("dd.MM.yyyy");
    private int _selectedDateSteps;
    private int _selectedDateWeekSteps;
    private string _selectedDateGoalStatus = "Brak danych z tego dnia";

    private string _biometricStatus = "Zablokowane";
    private bool _isLoading = true;
    private bool _isWeatherLoading = false;
    private double _currentLatitude;
    private double _currentLongitude;

    // Pola dla Kafelka 3 (Alerty)
    private string _alertTitle = "Brak ostrzeżeń";
    private string _alertDescription = "Pogoda bezpieczna";
    private Color _alertBadgeBackground = Color.FromArgb("#064E3B");
    private Color _alertBadgeBorder = Color.FromArgb("#10B981");
    private Color _alertBadgeText = Color.FromArgb("#34D399");

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string propertyName = null!)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public bool IsBrightEnvironment
    {
        get => _isBrightEnvironment;
        set
        {
            if (_isBrightEnvironment != value)
            {
                _isBrightEnvironment = value;
                OnPropertyChanged();
                AmbientLightIcon = value ? "☀️" : "🌙";
                AmbientLightText = value ? "Jasno" : "Ciemno";
            }
        }
    }

    public string AmbientLightIcon
    {
        get => _ambientLightIcon;
        set
        {
            if (_ambientLightIcon != value)
            {
                _ambientLightIcon = value;
                OnPropertyChanged();
            }
        }
    }

    public string AmbientLightText
    {
        get => _ambientLightText;
        set
        {
            if (_ambientLightText != value)
            {
                _ambientLightText = value;
                OnPropertyChanged();
            }
        }
    }

    public ObservableCollection<StepHistoryItem> RecentStepHistory { get; } = new();

    public DateTime MaxSelectableDate => DateTime.Today;

    public DateTime SelectedHistoryDate
    {
        get => _selectedHistoryDate;
        set
        {
            if (_selectedHistoryDate.Date != value.Date)
            {
                _selectedHistoryDate = value.Date;
                OnPropertyChanged();
                UpdateSelectedDateStats();
            }
        }
    }

    public string SelectedDateFormatted
    {
        get => _selectedDateFormatted;
        set
        {
            if (_selectedDateFormatted != value)
            {
                _selectedDateFormatted = value;
                OnPropertyChanged();
            }
        }
    }

    public int SelectedDateSteps
    {
        get => _selectedDateSteps;
        set
        {
            if (_selectedDateSteps != value)
            {
                _selectedDateSteps = value;
                OnPropertyChanged();
            }
        }
    }

    public int SelectedDateWeekSteps
    {
        get => _selectedDateWeekSteps;
        set
        {
            if (_selectedDateWeekSteps != value)
            {
                _selectedDateWeekSteps = value;
                OnPropertyChanged();
            }
        }
    }

    public string SelectedDateGoalStatus
    {
        get => _selectedDateGoalStatus;
        set
        {
            if (_selectedDateGoalStatus != value)
            {
                _selectedDateGoalStatus = value;
                OnPropertyChanged();
            }
        }
    }

    public int WeeklyStepCount
    {
        get => _weeklyStepCount;
        set
        {
            if (_weeklyStepCount != value)
            {
                _weeklyStepCount = value;
                OnPropertyChanged();
            }
        }
    }

    public string RecordStepSummary
    {
        get => _recordStepSummary;
        set
        {
            if (_recordStepSummary != value)
            {
                _recordStepSummary = value;
                OnPropertyChanged();
            }
        }
    }

    public string WeatherBackgroundImage
    {
        get => _weatherBackgroundImage;
        set
        {
            if (_weatherBackgroundImage != value)
            {
                _weatherBackgroundImage = value;
                OnPropertyChanged();
            }
        }
    }

    public string PreferredCity
    {
        get => _preferredCity;
        set
        {
            if (_preferredCity != value)
            {
                _preferredCity = value;
                OnPropertyChanged();
            }
        }
    }

    public string PreferredCityInput
    {
        get => _preferredCityInput;
        set
        {
            if (_preferredCityInput != value)
            {
                _preferredCityInput = value;
                OnPropertyChanged();
            }
        }
    }

    public string AlertTitle
    {
        get => _alertTitle;
        set { if (_alertTitle != value) { _alertTitle = value; OnPropertyChanged(); } }
    }

    public string AlertDescription
    {
        get => _alertDescription;
        set { if (_alertDescription != value) { _alertDescription = value; OnPropertyChanged(); } }
    }

    public Color AlertBadgeBackground
    {
        get => _alertBadgeBackground;
        set { if (_alertBadgeBackground != value) { _alertBadgeBackground = value; OnPropertyChanged(); } }
    }

    public Color AlertBadgeBorder
    {
        get => _alertBadgeBorder;
        set { if (_alertBadgeBorder != value) { _alertBadgeBorder = value; OnPropertyChanged(); } }
    }

    public Color AlertBadgeText
    {
        get => _alertBadgeText;
        set { if (_alertBadgeText != value) { _alertBadgeText = value; OnPropertyChanged(); } }
    }

    public double CurrentLatitude
    {
        get => _currentLatitude;
        set
        {
            if (_currentLatitude != value)
            {
                _currentLatitude = value;
                OnPropertyChanged();
            }
        }
    }

    public double CurrentLongitude
    {
        get => _currentLongitude;
        set
        {
            if (_currentLongitude != value)
            {
                _currentLongitude = value;
                OnPropertyChanged();
            }
        }
    }

    public WeatherData CurrentWeather
    {
        get => _currentWeather;
        set
        {
            if (_currentWeather != value)
            {
                _currentWeather = value;
                OnPropertyChanged();
                UpdateWeatherAlerts();
                UpdateWeatherBackground();
            }
        }
    }

    public int StepCount
    {
        get => _stepCount;
        set
        {
            if (_stepCount != value)
            {
                _stepCount = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(StepProgress));
                RefreshGoalBannerState();
            }
        }
    }

    public int StepGoal
    {
        get => _stepGoal;
        set
        {
            int safeGoal = Math.Max(1, value);
            if (_stepGoal != safeGoal)
            {
                _stepGoal = safeGoal;
                OnPropertyChanged();
                OnPropertyChanged(nameof(StepProgress));
                RefreshGoalBannerState();
            }
        }
    }

    public double StepProgress => Math.Clamp((double)StepCount / Math.Max(1, StepGoal), 0.0, 1.0);

    public string StepGoalInput
    {
        get => _stepGoalInput;
        set
        {
            if (_stepGoalInput != value)
            {
                _stepGoalInput = value;
                OnPropertyChanged();
            }
        }
    }

    public string GoalMessageInput
    {
        get => _goalMessageInput;
        set
        {
            if (_goalMessageInput != value)
            {
                _goalMessageInput = value;
                OnPropertyChanged();
            }
        }
    }

    public bool IsStepExpanded
    {
        get => _isStepExpanded;
        set
        {
            if (_isStepExpanded != value)
            {
                _isStepExpanded = value;
                OnPropertyChanged();
            }
        }
    }

    public bool GoalBannerVisible
    {
        get => _goalBannerVisible;
        set
        {
            if (_goalBannerVisible != value)
            {
                _goalBannerVisible = value;
                OnPropertyChanged();
            }
        }
    }

    public string GoalBannerText
    {
        get => _goalBannerText;
        set
        {
            if (_goalBannerText != value)
            {
                _goalBannerText = value;
                OnPropertyChanged();
            }
        }
    }

    public string BiometricStatus
    {
        get => _biometricStatus;
        set
        {
            if (_biometricStatus != value)
            {
                _biometricStatus = value;
                OnPropertyChanged();
            }
        }
    }

    public bool IsLoading
    {
        get => _isLoading;
        set
        {
            if (_isLoading != value)
            {
                _isLoading = value;
                OnPropertyChanged();
            }
        }
    }

    public bool IsWeatherLoading
    {
        get => _isWeatherLoading;
        set
        {
            if (_isWeatherLoading != value)
            {
                _isWeatherLoading = value;
                OnPropertyChanged();
            }
        }
    }

    public ICommand RefreshCommand { get; }
    public ICommand ToggleStepPanelCommand { get; }
    public ICommand SaveStepSettingsCommand { get; }
    public ICommand SaveCityCommand { get; }

    public MainViewModel(
        WeatherApiService weatherService,
        StepHistoryService stepHistoryService,
        FirebaseAuthService authService)
    {
        _weatherService = weatherService;
        _stepHistoryService = stepHistoryService;
        _authService = authService;

        string savedCity = Preferences.Default.Get(CityPrefKey, "Nowy Sącz");
        _preferredCity = string.IsNullOrWhiteSpace(savedCity) ? "Nowy Sącz" : savedCity;
        _preferredCityInput = _preferredCity;

        RefreshCommand = new Command(async () => await FetchWeatherAsync());
        ToggleStepPanelCommand = new Command(() => IsStepExpanded = !IsStepExpanded);
        SaveStepSettingsCommand = new Command(SaveStepSettings);
        SaveCityCommand = new Command(async () => await SaveCityAndRefreshAsync());

        InitializeStepTracking();
        _ = FetchWeatherAsync();
    }

    public void UpdateAmbientLight(bool isBright, float lux)
    {
        IsBrightEnvironment = isBright;
    }

    private void InitializeStepTracking()
    {
        _stepGoal = _stepTracker.StepGoal;
        _stepGoalInput = _stepGoal.ToString();
        _goalMessageInput = _stepTracker.GoalMessage;
        _stepCount = _stepTracker.TodaySteps;
        RefreshGoalBannerState();
        UpdateSelectedDateStats();

        _stepTracker.StepsUpdated += steps =>
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                StepCount = steps;
                UpdateStatsLocally(steps);

                if (_lastSyncedSteps < 0 || Math.Abs(steps - _lastSyncedSteps) >= 25)
                {
                    _lastSyncedSteps = steps;
                    _ = _stepHistoryService.SyncDayAsync(_stepTracker.CurrentDateKey, steps);
                }
            });
        };

        _stepTracker.DayClosed += (closedDateKey, closedSteps) =>
        {
            _ = _stepHistoryService.SyncDayAsync(closedDateKey, closedSteps);
        };

        _stepTracker.GoalReached += message =>
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                GoalBannerText = message;
                GoalBannerVisible = true;
            });
        };
    }

    public void RefreshStepStateFromService()
    {
        StepGoal = _stepTracker.StepGoal;
        StepCount = _stepTracker.TodaySteps;
        RefreshGoalBannerState();
        _ = LoadAndSyncStepHistoryAsync();
    }

    public async Task LoadAndSyncStepHistoryAsync()
    {
        string? uid = await _authService.GetSavedUserIdAsync();
        string todayKey = DateTime.Today.ToString("yyyy-MM-dd");

        _stepTracker.SwitchUserAccount(uid, 0);

        var history = await _stepHistoryService.GetFullHistoryAsync(todayKey, _stepTracker.TodaySteps);
        if (history.TryGetValue(todayKey, out int remoteTodaySteps) && remoteTodaySteps > _stepTracker.TodaySteps)
        {
            _stepTracker.SwitchUserAccount(uid, remoteTodaySteps);
            StepCount = _stepTracker.TodaySteps;
        }

        _cachedHistory = history;
        _lastSyncedSteps = _stepTracker.TodaySteps;
        await _stepHistoryService.SyncDayAsync(todayKey, _stepTracker.TodaySteps);

        ApplySummaryToUi(_stepHistoryService.CalculateSummary(_cachedHistory, DateTime.Today));
    }

    private void UpdateStatsLocally(int currentTodaySteps)
    {
        string todayKey = DateTime.Today.ToString("yyyy-MM-dd");
        _cachedHistory[todayKey] = Math.Max(0, currentTodaySteps);
        ApplySummaryToUi(_stepHistoryService.CalculateSummary(_cachedHistory, DateTime.Today));
    }

    private void ApplySummaryToUi(StepStatsSummary summary)
    {
        WeeklyStepCount = summary.WeeklySteps;
        RecordStepSummary = summary.RecordDateText;

        RecentStepHistory.Clear();
        foreach (var item in summary.RecentDays)
        {
            RecentStepHistory.Add(item);
        }

        UpdateSelectedDateStats();
    }

    private void UpdateSelectedDateStats()
    {
        var culture = new CultureInfo("pl-PL");
        string dayName = culture.TextInfo.ToTitleCase(_selectedHistoryDate.ToString("dddd", culture));
        SelectedDateFormatted = $"{_selectedHistoryDate:dd.MM.yyyy} ({dayName})";

        string key = _selectedHistoryDate.ToString("yyyy-MM-dd");
        int steps = _cachedHistory.TryGetValue(key, out int val) ? Math.Max(0, val) : 0;
        SelectedDateSteps = steps;

        var weekSummary = _stepHistoryService.CalculateSummary(_cachedHistory, _selectedHistoryDate);
        SelectedDateWeekSteps = weekSummary.WeeklySteps;

        if (steps == 0 && !_cachedHistory.ContainsKey(key))
        {
            SelectedDateGoalStatus = "Brak zapisanych kroków w tym dniu";
        }
        else
        {
            int percent = (int)Math.Round((double)steps / Math.Max(1, StepGoal) * 100);
            SelectedDateGoalStatus = steps >= StepGoal
                ? $"Cel osiągnięty ({percent}% obecnego celu)"
                : $"{percent}% obecnego celu ({StepGoal:N0})";
        }
    }

    public void SaveStepSettings()
    {
        if (int.TryParse(StepGoalInput, out int parsedGoal) && parsedGoal > 0)
        {
            _stepTracker.StepGoal = parsedGoal;
            StepGoal = parsedGoal;
            StepGoalInput = parsedGoal.ToString();
        }
        else
        {
            StepGoalInput = StepGoal.ToString();
        }

        _stepTracker.GoalMessage = GoalMessageInput;
        GoalMessageInput = _stepTracker.GoalMessage;

        if (_stepTracker.IsGoalReachedToday && StepCount >= StepGoal)
        {
            GoalBannerText = _stepTracker.GoalMessage;
            GoalBannerVisible = true;
        }
        else if (StepCount < StepGoal)
        {
            GoalBannerVisible = false;
        }

        UpdateSelectedDateStats();
    }

    public async Task SaveCityAndRefreshAsync()
    {
        string trimmed = PreferredCityInput?.Trim() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(trimmed))
        {
            PreferredCity = trimmed;
            PreferredCityInput = trimmed;
            Preferences.Default.Set(CityPrefKey, trimmed);
        }
        else
        {
            PreferredCityInput = PreferredCity;
        }

        await FetchWeatherAsync();
    }

    private void RefreshGoalBannerState()
    {
        if (StepCount >= StepGoal && _stepTracker.IsGoalReachedToday)
        {
            GoalBannerText = _stepTracker.GoalMessage;
            GoalBannerVisible = true;
        }
        else if (StepCount < StepGoal)
        {
            GoalBannerVisible = false;
        }
    }

    public async Task FetchWeatherAsync()
    {
        IsWeatherLoading = true;

        try
        {
            var weatherTask = _weatherService.GetCurrentWeatherAsync(PreferredCity);
            var timeoutTask = Task.Delay(5000);

            var completedTask = await Task.WhenAny(weatherTask, timeoutTask);

            if (completedTask == weatherTask)
            {
                var weather = await weatherTask;
                CurrentWeather = weather ?? GetFallbackWeatherData("Brak danych");
            }
            else
            {
                System.Diagnostics.Debug.WriteLine("Przekroczono czas oczekiwania na API.");
                CurrentWeather = GetFallbackWeatherData("Brak odpowiedzi (Timeout)");
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Błąd pobierania pogody: {ex.Message}");
            CurrentWeather = GetFallbackWeatherData("Błąd sieci");
        }
        finally
        {
            IsWeatherLoading = false;
            IsLoading = false;
        }
    }

    private void UpdateWeatherAlerts()
    {
        if (CurrentWeather == null) return;

        var condition = CurrentWeather.ConditionText?.ToLowerInvariant() ?? "";
        var icon = CurrentWeather.Icon ?? "";

        if (condition.Contains("brak") || condition.Contains("błąd") || condition.Contains("timeout"))
        {
            AlertTitle = "Brak danych";
            AlertDescription = "Nie udało się zweryfikować pogody";
            AlertBadgeBackground = Color.FromArgb("#334155");
            AlertBadgeBorder = Color.FromArgb("#64748B");
            AlertBadgeText = Color.FromArgb("#CBD5E1");
            return;
        }

        bool isRaining = condition.Contains("deszcz") ||
                         condition.Contains("mżawka") ||
                         condition.Contains("ulewa") ||
                         condition.Contains("burza") ||
                         condition.Contains("rain") ||
                         icon.Contains("🌧") ||
                         icon.Contains("🌦") ||
                         icon.Contains("⛈");

        bool isFreezing = CurrentWeather.Temperature < 1.0;

        if (isRaining && isFreezing)
        {
            AlertTitle = "Gołoledź i deszcz!";
            AlertDescription = $"Opady przy {CurrentWeather.Temperature:F1}°C — ślisko";
            AlertBadgeBackground = Color.FromArgb("#7F1D1D");
            AlertBadgeBorder = Color.FromArgb("#EF4444");
            AlertBadgeText = Color.FromArgb("#FCA5A5");
        }
        else if (isFreezing)
        {
            AlertTitle = "Uwaga na mróz";
            AlertDescription = $"Temperatura spadła do {CurrentWeather.Temperature:F1}°C";
            AlertBadgeBackground = Color.FromArgb("#0C4A6E");
            AlertBadgeBorder = Color.FromArgb("#38BDF8");
            AlertBadgeText = Color.FromArgb("#7DD3FC");
        }
        else if (isRaining)
        {
            AlertTitle = "Opady deszczu";
            AlertDescription = "Weź parasol, mokra nawierzchnia";
            AlertBadgeBackground = Color.FromArgb("#78350F");
            AlertBadgeBorder = Color.FromArgb("#F59E0B");
            AlertBadgeText = Color.FromArgb("#FCD34D");
        }
        else
        {
            AlertTitle = "Brak ostrzeżeń";
            AlertDescription = "Pogoda bezpieczna";
            AlertBadgeBackground = Color.FromArgb("#064E3B");
            AlertBadgeBorder = Color.FromArgb("#10B981");
            AlertBadgeText = Color.FromArgb("#34D399");
        }
    }

    private void UpdateWeatherBackground()
    {
        if (CurrentWeather == null)
        {
            WeatherBackgroundImage = "weather_partly_cloudy.jpg";
            return;
        }

        var condition = CurrentWeather.ConditionText?.ToLowerInvariant() ?? "";
        var icon = CurrentWeather.Icon ?? "";

        if (condition.Contains("burza") || condition.Contains("storm") || condition.Contains("thunder") || icon.Contains("⛈"))
        {
            WeatherBackgroundImage = "weather_storm.jpg";
        }
        else if (condition.Contains("śnieg") || condition.Contains("snow") || condition.Contains("zamieć") || icon.Contains("❄") || icon.Contains("🌨"))
        {
            WeatherBackgroundImage = "weather_snow.jpg";
        }
        else if (condition.Contains("deszcz") || condition.Contains("mżawka") || condition.Contains("ulewa") || condition.Contains("rain") || icon.Contains("🌧") || icon.Contains("🌦"))
        {
            WeatherBackgroundImage = "weather_rain.jpg";
        }
        else if (condition.Contains("mgła") || condition.Contains("mglisto") || condition.Contains("fog") || condition.Contains("mist") || icon.Contains("🌫"))
        {
            WeatherBackgroundImage = "weather_fog.jpg";
        }
        else if (condition.Contains("częściow") || condition.Contains("umiarkowan") || condition.Contains("przejaśn") || condition.Contains("partly") || icon.Contains("⛅") || icon.Contains("🌤"))
        {
            WeatherBackgroundImage = "weather_partly_cloudy.jpg";
        }
        else if (condition.Contains("pochmurn") || condition.Contains("zachmurz") || condition.Contains("cloud") || condition.Contains("overcast") || icon.Contains("☁"))
        {
            WeatherBackgroundImage = "weather_cloudy.jpg";
        }
        else if (condition.Contains("słonecz") || condition.Contains("bezchmurn") || condition.Contains("pogodn") || condition.Contains("clear") || condition.Contains("sunny") || icon.Contains("☀"))
        {
            WeatherBackgroundImage = "weather_sunny.jpg";
        }
        else
        {
            WeatherBackgroundImage = "weather_partly_cloudy.jpg";
        }
    }

    private WeatherData GetFallbackWeatherData(string statusText)
    {
        return new WeatherData
        {
            CityName = PreferredCity,
            Temperature = 0.0,
            ConditionText = statusText,
            Icon = "⚠️"
        };
    }
}