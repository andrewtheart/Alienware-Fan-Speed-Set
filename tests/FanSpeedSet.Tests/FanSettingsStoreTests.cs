using FanSpeedSet.Hardware;
using FanSpeedSet.Settings;
using FanSpeedSet.ViewModels;

namespace FanSpeedSet.Tests;

[TestClass]
public sealed class FanSettingsStoreTests
{
    [TestMethod]
    public void SaveAndLoadRoundTripsSettingsByFirmwareChannel()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "FanSpeedSet.Tests",
            Guid.NewGuid().ToString("N"));
        var settingsPath = Path.Combine(directory, "settings.json");

        try
        {
            var channel = new FanChannelViewModel(new FanDevice(
                Index: 0,
                HardwareId: 0x32,
                Role: FanRole.Cpu,
                RoleIndex: 0,
                RoleCount: 1,
                TemperatureSensorId: 1,
                MaxRpm: 5000));
            channel.RestoreSettings(new FanChannelSettings(58, true, 9));
            var store = new FanSettingsStore(settingsPath);

            store.Save([channel]);
            var loaded = store.Load();

            Assert.IsTrue(loaded.TryGetValue("32", out var settings));
            Assert.IsNotNull(settings);
            Assert.AreEqual(58, settings.RequestedBoost);
            Assert.IsTrue(settings.PeriodicReapplyEnabled);
            Assert.AreEqual(9, settings.ReapplyIntervalMinutes);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }

    [TestMethod]
    public void InvalidSettingsFileFallsBackToDefaults()
    {
        var settingsPath = Path.Combine(
            Path.GetTempPath(),
            $"FanSpeedSet-invalid-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(settingsPath, "not json");
            var store = new FanSettingsStore(settingsPath);

            var loaded = store.Load();

            Assert.IsEmpty(loaded);
        }
        finally
        {
            File.Delete(settingsPath);
        }
    }

    [TestMethod]
    public void ClosePreferenceRoundTripsAndPreservesFanSettings()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "FanSpeedSet.Tests",
            Guid.NewGuid().ToString("N"));
        var settingsPath = Path.Combine(directory, "settings.json");

        try
        {
            var channel = CreateChannel(0x32, 61, true, 8);
            var store = new FanSettingsStore(settingsPath);
            store.Save([channel]);

            store.SaveClosePreference(CloseBehaviorPreference.MinimizeToTray);

            Assert.AreEqual(
                CloseBehaviorPreference.MinimizeToTray,
                store.LoadClosePreference());
            Assert.AreEqual(61, store.Load()["32"].RequestedBoost);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }

    [TestMethod]
    public void SavingFanSettingsPreservesRememberedClosePreference()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "FanSpeedSet.Tests",
            Guid.NewGuid().ToString("N"));
        var settingsPath = Path.Combine(directory, "settings.json");

        try
        {
            var store = new FanSettingsStore(settingsPath);
            store.SaveClosePreference(CloseBehaviorPreference.Exit);

            store.Save([CreateChannel(0x33, 45, false, 10)]);

            Assert.AreEqual(
                CloseBehaviorPreference.Exit,
                store.LoadClosePreference());
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }

    [TestMethod]
    public void MissingClosePreferenceDefaultsToAsk()
    {
        var settingsPath = Path.Combine(
            Path.GetTempPath(),
            $"FanSpeedSet-close-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(settingsPath, "{\"Fans\":{}}");
            var store = new FanSettingsStore(settingsPath);

            Assert.AreEqual(CloseBehaviorPreference.Ask, store.LoadClosePreference());
        }
        finally
        {
            File.Delete(settingsPath);
        }
    }

    private static FanChannelViewModel CreateChannel(
        byte hardwareId,
        double requestedBoost,
        bool periodicReapplyEnabled,
        double reapplyIntervalMinutes)
    {
        var channel = new FanChannelViewModel(new FanDevice(
            Index: 0,
            HardwareId: hardwareId,
            Role: FanRole.Cpu,
            RoleIndex: 0,
            RoleCount: 1,
            TemperatureSensorId: 1,
            MaxRpm: 5000));
        channel.RestoreSettings(new FanChannelSettings(
            requestedBoost,
            periodicReapplyEnabled,
            reapplyIntervalMinutes));
        return channel;
    }
}