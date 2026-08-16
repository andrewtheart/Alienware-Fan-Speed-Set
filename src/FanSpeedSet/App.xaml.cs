using FanSpeedSet.Diagnostics;
using Microsoft.UI.Xaml;

namespace FanSpeedSet;

public partial class App : Application
{
    private Window? _window;

    public App()
    {
        StartupLog.Begin();
        StartupLog.Write("App constructor entered");
        UnhandledException += (_, eventArgs) =>
            StartupLog.Write($"Unhandled exception: {eventArgs.Exception}");
        RequestedTheme = ApplicationTheme.Dark;
        InitializeComponent();
        StartupLog.Write("App.InitializeComponent completed");
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        StartupLog.Write("App.OnLaunched entered");
        _window = new MainWindow();
        StartupLog.Write("MainWindow constructor completed");
        _window.Activate();
        StartupLog.Write("MainWindow.Activate completed");
    }
}