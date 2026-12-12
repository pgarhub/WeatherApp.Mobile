using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WeatherApp.Mobile.Services;

public class AuthResult
{
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
    public string? Login { get; set; }
    public string? IdToken { get; set; }
    public string? UserId { get; set; }
}

public partial class FirebaseAuthService
{
    private const string ApiKey = "AIzaSyD5bvv8_r_Pli9J2t5aFnxvTt4p3q5-KSo";
    private const string SyntheticDomain = "smartweather.app";

    private const string TokenKey = "firebase_id_token";
    private const string RefreshTokenKey = "firebase_refresh_token";
    private const string LoginKey = "firebase_user_login";
    private const string UserIdKey = "firebase_user_id";

    private readonly HttpClient _httpClient;

    public FirebaseAuthService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
    }

    public static bool TryNormalizeLogin(string? rawLogin, out string normalizedLogin, out string? validationError)
    {
        normalizedLogin = (rawLogin ?? string.Empty).Trim().ToLowerInvariant();
        validationError = null;

        if (string.IsNullOrWhiteSpace(normalizedLogin))
        {
            validationError = "Podaj login.";
            return false;
        }

        if (normalizedLogin.Length is < 3 or > 30)
        {
            validationError = "Login musi mieć od 3 do 30 znaków.";
            return false;
        }

        if (!AllowedLoginRegex().IsMatch(normalizedLogin))
        {
            validationError = "Dozwolone znaki w loginie: a-z, 0-9, ._@-";
            return false;
        }

        return true;
    }

    private static string ToSyntheticEmail(string normalizedLogin) =>
        $"{normalizedLogin}@{SyntheticDomain}";

    public async Task<AuthResult> RegisterAsync(string login, string password)
    {
        if (!TryNormalizeLogin(login, out string normalizedLogin, out string? loginError))
            return new AuthResult { Success = false, ErrorMessage = loginError };

        if (string.IsNullOrEmpty(password) || password.Length < 6)
            return new AuthResult { Success = false, ErrorMessage = "Hasło musi mieć minimum 6 znaków." };

        string url = $"https://identitytoolkit.googleapis.com/v1/accounts:signUp?key={ApiKey}";
        var payload = new
        {
            email = ToSyntheticEmail(normalizedLogin),
            password,
            returnSecureToken = true
        };

        return await SendAuthRequestAsync(url, payload, normalizedLogin);
    }

    public async Task<AuthResult> LoginAsync(string login, string password)
    {
        if (!TryNormalizeLogin(login, out string normalizedLogin, out string? loginError))
            return new AuthResult { Success = false, ErrorMessage = loginError };

        if (string.IsNullOrEmpty(password))
            return new AuthResult { Success = false, ErrorMessage = "Podaj hasło." };

        string url = $"https://identitytoolkit.googleapis.com/v1/accounts:signInWithPassword?key={ApiKey}";
        var payload = new
        {
            email = ToSyntheticEmail(normalizedLogin),
            password,
            returnSecureToken = true
        };

        return await SendAuthRequestAsync(url, payload, normalizedLogin);
    }

    private async Task<AuthResult> SendAuthRequestAsync(string url, object payload, string normalizedLogin)
    {
        try
        {
            using HttpResponseMessage response = await _httpClient.PostAsJsonAsync(url, payload);
            string body = await response.Content.ReadAsStringAsync();

            using JsonDocument doc = JsonDocument.Parse(body);
            JsonElement root = doc.RootElement;

            if (!response.IsSuccessStatusCode)
            {
                string firebaseCode = root.TryGetProperty("error", out JsonElement err) &&
                                      err.TryGetProperty("message", out JsonElement msg)
                    ? msg.GetString() ?? "UNKNOWN_ERROR"
                    : "UNKNOWN_ERROR";

                return new AuthResult
                {
                    Success = false,
                    ErrorMessage = MapFirebaseError(firebaseCode)
                };
            }

            string idToken = root.GetProperty("idToken").GetString() ?? string.Empty;
            string refreshToken = root.TryGetProperty("refreshToken", out JsonElement rt)
                ? rt.GetString() ?? string.Empty
                : string.Empty;
            string localId = root.TryGetProperty("localId", out JsonElement uid)
                ? uid.GetString() ?? string.Empty
                : string.Empty;

            await SecureStorage.Default.SetAsync(TokenKey, idToken);
            await SecureStorage.Default.SetAsync(RefreshTokenKey, refreshToken);
            await SecureStorage.Default.SetAsync(LoginKey, normalizedLogin);
            await SecureStorage.Default.SetAsync(UserIdKey, localId);

            return new AuthResult
            {
                Success = true,
                Login = normalizedLogin,
                IdToken = idToken,
                UserId = localId
            };
        }
        catch (HttpRequestException)
        {
            return new AuthResult { Success = false, ErrorMessage = "Brak połączenia z internetem." };
        }
        catch (Exception ex)
        {
            return new AuthResult { Success = false, ErrorMessage = $"Błąd uwierzytelniania: {ex.Message}" };
        }
    }

    public async Task<string?> GetSavedLoginAsync() =>
        await SecureStorage.Default.GetAsync(LoginKey);

    public async Task<string?> GetSavedIdTokenAsync() =>
        await SecureStorage.Default.GetAsync(TokenKey);

    public async Task<string?> GetSavedUserIdAsync() =>
        await SecureStorage.Default.GetAsync(UserIdKey);

    public Task SignOutAsync()
    {
        SecureStorage.Default.Remove(TokenKey);
        SecureStorage.Default.Remove(RefreshTokenKey);
        SecureStorage.Default.Remove(LoginKey);
        SecureStorage.Default.Remove(UserIdKey);
        return Task.CompletedTask;
    }

    private static string MapFirebaseError(string code)
    {
        string cleanCode = code.Split(':')[0].Trim();
        return cleanCode switch
        {
            "EMAIL_EXISTS" => "Taki login jest już zajęty.",
            "EMAIL_NOT_FOUND" or "INVALID_LOGIN_CREDENTIALS" => "Nieprawidłowy login lub hasło.",
            "INVALID_PASSWORD" => "Nieprawidłowe hasło.",
            "USER_DISABLED" => "Konto zostało zablokowane.",
            "TOO_MANY_ATTEMPTS_TRY_LATER" => "Za dużo prób. Spróbuj później.",
            "WEAK_PASSWORD" => "Hasło jest za słabe (min. 6 znaków).",
            _ => $"Błąd Firebase: {cleanCode}"
        };
    }

    [GeneratedRegex("^[a-z0-9._@-]{3,30}$")]
    private static partial Regex AllowedLoginRegex();
}