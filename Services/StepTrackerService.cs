using System;

namespace WeatherApp.Mobile.Services;

public class StepTrackerService
{
    private const string KeyDate = "StepTracker_Date";
    private const string KeyBaseline = "StepTracker_BaselineSensor";
    private const string KeyTodaySteps = "StepTracker_TodaySteps";
    private const string KeyGoal = "StepTracker_Goal";
    private const string KeyGoalMessage = "StepTracker_GoalMessage";
    private const string KeyGoalReached = "StepTracker_GoalReached";

    public static StepTrackerService Instance { get; } = new();

    public event Action<int>? StepsUpdated;
    public event Action<string>? GoalReached;

    public int TodaySteps
    {
        get
        {
            EnsureTodayDate();
            return Preferences.Default.Get(KeyTodaySteps, 0);
        }
        private set => Preferences.Default.Set(KeyTodaySteps, value);
    }

    public int StepGoal
    {
        get => Preferences.Default.Get(KeyGoal, 10000);
        set
        {
            int validGoal = Math.Max(1, value);
            Preferences.Default.Set(KeyGoal, validGoal);

            // Jeśli nowy cel jest wyższy niż obecne kroki, odblokuj ponowne powiadomienie
            if (TodaySteps < validGoal)
            {
                Preferences.Default.Set(KeyGoalReached, false);
            }
            else
            {
                CheckGoalReached();
            }
        }
    }

    public string GoalMessage
    {
        get => Preferences.Default.Get(KeyGoalMessage, "Gratulacje! Osiągnąłeś dzisiejszy cel kroków!");
        set => Preferences.Default.Set(
            KeyGoalMessage,
            string.IsNullOrWhiteSpace(value)
                ? "Gratulacje! Osiągnąłeś dzisiejszy cel kroków!"
                : value.Trim());
    }

    public bool IsGoalReachedToday
    {
        get
        {
            EnsureTodayDate();
            return Preferences.Default.Get(KeyGoalReached, false);
        }
    }

    public void EnsureTodayDate()
    {
        string today = DateTime.Today.ToString("yyyy-MM-dd");
        string savedDate = Preferences.Default.Get(KeyDate, string.Empty);

        if (savedDate != today)
        {
            Preferences.Default.Set(KeyDate, today);
            Preferences.Default.Set(KeyTodaySteps, 0);
            Preferences.Default.Set(KeyBaseline, -1f);
            Preferences.Default.Set(KeyGoalReached, false);
            StepsUpdated?.Invoke(0);
        }
    }

    public void ProcessSensorReading(float totalStepsSinceBoot)
    {
        EnsureTodayDate();

        float baseline = Preferences.Default.Get(KeyBaseline, -1f);

        // Pierwszy odczyt w nowym dniu lub po restarcie telefonu (gdy licznik sprzętowy wyzerował się po reboot)
        if (baseline < 0f || totalStepsSinceBoot < baseline)
        {
            int alreadyCountedToday = Preferences.Default.Get(KeyTodaySteps, 0);
            baseline = totalStepsSinceBoot - alreadyCountedToday;
            Preferences.Default.Set(KeyBaseline, baseline);
        }

        int currentToday = Math.Max(0, (int)(totalStepsSinceBoot - baseline));

        if (currentToday != TodaySteps)
        {
            TodaySteps = currentToday;
            StepsUpdated?.Invoke(currentToday);
            CheckGoalReached();
        }
    }

    private void CheckGoalReached()
    {
        if (TodaySteps >= StepGoal && !IsGoalReachedToday)
        {
            Preferences.Default.Set(KeyGoalReached, true);
            string msg = GoalMessage;
            GoalReached?.Invoke(msg);

#if ANDROID
            AndroidStepServiceHelper.ShowGoalReachedNotification(msg, TodaySteps, StepGoal);
#endif
        }
    }

    public async Task StartTrackingAsync()
    {
        EnsureTodayDate();

#if ANDROID
        var activityStatus = await Permissions.CheckStatusAsync<Permissions.Sensors>();
        if (activityStatus != PermissionStatus.Granted)
        {
            activityStatus = await Permissions.RequestAsync<Permissions.Sensors>();
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            var notifStatus = await Permissions.CheckStatusAsync<Permissions.PostNotifications>();
            if (notifStatus != PermissionStatus.Granted)
            {
                await Permissions.RequestAsync<Permissions.PostNotifications>();
            }
        }

        AndroidStepServiceHelper.StartForegroundStepService();
#else
        await Task.CompletedTask;
#endif
    }
}

#if ANDROID
internal static class AndroidStepServiceHelper
{
    public const string TrackingChannelId = "step_tracking_channel";
    public const string GoalChannelId = "step_goal_channel";
    public const int TrackingNotificationId = 4101;
    public const int GoalNotificationId = 4102;

