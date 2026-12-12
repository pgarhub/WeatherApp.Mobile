using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Maui.Storage;

namespace WeatherApp.Mobile.Services;

public class StepHistoryItem
{
    public string DateKey { get; set; } = string.Empty;
    public string DisplayDate { get; set; } = string.Empty;
    public string DayName { get; set; } = string.Empty;
    public int Steps { get; set; }
    public string FormattedSteps => $"{Steps:N0} kroków";
}

public class StepStatsSummary
{
    public int WeeklySteps { get; set; }
    public int RecordSteps { get; set; }
    public string RecordDateText { get; set; } = "Brak danych";
    public List<StepHistoryItem> RecentDays { get; set; } = new();
}

public class StepHistoryService
{
    private const string DatabaseUrl = "https://smartweather-7a90c-default-rtdb.europe-west1.firebasedatabase.app";
    private const string CachePrefix = "StepHistoryCache_";

    private readonly FirebaseAuthService _authService;
    private readonly HttpClient _httpClient;

    public StepHistoryService(FirebaseAuthService authService, HttpClient? httpClient = null)
    {
        _authService = authService;
        _httpClient = httpClient ?? new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(12)
        };
    }

    public async Task SyncDayAsync(string dateKey, int steps)
    {
        if (string.IsNullOrWhiteSpace(dateKey))
            return;

        string? uid = await _authService.GetSavedUserIdAsync();
        string? idToken = await _authService.GetSavedIdTokenAsync();

        if (string.IsNullOrWhiteSpace(uid))
            return;

        // 1. Nigdy nie cofamy licznika w dół w lokalnym cache
        var history = LoadLocalCache(uid);
        int existingLocal = history.TryGetValue(dateKey, out int val) ? val : 0;
        int safeSteps = Math.Max(existingLocal, Math.Max(0, steps));

        history[dateKey] = safeSteps;
        SaveLocalCache(uid, history);

        // 2. NIGDY nie wysyłamy 0 do Firebase, żeby świeża instalacja nie nadpisała chmury
        if (safeSteps <= 0 || string.IsNullOrWhiteSpace(idToken))
            return;

        try
        {
            string url = $"{DatabaseUrl}/users/{uid}/stepHistory/{dateKey}.json?auth={idToken}";
            using var response = await _httpClient.PutAsJsonAsync(url, safeSteps);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Błąd zapisu historii kroków do Firebase: {ex.Message}");
        }
    }

    public async Task<Dictionary<string, int>> GetFullHistoryAsync(string todayDateKey, int todaySteps)
    {
        string? uid = await _authService.GetSavedUserIdAsync();
        string? idToken = await _authService.GetSavedIdTokenAsync();

        if (string.IsNullOrWhiteSpace(uid))
        {
            return new Dictionary<string, int>
            {
                [todayDateKey] = Math.Max(0, todaySteps)
            };
        }

        var merged = LoadLocalCache(uid);

        if (!string.IsNullOrWhiteSpace(idToken))
        {
            try
            {
                string url = $"{DatabaseUrl}/users/{uid}/stepHistory.json?auth={idToken}";
                using var response = await _httpClient.GetAsync(url);

                if (response.IsSuccessStatusCode)
                {
                    string json = await response.Content.ReadAsStringAsync();
                    if (!string.IsNullOrWhiteSpace(json) && json != "null")
                    {
                        var remote = JsonSerializer.Deserialize<Dictionary<string, int>>(json);
                        if (remote != null)
                        {
                            foreach (var kv in remote)
                            {
                                if (merged.TryGetValue(kv.Key, out int localVal))
                                    merged[kv.Key] = Math.Max(localVal, kv.Value);
                                else
                                    merged[kv.Key] = kv.Value;
                            }
                        }
                    }
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"Firebase GET status: {response.StatusCode}");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Błąd pobierania historii kroków z Firebase: {ex.Message}");
            }
        }

        // Dzisiejszy dzień zawsze bierze wyższą wartość (chmura vs aktywny licznik na telefonie)
        int currentToday = merged.TryGetValue(todayDateKey, out int existingToday)
            ? Math.Max(existingToday, todaySteps)
            : Math.Max(0, todaySteps);

        merged[todayDateKey] = currentToday;
        SaveLocalCache(uid, merged);

        return merged;
    }

    public StepStatsSummary CalculateSummary(Dictionary<string, int> history, DateTime referenceDate)
    {
        // Poniedziałek bieżącego tygodnia (Poniedziałek = początek, Niedziela = koniec)
        int diffFromMonday = ((int)referenceDate.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
        DateTime weekStart = referenceDate.Date.AddDays(-diffFromMonday);
        DateTime weekEnd = weekStart.AddDays(6);

        int weeklySum = 0;
        int maxSteps = 0;
        DateTime? maxDate = null;

        var parsedEntries = new List<(DateTime Date, string Key, int Steps)>();

        foreach (var kv in history)
        {
            if (DateTime.TryParseExact(kv.Key, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime entryDate))
            {
                int safeSteps = Math.Max(0, kv.Value);
                parsedEntries.Add((entryDate.Date, kv.Key, safeSteps));

                if (entryDate.Date >= weekStart && entryDate.Date <= weekEnd)
                {
                    weeklySum += safeSteps;
                }

                if (safeSteps > maxSteps || (safeSteps == maxSteps && maxSteps > 0 && maxDate == null))
                {
                    maxSteps = safeSteps;
                    maxDate = entryDate.Date;
                }
            }
        }

        var culture = new CultureInfo("pl-PL");
        var recentDays = parsedEntries
            .OrderByDescending(x => x.Date)
            .Take(7)
            .Select(x => new StepHistoryItem
            {
                DateKey = x.Key,
                DisplayDate = x.Date == referenceDate.Date
                    ? $"Dzisiaj ({x.Date:dd.MM})"
                    : x.Date == referenceDate.Date.AddDays(-1)
                        ? $"Wczoraj ({x.Date:dd.MM})"
                        : x.Date.ToString("dd.MM.yyyy"),
                DayName = culture.TextInfo.ToTitleCase(x.Date.ToString("dddd", culture)),
                Steps = x.Steps
            })
            .ToList();

        return new StepStatsSummary
        {
            WeeklySteps = weeklySum,
            RecordSteps = maxSteps,
            RecordDateText = maxDate.HasValue && maxSteps > 0
                ? $"{maxSteps:N0} kroków ({maxDate.Value:dd.MM.yyyy})"
                : "Brak rekordów",
            RecentDays = recentDays
        };
    }

    private static Dictionary<string, int> LoadLocalCache(string uid)
    {
        try
        {
            string raw = Preferences.Default.Get(CachePrefix + uid, string.Empty);
            if (!string.IsNullOrWhiteSpace(raw))
            {
                return JsonSerializer.Deserialize<Dictionary<string, int>>(raw) ?? new();
            }
        }
        catch { }

        return new Dictionary<string, int>();
    }

    private static void SaveLocalCache(string uid, Dictionary<string, int> data)
    {
        try
        {
            string json = JsonSerializer.Serialize(data);
            Preferences.Default.Set(CachePrefix + uid, json);
        }
        catch { }
    }
}