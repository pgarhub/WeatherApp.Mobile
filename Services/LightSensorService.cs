using System;
using System.Threading;
using Microsoft.Maui.ApplicationModel;
#if ANDROID
using Android.Content;
using Android.Hardware;
#endif

namespace WeatherApp.Mobile.Services;

public sealed class LightSensorService : IDisposable
{
    private const float DarkThresholdLux = 30f; // < 30 lx = ciemno (księżyc), >= 30 lx = jasno (słońce)
    private static readonly TimeSpan HoldDuration = TimeSpan.FromSeconds(3);

    private readonly object _lock = new();
    private Timer? _holdTimer;
    private bool _pendingBright;
    private bool _hasPendingChange;

    public event Action<bool, float>? LightChanged;

    public bool IsBright { get; private set; } = true;
    public float CurrentLux { get; private set; }
    public bool IsListening { get; private set; }

#if ANDROID
    private readonly LightListener? _listener;
    private readonly SensorManager? _sensorManager;
    private readonly Sensor? _lightSensor;

    public LightSensorService()
    {
        var context = Android.App.Application.Context;
        _sensorManager = context.GetSystemService(Context.SensorService) as SensorManager;
        _lightSensor = _sensorManager?.GetDefaultSensor(SensorType.Light);
        if (_lightSensor != null)
        {
            _listener = new LightListener(this);
        }
    }

    public void Start()
    {
        if (IsListening || _sensorManager == null || _lightSensor == null || _listener == null)
            return;

        _sensorManager.RegisterListener(_listener, _lightSensor, SensorDelay.Ui);
        IsListening = true;
    }

    public void Stop()
    {
        if (!IsListening)
            return;

        _sensorManager?.UnregisterListener(_listener);
        CancelPendingChange();
        IsListening = false;
    }

    private void OnSensorReading(float lux)
    {
        float safeLux = Math.Max(0f, lux);
        bool candidateBright = safeLux >= DarkThresholdLux;

        lock (_lock)
        {
            CurrentLux = safeLux;

            // Stan wrócił do aktualnie wyświetlanego — anulujemy odliczanie 3s
            if (candidateBright == IsBright)
            {
                CancelPendingChangeLocked();
                return;
            }

            // Nowy kierunek zmiany — startujemy lub podtrzymujemy 3-sekundowy timer
            if (!_hasPendingChange || _pendingBright != candidateBright)
            {
                _pendingBright = candidateBright;
                _hasPendingChange = true;
                _holdTimer?.Dispose();
                _holdTimer = new Timer(OnHoldElapsed, null, HoldDuration, Timeout.InfiniteTimeSpan);
            }
        }
    }

    private void OnHoldElapsed(object? state)
    {
        bool newBright;
        float reportedLux;

        lock (_lock)
        {
            if (!IsListening || !_hasPendingChange || _pendingBright == IsBright)
            {
                CancelPendingChangeLocked();
                return;
            }

            newBright = _pendingBright;
            reportedLux = CurrentLux;
            IsBright = newBright;
            CancelPendingChangeLocked();
        }

        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (IsListening)
            {
                LightChanged?.Invoke(newBright, reportedLux);
            }
        });
    }

    private void CancelPendingChange()
    {
        lock (_lock)
        {
            CancelPendingChangeLocked();
        }
    }

    private void CancelPendingChangeLocked()
    {
        _hasPendingChange = false;
        _holdTimer?.Dispose();
        _holdTimer = null;
    }

    private sealed class LightListener : Java.Lang.Object, ISensorEventListener
    {
        private readonly LightSensorService _owner;

        public LightListener(LightSensorService owner) => _owner = owner;

        public void OnAccuracyChanged(Sensor? sensor, SensorStatus accuracy) { }

        public void OnSensorChanged(SensorEvent? e)
        {
            if (e?.Values == null || e.Values.Count == 0)
                return;

            _owner.OnSensorReading(e.Values[0]);
        }
    }
#else
    public void Start() => IsListening = true;
    public void Stop()
    {
        CancelPendingChange();
        IsListening = false;
    }

    private void CancelPendingChange()
    {
        lock (_lock)
        {
            _hasPendingChange = false;
            _holdTimer?.Dispose();
            _holdTimer = null;
        }
    }
#endif

    public void Dispose()
    {
        Stop();
    }
}