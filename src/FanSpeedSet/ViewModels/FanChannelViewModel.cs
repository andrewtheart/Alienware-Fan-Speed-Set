using System.ComponentModel;
using System.Runtime.CompilerServices;
using FanSpeedSet.Hardware;

namespace FanSpeedSet.ViewModels;

internal sealed record FanChannelSettings(
    double RequestedBoost,
    bool PeriodicReapplyEnabled,
    double ReapplyIntervalMinutes);

internal sealed class ReapplySettingsChangedEventArgs(bool applyImmediately) : EventArgs
{
    public bool ApplyImmediately { get; } = applyImmediately;
}

internal sealed class FanChannelViewModel : INotifyPropertyChanged
{
    private const double DefaultReapplyIntervalMinutes = 5;

    private double _requestedBoost;
    private string _rpmText = "-- RPM";
    private string _readingSummary = "Waiting for reading";
    private string _applyStatus = "Firmware controlled";
    private bool _isApplying;
    private bool _hasInitialBoost;
    private bool _isInitialized;
    private bool _periodicReapplyEnabled;
    private double _reapplyIntervalMinutes = DefaultReapplyIntervalMinutes;
    private bool _isRestoringSettings;

    public FanChannelViewModel(FanDevice device)
    {
        Device = device;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    internal FanDevice Device { get; }

    public string DisplayName => Device.DisplayName;

    public string DetailText => Device.MaxRpm is > 0
        ? $"Firmware channel {Device.HardwareId} / maximum {Device.MaxRpm:N0} RPM"
        : $"Firmware channel {Device.HardwareId}";

    public double RequestedBoost
    {
        get => _requestedBoost;
        set
        {
            if (double.IsNaN(value))
            {
                return;
            }

            if (SetField(ref _requestedBoost, Math.Clamp(Math.Round(value), 0, 100)))
            {
                OnPropertyChanged(nameof(RequestedBoostText));
                if (_isInitialized && !_isRestoringSettings)
                {
                    BoostRequested?.Invoke(this, EventArgs.Empty);
                }
            }
        }
    }

    public string RequestedBoostText => $"{RequestedBoost:0}% requested";

    public bool PeriodicReapplyEnabled
    {
        get => _periodicReapplyEnabled;
        set
        {
            if (SetField(ref _periodicReapplyEnabled, value) && !_isRestoringSettings)
            {
                OnPropertyChanged(nameof(ReapplyDescription));
                ReapplySettingsChanged?.Invoke(
                    this,
                    new ReapplySettingsChangedEventArgs(applyImmediately: value));
            }
        }
    }

    public double ReapplyIntervalMinutes
    {
        get => _reapplyIntervalMinutes;
        set
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return;
            }

            var normalized = Math.Max(1, Math.Round(value));
            if (SetField(ref _reapplyIntervalMinutes, normalized) && !_isRestoringSettings)
            {
                OnPropertyChanged(nameof(ReapplyDescription));
                ReapplySettingsChanged?.Invoke(
                    this,
                    new ReapplySettingsChangedEventArgs(applyImmediately: false));
            }
        }
    }

    public string ReapplyDescription => PeriodicReapplyEnabled
        ? $"Reapply every {ReapplyIntervalMinutes:0} min"
        : "Periodic reapply off";

    public string RpmText
    {
        get => _rpmText;
        private set => SetField(ref _rpmText, value);
    }

    public string ReadingSummary
    {
        get => _readingSummary;
        private set => SetField(ref _readingSummary, value);
    }

    public string ApplyStatus
    {
        get => _applyStatus;
        set => SetField(ref _applyStatus, value);
    }

    public bool IsApplying
    {
        get => _isApplying;
        set
        {
            if (SetField(ref _isApplying, value))
            {
                OnPropertyChanged(nameof(CanApply));
            }
        }
    }

    public bool CanApply => !IsApplying;

    internal void Update(FanReading reading)
    {
        RpmText = reading.Rpm is >= 0 ? $"{reading.Rpm:N0} RPM" : "-- RPM";
        var temperature = reading.TemperatureCelsius is >= 0
            ? $"{reading.TemperatureCelsius} C"
            : "temp --";
        var speed = reading.SpeedPercent is >= 0
            ? $"{reading.SpeedPercent}% speed"
            : "speed --";
        var boost = reading.BoostPercent is >= 0
            ? $"{reading.BoostPercent}% boost"
            : "boost --";
        ReadingSummary = $"{temperature} / {speed} / {boost}";

        if (!_hasInitialBoost && reading.BoostPercent is >= 0)
        {
            _hasInitialBoost = true;
            RequestedBoost = reading.BoostPercent.Value;
        }

        _isInitialized = true;
    }

    internal event EventHandler? BoostRequested;

    internal event EventHandler<ReapplySettingsChangedEventArgs>? ReapplySettingsChanged;

    internal void RestoreSettings(FanChannelSettings settings)
    {
        _isRestoringSettings = true;
        try
        {
            RequestedBoost = settings.RequestedBoost;
            PeriodicReapplyEnabled = settings.PeriodicReapplyEnabled;
            ReapplyIntervalMinutes = settings.ReapplyIntervalMinutes;
            OnPropertyChanged(nameof(ReapplyDescription));
        }
        finally
        {
            _isRestoringSettings = false;
        }
    }

    internal FanChannelSettings ExportSettings()
    {
        return new FanChannelSettings(
            RequestedBoost,
            PeriodicReapplyEnabled,
            ReapplyIntervalMinutes);
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}