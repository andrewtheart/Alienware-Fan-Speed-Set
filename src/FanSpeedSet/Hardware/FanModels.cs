namespace FanSpeedSet.Hardware;

internal enum FanRole
{
    Cpu,
    Gpu
}

internal sealed record FanDevice(
    int Index,
    byte HardwareId,
    FanRole Role,
    int RoleIndex,
    int RoleCount,
    byte TemperatureSensorId,
    int? MaxRpm)
{
    public string DisplayName => RoleCount == 1
        ? $"{Role.ToString().ToUpperInvariant()} fan"
        : $"{Role.ToString().ToUpperInvariant()} fan {RoleIndex + 1}";
}

internal sealed record FanReading(
    FanDevice Device,
    int? Rpm,
    int? SpeedPercent,
    int? BoostPercent,
    int? TemperatureCelsius);

internal sealed record AwccDiscoveryResult(
    IReadOnlyList<FanDevice> Fans,
    int? OriginalPowerCode,
    int? AutomaticPowerCode,
    string ApiName);