    public static void StartForegroundStepService()
    {
        var context = Android.App.Application.Context;
        var intent = new Android.Content.Intent(context, typeof(StepCounterForegroundService));

        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            context.StartForegroundService(intent);
        }
        else
        {
            context.StartService(intent);
        }
    }

    public static void EnsureChannels(Android.Content.Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;

        var manager = (Android.App.NotificationManager?)context.GetSystemService(Android.Content.Context.NotificationService);
        if (manager == null) return;

        var trackingChannel = new Android.App.NotificationChannel(
            TrackingChannelId,
            "Licznik kroków w tle",
            Android.App.NotificationImportance.Low)
        {
            Description = "Utrzymuje zliczanie kroków w tle"
        };
        manager.CreateNotificationChannel(trackingChannel);

        var goalChannel = new Android.App.NotificationChannel(
            GoalChannelId,
            "Osiągnięty cel kroków",
            Android.App.NotificationImportance.High)
        {
            Description = "Powiadomienia o osiągnięciu dziennego celu kroków"
        };
        manager.CreateNotificationChannel(goalChannel);
    }

    public static void ShowGoalReachedNotification(string message, int steps, int goal)
    {
        var context = Android.App.Application.Context;
        EnsureChannels(context);

        var manager = (Android.App.NotificationManager?)context.GetSystemService(Android.Content.Context.NotificationService);
        if (manager == null) return;

        var builder = new AndroidX.Core.App.NotificationCompat.Builder(context, GoalChannelId)
            .SetContentTitle($"Cel kroków osiągnięty! ({steps}/{goal})")
            .SetContentText(message)
            .SetStyle(new AndroidX.Core.App.NotificationCompat.BigTextStyle().BigText(message))
            .SetSmallIcon(Android.Resource.Drawable.IcDialogInfo)
            .SetPriority((int)Android.App.NotificationPriority.High)
            .SetAutoCancel(true);

        manager.Notify(GoalNotificationId, builder.Build());
    }
}

[Android.App.Service(
    Exported = false,
    ForegroundServiceType = Android.Content.PM.ForegroundService.TypeHealth)]
public class StepCounterForegroundService : Android.App.Service, Android.Hardware.ISensorEventListener
{
    private Android.Hardware.SensorManager? _sensorManager;
    private Android.Hardware.Sensor? _stepSensor;

    public override Android.OS.IBinder? OnBind(Android.Content.Intent? intent) => null;

    public override void OnCreate()
    {
        base.OnCreate();

        AndroidStepServiceHelper.EnsureChannels(this);

        var notification = new AndroidX.Core.App.NotificationCompat.Builder(this, AndroidStepServiceHelper.TrackingChannelId)
            .SetContentTitle("Licznik kroków aktywny")
            .SetContentText($"Dzisiaj: {StepTrackerService.Instance.TodaySteps} / {StepTrackerService.Instance.StepGoal} kroków")
            .SetSmallIcon(Android.Resource.Drawable.IcMenuDirections)
            .SetOngoing(true)
            .Build();

        if (OperatingSystem.IsAndroidVersionAtLeast(29))
        {
            StartForeground(
                AndroidStepServiceHelper.TrackingNotificationId,
                notification,
                Android.Content.PM.ForegroundService.TypeHealth);
        }
        else
        {
            StartForeground(AndroidStepServiceHelper.TrackingNotificationId, notification);
        }

        _sensorManager = (Android.Hardware.SensorManager?)GetSystemService(SensorService);
        _stepSensor = _sensorManager?.GetDefaultSensor(Android.Hardware.SensorType.StepCounter);

        if (_stepSensor != null)
        {
            _sensorManager?.RegisterListener(this, _stepSensor, Android.Hardware.SensorDelay.Normal);
        }
    }

    public override Android.App.StartCommandResult OnStartCommand(Android.Content.Intent? intent, Android.App.StartCommandFlags flags, int startId)
    {
        StepTrackerService.Instance.EnsureTodayDate();
        return Android.App.StartCommandResult.Sticky;
    }

    public void OnAccuracyChanged(Android.Hardware.Sensor? sensor, Android.Hardware.SensorStatus accuracy)
    {
    }

    public void OnSensorChanged(Android.Hardware.SensorEvent? e)
    {
        if (e?.Sensor?.Type == Android.Hardware.SensorType.StepCounter && e.Values is { Count: > 0 })
        {
            StepTrackerService.Instance.ProcessSensorReading(e.Values[0]);
            UpdateOngoingNotification();
        }
    }

    private void UpdateOngoingNotification()
    {
        var manager = (Android.App.NotificationManager?)GetSystemService(NotificationService);
        if (manager == null) return;

        var notification = new AndroidX.Core.App.NotificationCompat.Builder(this, AndroidStepServiceHelper.TrackingChannelId)
            .SetContentTitle("Licznik kroków aktywny")
            .SetContentText($"Dzisiaj: {StepTrackerService.Instance.TodaySteps} / {StepTrackerService.Instance.StepGoal} kroków")
            .SetSmallIcon(Android.Resource.Drawable.IcMenuDirections)
            .SetOngoing(true)
            .Build();

        manager.Notify(AndroidStepServiceHelper.TrackingNotificationId, notification);
    }

    public override void OnDestroy()
    {
        _sensorManager?.UnregisterListener(this);
        base.OnDestroy();
    }
}
#endif