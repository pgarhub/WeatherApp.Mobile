namespace WeatherApp.Mobile.Services;

public class BiometricService
{
    public Task<(bool IsAuthenticated, string Message)> AuthenticateAsync(
        string title = "Autoryzacja biometryczna",
        string subtitle = "Przyłóż palec do czytnika")
    {
#if ANDROID
        if (!OperatingSystem.IsAndroidVersionAtLeast(28))
        {
            return Task.FromResult((false, "Wymagany Android 9+"));
        }

        var activity = Platform.CurrentActivity;
        if (activity?.MainExecutor == null)
        {
            return Task.FromResult((false, "Błąd okna aplikacji"));
        }

        var tcs = new TaskCompletionSource<(bool, string)>();
        var cancellationSignal = new Android.OS.CancellationSignal();

        var prompt = new Android.Hardware.Biometrics.BiometricPrompt.Builder(activity)
            .SetTitle(title)
            .SetSubtitle(subtitle)
            .SetNegativeButton("Anuluj", activity.MainExecutor, new CancelClickListener(tcs))
            .Build();

        prompt.Authenticate(cancellationSignal, activity.MainExecutor, new AuthCallback(tcs));
        return tcs.Task;
#else
        return Task.FromResult((true, "Odblokowane"));
#endif
    }

#if ANDROID
    private sealed class CancelClickListener(TaskCompletionSource<(bool, string)> tcs)
        : Java.Lang.Object, Android.Content.IDialogInterfaceOnClickListener
    {
        public void OnClick(Android.Content.IDialogInterface? dialog, int which)
        {
            tcs.TrySetResult((false, "Anulowano"));
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android28.0")]
    private sealed class AuthCallback(TaskCompletionSource<(bool, string)> tcs)
        : Android.Hardware.Biometrics.BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(
            Android.Hardware.Biometrics.BiometricPrompt.AuthenticationResult? result)
        {
            base.OnAuthenticationSucceeded(result);
            tcs.TrySetResult((true, "Odblokowane"));
        }

        public override void OnAuthenticationFailed()
        {
            base.OnAuthenticationFailed();
        }

        public override void OnAuthenticationError(
            Android.Hardware.Biometrics.BiometricErrorCode errorCode,
            Java.Lang.ICharSequence? errString)
        {
            base.OnAuthenticationError(errorCode, errString);
            string msg = errorCode == Android.Hardware.Biometrics.BiometricErrorCode.NoBiometrics
                ? "Dodaj odcisk w telefonie"
                : (errString?.ToString() ?? "Zablokowane");
            tcs.TrySetResult((false, msg));
        }
    }
#endif
}