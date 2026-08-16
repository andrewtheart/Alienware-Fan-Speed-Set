using FanSpeedSet.Hardware;
using FanSpeedSet.ViewModels;

namespace FanSpeedSet.Tests;

[TestClass]
public sealed class FanChannelViewModelTests
{
    [TestMethod]
    public void UserBoostChangeUpdatesLabelAndRequestsAutomaticApply()
    {
        var channel = CreateChannel();
        channel.Update(CreateReading(boostPercent: null));
        var requestCount = 0;
        channel.BoostRequested += (_, _) => requestCount++;

        channel.RequestedBoost = 47;

        Assert.AreEqual(47, channel.RequestedBoost);
        Assert.AreEqual("47% requested", channel.RequestedBoostText);
        Assert.AreEqual(1, requestCount);
    }

    [TestMethod]
    public void InitialFirmwareReadingDoesNotRequestAutomaticApply()
    {
        var channel = CreateChannel();
        var requestCount = 0;
        channel.BoostRequested += (_, _) => requestCount++;

        channel.Update(CreateReading(boostPercent: 25));

        Assert.AreEqual(25, channel.RequestedBoost);
        Assert.AreEqual("25% requested", channel.RequestedBoostText);
        Assert.AreEqual(0, requestCount);
    }

    [TestMethod]
    public void RestoreSettingsDoesNotRequestBoostOrReapply()
    {
        var channel = CreateChannel();
        channel.Update(CreateReading(boostPercent: null));
        var boostRequests = 0;
        var reapplyRequests = 0;
        channel.BoostRequested += (_, _) => boostRequests++;
        channel.ReapplySettingsChanged += (_, _) => reapplyRequests++;

        channel.RestoreSettings(new FanChannelSettings(63, true, 12));

        Assert.AreEqual(63, channel.RequestedBoost);
        Assert.IsTrue(channel.PeriodicReapplyEnabled);
        Assert.AreEqual(12, channel.ReapplyIntervalMinutes);
        Assert.AreEqual(0, boostRequests);
        Assert.AreEqual(0, reapplyRequests);
    }

    [TestMethod]
    public void EnablingRequestsImmediateApplyButIntervalChangeOnlyRestartsSchedule()
    {
        var channel = CreateChannel();
        channel.Update(CreateReading(boostPercent: null));
        var immediateFlags = new List<bool>();
        channel.ReapplySettingsChanged += (_, args) =>
            immediateFlags.Add(args.ApplyImmediately);

        channel.PeriodicReapplyEnabled = true;
        channel.ReapplyIntervalMinutes = 17;

        CollectionAssert.AreEqual(new[] { true, false }, immediateFlags);
        Assert.AreEqual("Reapply every 17 min", channel.ReapplyDescription);
    }

    [TestMethod]
    public void ReapplyIntervalHasNoArbitraryApplicationMaximum()
    {
        var channel = CreateChannel();
        channel.Update(CreateReading(boostPercent: null));

        channel.ReapplyIntervalMinutes = 525_600;

        Assert.AreEqual(525_600, channel.ReapplyIntervalMinutes);
    }

    private static FanChannelViewModel CreateChannel()
    {
        return new FanChannelViewModel(new FanDevice(
            Index: 0,
            HardwareId: 0x32,
            Role: FanRole.Cpu,
            RoleIndex: 0,
            RoleCount: 1,
            TemperatureSensorId: 1,
            MaxRpm: 5000));
    }

    private static FanReading CreateReading(int? boostPercent)
    {
        return new FanReading(
            CreateChannel().Device,
            Rpm: 2000,
            SpeedPercent: null,
            BoostPercent: boostPercent,
            TemperatureCelsius: 60);
    }
}