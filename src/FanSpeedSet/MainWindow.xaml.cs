using System.Collections.ObjectModel;
using FanSpeedSet.Diagnostics;
using FanSpeedSet.Hardware;
using FanSpeedSet.Settings;
using FanSpeedSet.Tray;
using FanSpeedSet.ViewModels;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

namespace FanSpeedSet;

public sealed partial class MainWindow : Window
{
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private readonly Dictionary<FanChannelViewModel, CancellationTokenSource> _pendingBoostChanges = [];
    private readonly Dictionary<FanChannelViewModel, CancellationTokenSource> _periodicReapplySchedules = [];
    private readonly FanSettingsStore _settingsStore = new();
    private readonly DispatcherTimer _refreshTimer;
    private readonly AppWindow _appWindow;
    private readonly TrayIconService _trayIcon;
    private AwccController? _controller;
    private bool _isClosing;
    private bool _exitRequested;
    private bool _closePromptOpen;

    public MainWindow()
    {
        StartupLog.Write("MainWindow constructor entered");
        InitializeComponent();
        StartupLog.Write("MainWindow.InitializeComponent completed");
        Title = "Alienware Fan Speed Set";
        Closed += MainWindow_Closed;

        StartupLog.Write("Resolving AppWindow");
        var windowHandle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(windowHandle);
        _appWindow = AppWindow.GetFromWindowId(windowId);
        _appWindow.Resize(new SizeInt32(780, 760));
        _appWindow.SetIcon(GetIconPath());
        _appWindow.Closing += AppWindow_Closing;
        ApplyDarkTitleBar(_appWindow.TitleBar);
        _trayIcon = new TrayIconService(
            GetIconPath(),
            () => DispatcherQueue.TryEnqueue(ShowFromTray),
            () => DispatcherQueue.TryEnqueue(RequestExit));
        StartupLog.Write("AppWindow resized");

        _refreshTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2)
        };
        _refreshTimer.Tick += RefreshTimer_Tick;
        StartupLog.Write("Refresh timer initialized");
    }

    private static string GetIconPath()
    {
        return Path.Combine(AppContext.BaseDirectory, "Assets", "FanSpeedSet.ico");
    }

    private void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_exitRequested)
        {
            return;
        }

        args.Cancel = true;
        switch (_settingsStore.LoadClosePreference())
        {
            case CloseBehaviorPreference.MinimizeToTray:
                HideToTray();
                break;
            case CloseBehaviorPreference.Exit:
                DispatcherQueue.TryEnqueue(RequestExit);
                break;
            default:
                _ = PromptForCloseBehaviorAsync();
                break;
        }
    }

    private async Task PromptForCloseBehaviorAsync()
    {
        if (_closePromptOpen)
        {
            return;
        }

        _closePromptOpen = true;
        try
        {
            var rememberChoice = new CheckBox
            {
                Content = "Remember my choice (don't ask again)",
                Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["PrimaryTextBrush"]
            };
            var content = new StackPanel { Spacing = 14 };
            content.Children.Add(new TextBlock
            {
                Text = "Keep fan monitoring and periodic reapply running in the notification area, or close the app completely?",
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 430
            });
            content.Children.Add(rememberChoice);

            var dialog = new ContentDialog
            {
                XamlRoot = RootGrid.XamlRoot,
                Title = "Close Fan Speed Set?",
                Content = content,
                PrimaryButtonText = "Minimize to tray",
                SecondaryButtonText = "Close app",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Primary
            };
            var result = await dialog.ShowAsync();

            if (result == ContentDialogResult.Primary)
            {
                if (rememberChoice.IsChecked == true)
                {
                    SaveClosePreference(CloseBehaviorPreference.MinimizeToTray);
                }
                HideToTray();
            }
            else if (result == ContentDialogResult.Secondary)
            {
                if (rememberChoice.IsChecked == true)
                {
                    SaveClosePreference(CloseBehaviorPreference.Exit);
                }
                RequestExit();
            }
        }
        finally
        {
            _closePromptOpen = false;
        }
    }

    private void SaveClosePreference(CloseBehaviorPreference preference)
    {
        try
        {
            _settingsStore.SaveClosePreference(preference);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            StartupLog.Write($"Close preference save failed: {exception}");
        }
    }

    private void HideToTray()
    {
        _appWindow.Hide();
    }

    private void ShowFromTray()
    {
        _appWindow.Show();
        Activate();
    }

    private void RequestExit()
    {
        _exitRequested = true;
        Close();
    }

    private static void ApplyDarkTitleBar(AppWindowTitleBar titleBar)
    {
        var background = Windows.UI.Color.FromArgb(255, 9, 13, 11);
        var foreground = Windows.UI.Color.FromArgb(255, 243, 247, 244);
        var hover = Windows.UI.Color.FromArgb(255, 40, 49, 44);
        var pressed = Windows.UI.Color.FromArgb(255, 61, 73, 67);
        var inactiveForeground = Windows.UI.Color.FromArgb(255, 150, 160, 154);

        titleBar.BackgroundColor = background;
        titleBar.ForegroundColor = foreground;
        titleBar.InactiveBackgroundColor = background;
        titleBar.InactiveForegroundColor = inactiveForeground;
        titleBar.ButtonBackgroundColor = background;
        titleBar.ButtonForegroundColor = foreground;
        titleBar.ButtonHoverBackgroundColor = hover;
        titleBar.ButtonHoverForegroundColor = foreground;
        titleBar.ButtonPressedBackgroundColor = pressed;
        titleBar.ButtonPressedForegroundColor = foreground;
        titleBar.ButtonInactiveBackgroundColor = background;
        titleBar.ButtonInactiveForegroundColor = inactiveForeground;
    }

    internal ObservableCollection<FanChannelViewModel> FanChannels { get; } = [];

    private async void RootGrid_Loaded(object sender, RoutedEventArgs e)
    {
        RootGrid.Loaded -= RootGrid_Loaded;
        await InitializeHardwareAsync();
    }

    private async Task InitializeHardwareAsync()
    {
        SetBusy(true);
        try
        {
            var connection = await Task.Run(ConnectAndDiscover);
            _controller = connection.Controller;
            var savedSettings = _settingsStore.Load();

            FanChannels.Clear();
            foreach (var fan in connection.Discovery.Fans)
            {
                var channel = new FanChannelViewModel(fan);
                channel.BoostRequested += Channel_BoostRequested;
                channel.ReapplySettingsChanged += Channel_ReapplySettingsChanged;
                FanChannels.Add(channel);
            }

            UpdateReadings(connection.Readings);
            foreach (var channel in FanChannels)
            {
                if (savedSettings.TryGetValue(FanSettingsStore.GetKey(channel.Device), out var settings))
                {
                    channel.RestoreSettings(settings);
                }

                RestartPeriodicReapply(connection.Controller, channel, applyImmediately: true);
            }
            HardwareText.Text = $"Alienware firmware / {connection.Discovery.ApiName}";
            StatusInfoBar.Title = "Hardware ready";
            StatusInfoBar.Message = $"{FanChannels.Count} supported CPU/GPU fan channel{(FanChannels.Count == 1 ? string.Empty : "s")} detected.";
            StatusInfoBar.Severity = InfoBarSeverity.Success;
            RefreshButton.IsEnabled = true;
            ControlFooter.Visibility = Visibility.Visible;
            _refreshTimer.Start();
        }
        catch (Exception exception)
        {
            StartupLog.Write($"Hardware initialization failed: {exception}");
            HardwareText.Text = "No supported firmware fan controls";
            StatusInfoBar.Title = "Fan control unavailable";
            StatusInfoBar.Message = GetUserMessage(exception);
            StatusInfoBar.Severity = InfoBarSeverity.Error;
        }
        finally
        {
            SetBusy(false);
        }
    }

    private static HardwareConnection ConnectAndDiscover()
    {
        var controller = AwccController.Connect();
        try
        {
            var discovery = controller.Discover();
            return new HardwareConnection(controller, discovery, controller.ReadAll());
        }
        catch
        {
            controller.Dispose();
            throw;
        }
    }

    private async void RefreshTimer_Tick(object? sender, object e)
    {
        await RefreshReadingsAsync(false);
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        if (_controller is null)
        {
            await InitializeHardwareAsync();
        }
        else
        {
            await RefreshReadingsAsync(true);
        }
    }

    private async Task RefreshReadingsAsync(bool showErrors)
    {
        if (_controller is null || _isClosing || !await _operationGate.WaitAsync(0))
        {
            return;
        }

        try
        {
            var readings = await Task.Run(_controller.ReadAll);
            UpdateReadings(readings);
        }
        catch (Exception exception) when (showErrors)
        {
            ShowOperationError("Refresh failed", exception);
        }
        catch
        {
            // A later manual refresh reports transient firmware read failures.
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private void Channel_BoostRequested(object? sender, EventArgs e)
    {
        if (_controller is not { } controller || sender is not FanChannelViewModel channel)
        {
            return;
        }

        if (_pendingBoostChanges.Remove(channel, out var previous))
        {
            previous.Cancel();
        }

        var cancellation = new CancellationTokenSource();
        _pendingBoostChanges[channel] = cancellation;
        channel.ApplyStatus = "Waiting to apply...";
        _ = ApplyBoostAfterDelayAsync(controller, channel, cancellation);
    }

    private void Channel_ReapplySettingsChanged(
        object? sender,
        ReapplySettingsChangedEventArgs e)
    {
        if (_controller is not { } controller || sender is not FanChannelViewModel channel)
        {
            return;
        }

        SaveSettings();
        RestartPeriodicReapply(controller, channel, e.ApplyImmediately);
    }

    private async Task ApplyBoostAfterDelayAsync(
        AwccController controller,
        FanChannelViewModel channel,
        CancellationTokenSource cancellation)
    {
        var lockTaken = false;
        try
        {
            await Task.Delay(300, cancellation.Token);
            await _operationGate.WaitAsync(cancellation.Token);
            lockTaken = true;
            channel.IsApplying = true;
            var requestedBoost = (int)Math.Round(channel.RequestedBoost);
            channel.ApplyStatus = "Applying...";
            await Task.Run(
                () => controller.ApplyBoost(channel.Device, requestedBoost),
                cancellation.Token);
            var readings = await Task.Run(controller.ReadAll, cancellation.Token);
            UpdateReadings(readings);
            channel.ApplyStatus = $"Applied automatically at {requestedBoost}%";
            SaveSettings();
            RestartPeriodicReapply(controller, channel, applyImmediately: false);
            StatusInfoBar.Title = "Manual boost active";
            StatusInfoBar.Message = "Use Restore automatic to return all fan channels to the original firmware profile.";
            StatusInfoBar.Severity = InfoBarSeverity.Warning;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            channel.ApplyStatus = "Apply failed";
            ShowOperationError("Fan change failed", exception);
        }
        finally
        {
            if (_pendingBoostChanges.TryGetValue(channel, out var current) && current == cancellation)
            {
                _pendingBoostChanges.Remove(channel);
            }

            cancellation.Dispose();
            if (lockTaken)
            {
                channel.IsApplying = false;
                _operationGate.Release();
            }
        }
    }

    private void RestartPeriodicReapply(
        AwccController controller,
        FanChannelViewModel channel,
        bool applyImmediately)
    {
        if (_periodicReapplySchedules.Remove(channel, out var existing))
        {
            existing.Cancel();
        }

        if (!channel.PeriodicReapplyEnabled || _isClosing)
        {
            return;
        }

        var cancellation = new CancellationTokenSource();
        _periodicReapplySchedules[channel] = cancellation;
        _ = RunPeriodicReapplyAsync(controller, channel, applyImmediately, cancellation);
    }

    private async Task RunPeriodicReapplyAsync(
        AwccController controller,
        FanChannelViewModel channel,
        bool applyImmediately,
        CancellationTokenSource cancellation)
    {
        try
        {
            if (applyImmediately)
            {
                await ReapplyChannelAsync(controller, channel, cancellation.Token);
            }

            while (!cancellation.IsCancellationRequested)
            {
                var interval = ToTimerInterval(channel.ReapplyIntervalMinutes);
                await Task.Delay(interval, cancellation.Token);
                await ReapplyChannelAsync(controller, channel, cancellation.Token);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (_periodicReapplySchedules.TryGetValue(channel, out var current) && current == cancellation)
            {
                _periodicReapplySchedules.Remove(channel);
            }

            cancellation.Dispose();
        }
    }

    private static TimeSpan ToTimerInterval(double minutes)
    {
        return TimeSpan.FromMinutes(Math.Min(minutes, TimeSpan.MaxValue.TotalMinutes));
    }

    private async Task ReapplyChannelAsync(
        AwccController controller,
        FanChannelViewModel channel,
        CancellationToken cancellationToken)
    {
        await _operationGate.WaitAsync(cancellationToken);
        channel.IsApplying = true;
        try
        {
            var requestedBoost = (int)Math.Round(channel.RequestedBoost);
            channel.ApplyStatus = $"Reapplying {requestedBoost}%...";
            await Task.Run(
                () => controller.ApplyBoost(channel.Device, requestedBoost),
                cancellationToken);
            channel.ApplyStatus = $"Reapplied {requestedBoost}% at {DateTime.Now:t}";
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            channel.ApplyStatus = "Periodic reapply failed";
            ShowOperationError("Fan reapply failed", exception);
        }
        finally
        {
            channel.IsApplying = false;
            _operationGate.Release();
        }
    }

    private void SaveSettings()
    {
        try
        {
            _settingsStore.Save(FanChannels);
        }
        catch (IOException exception)
        {
            StartupLog.Write($"Settings save failed: {exception}");
        }
        catch (UnauthorizedAccessException exception)
        {
            StartupLog.Write($"Settings save failed: {exception}");
        }
    }

    private async void RestoreButton_Click(object sender, RoutedEventArgs e)
    {
        if (_controller is null)
        {
            return;
        }

        await _operationGate.WaitAsync();
        SetBusy(true);
        try
        {
            await Task.Run(_controller.RestoreAutomaticControl);
            var readings = await Task.Run(_controller.ReadAll);
            UpdateReadings(readings);
            foreach (var channel in FanChannels)
            {
                channel.PeriodicReapplyEnabled = false;
                channel.ApplyStatus = "Firmware controlled";
            }
            SaveSettings();

            StatusInfoBar.Title = "Automatic control restored";
            StatusInfoBar.Message = "The original Alienware thermal profile is active and periodic reapply is off.";
            StatusInfoBar.Severity = InfoBarSeverity.Success;
        }
        catch (Exception exception)
        {
            ShowOperationError("Restore failed", exception);
        }
        finally
        {
            SetBusy(false);
            _operationGate.Release();
        }
    }

    private void UpdateReadings(IReadOnlyList<FanReading> readings)
    {
        foreach (var reading in readings)
        {
            FanChannels.FirstOrDefault(channel => channel.Device == reading.Device)?.Update(reading);
        }
    }

    private void SetBusy(bool isBusy)
    {
        BusyIndicator.Visibility = isBusy ? Visibility.Visible : Visibility.Collapsed;
        RefreshButton.IsEnabled = !isBusy;
        RestoreButton.IsEnabled = !isBusy && _controller is not null;
    }

    private void ShowOperationError(string title, Exception exception)
    {
        StatusInfoBar.Title = title;
        StatusInfoBar.Message = GetUserMessage(exception);
        StatusInfoBar.Severity = InfoBarSeverity.Error;
    }

    private static string GetUserMessage(Exception exception)
    {
        return exception is AwccException
            ? exception.Message
            : "The Alienware firmware interface returned an unexpected error. " + exception.Message;
    }

    private void MainWindow_Closed(object sender, WindowEventArgs args)
    {
        _isClosing = true;
        _trayIcon.Dispose();
        _refreshTimer.Stop();
        foreach (var cancellation in _pendingBoostChanges.Values)
        {
            cancellation.Cancel();
        }
        _pendingBoostChanges.Clear();
        foreach (var cancellation in _periodicReapplySchedules.Values)
        {
            cancellation.Cancel();
        }
        _periodicReapplySchedules.Clear();

        if (_controller is not null)
        {
            if (RestoreOnExitCheckBox.IsChecked == true && _controller.IsManualControlActive)
            {
                try
                {
                    _controller.RestoreAutomaticControl();
                }
                catch
                {
                    // The window is gone; firmware or AWCC will recover the profile on its next change.
                }
            }

            _controller.Dispose();
        }
    }

    private sealed record HardwareConnection(
        AwccController Controller,
        AwccDiscoveryResult Discovery,
        IReadOnlyList<FanReading> Readings);
}