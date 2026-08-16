using System.Runtime.Versioning;

namespace FanSpeedSet.Hardware;

[SupportedOSPlatform("windows")]
internal sealed class AwccController : IDisposable
{
    private const int MaximumDiscoveryEntries = 64;

    private static readonly string[] CommandNames =
    [
        "Thermal_Information",
        "Thermal_Control",
        "GameShiftStatus",
        "GetFanSensors",
        "GetThermalInfo2",
        "SetThermalControl2",
        "TccControl",
        "MemoryOCControl"
    ];

    private static readonly byte[][] FunctionMap =
    [
        [0, 0, 0, 0, 0, 0, 1, 1, 2, 2, 0, 3, 0, 6, 6, 6, 6, 7, 7],
        [5, 5, 5, 5, 5, 5, 6, 6, 2, 2, 5, 4, 5, 6, 6, 6, 6, 7, 7]
    ];

    private static readonly byte[] OperationCodes =
    [
        3, 5, 6, 0x0c, 4, 0x0b, 2, 1, 2, 1, 2, 2, 9, 1, 2, 3, 4, 2, 3
    ];

    private readonly IAwccTransport _transport;
    private readonly object _syncRoot = new();
    private IReadOnlyList<FanDevice> _fans = [];
    private int _systemType = -1;
    private int? _originalPowerCode;
    private int? _automaticPowerCode;

    internal AwccController(IAwccTransport transport)
    {
        _transport = transport;
    }

    public bool IsManualControlActive { get; private set; }

    public static AwccController Connect()
    {
        try
        {
            return new AwccController(new WmiAwccTransport());
        }
        catch (AwccException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new AwccException(
                "Fan control could not open the Alienware firmware provider. Verify Alienware Command Center and its firmware provider are installed.",
                exception);
        }
    }

    public AwccDiscoveryResult Discover()
    {
        lock (_syncRoot)
        {
            _systemType = ResolveSystemType();
            var sensors = new List<byte>();
            var rawFans = new List<RawFan>();
            var powerCodes = new List<byte>();

            for (var index = 0; index < MaximumDiscoveryEntries; index++)
            {
                var functionId = TryCall(Operation.GetPowerId, index);
                if (functionId is not > 0)
                {
                    break;
                }

                var value = unchecked((byte)functionId.Value);
                if (functionId.Value > 0x100 && functionId.Value < 0x110)
                {
                    sensors.Add(value);
                }
                else if (functionId.Value > 0x8f)
                {
                    powerCodes.Add(value);
                }
                else
                {
                    var sensorReference = Call(Operation.GetFanSensor, value);
                    rawFans.Add(new RawFan(value, sensorReference));
                }
            }

            var originalPower = TryCall(Operation.GetPowerMode);
            _originalPowerCode = originalPower is >= 0 ? originalPower.Value & 0xff : null;
            _automaticPowerCode = _originalPowerCode is > 0
                ? _originalPowerCode
                : powerCodes.Select(code => (int?)code).FirstOrDefault(code => code > 0);
            _fans = BuildSupportedFans(rawFans, sensors);

            if (_fans.Count == 0)
            {
                throw new AwccException(
                    "The Alienware firmware interface is present, but it did not report a CPU or GPU fan channel that can be controlled.");
            }

            return new AwccDiscoveryResult(
                _fans,
                _originalPowerCode,
                _automaticPowerCode,
                CommandNames[FunctionMap[_systemType][(int)Operation.GetPowerId]]);
        }
    }

    public IReadOnlyList<FanReading> ReadAll()
    {
        lock (_syncRoot)
        {
            EnsureDiscovered();
            return _fans.Select(ReadFan).ToArray();
        }
    }

    public void ApplyBoost(FanDevice fan, int boostPercent)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(boostPercent, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(boostPercent, 100);

        lock (_syncRoot)
        {
            EnsureKnownFan(fan);

            if (!IsManualControlActive)
            {
                EnsureSuccessful(Call(Operation.SetPowerMode, 0), "enable manual fan control");
                IsManualControlActive = true;
            }

            EnsureSuccessful(
                Call(Operation.SetFanBoost, fan.HardwareId, boostPercent),
                $"set {fan.DisplayName} boost");
        }
    }

    public void RestoreAutomaticControl()
    {
        lock (_syncRoot)
        {
            EnsureDiscovered();
            if (_automaticPowerCode is not > 0)
            {
                throw new AwccException("The firmware did not report an automatic thermal profile to restore.");
            }

            EnsureSuccessful(
                Call(Operation.SetPowerMode, _automaticPowerCode.Value),
                "restore firmware fan control");
            IsManualControlActive = false;
        }
    }

    internal static uint Pack(byte operation, byte argument1 = 0, byte argument2 = 0)
    {
        return operation | ((uint)argument1 << 8) | ((uint)argument2 << 16);
    }

    public void Dispose()
    {
        _transport.Dispose();
    }

    private int ResolveSystemType()
    {
        for (var systemType = 0; systemType < FunctionMap.Length; systemType++)
        {
            var methodName = CommandNames[FunctionMap[systemType][(int)Operation.GetPowerId]];
            if (_transport.Methods.Contains(methodName))
            {
                return systemType;
            }
        }

        throw new AwccException("The installed AWCC WMI provider does not expose a supported thermal control API.");
    }

    private IReadOnlyList<FanDevice> BuildSupportedFans(
        IReadOnlyList<RawFan> rawFans,
        IReadOnlyList<byte> sensors)
    {
        var supported = rawFans
            .Select(rawFan => new
            {
                Fan = rawFan,
                Role = ResolveRole(rawFan.SensorReference, sensors)
            })
            .Where(item => item.Role is not null)
            .ToArray();
        var roleCounts = supported
            .GroupBy(item => item.Role!.Value)
            .ToDictionary(group => group.Key, group => group.Count());
        var roleIndexes = new Dictionary<FanRole, int>();
        var fans = new List<FanDevice>(supported.Length);

        foreach (var item in supported)
        {
            var role = item.Role!.Value;
            var roleIndex = roleIndexes.GetValueOrDefault(role);
            roleIndexes[role] = roleIndex + 1;
            var sensorId = unchecked((byte)item.Fan.SensorReference);
            var maxRpm = ReadNullable(Operation.GetMaxRpm, item.Fan.HardwareId);

            fans.Add(new FanDevice(
                fans.Count,
                item.Fan.HardwareId,
                role,
                roleIndex,
                roleCounts[role],
                sensorId,
                maxRpm));
        }

        return fans;
    }

    private static FanRole? ResolveRole(int sensorReference, IReadOnlyList<byte> sensors)
    {
        if (sensorReference < 0)
        {
            return null;
        }

        var sensorId = unchecked((byte)sensorReference);
        if (!sensors.Contains(sensorId))
        {
            return null;
        }

        return sensorId switch
        {
            1 => FanRole.Cpu,
            6 => FanRole.Gpu,
            _ => null
        };
    }

    private FanReading ReadFan(FanDevice fan)
    {
        return new FanReading(
            fan,
            ReadNullable(Operation.GetFanRpm, fan.HardwareId),
            ReadNullable(Operation.GetFanPercent, fan.HardwareId),
            ReadNullable(Operation.GetFanBoost, fan.HardwareId),
            ReadNullable(Operation.GetTemperature, fan.TemperatureSensorId));
    }

    private int? ReadNullable(Operation operation, int argument)
    {
        var result = TryCall(operation, argument);
        return result is >= 0 ? result : null;
    }

    private int? TryCall(Operation operation, int argument1 = 0, int argument2 = 0)
    {
        try
        {
            return Call(operation, argument1, argument2);
        }
        catch (AwccException)
        {
            return null;
        }
    }

    private int Call(Operation operation, int argument1 = 0, int argument2 = 0)
    {
        if (_systemType < 0)
        {
            throw new InvalidOperationException("The AWCC system type has not been resolved.");
        }

        var methodName = CommandNames[FunctionMap[_systemType][(int)operation]];
        return _transport.Invoke(
            methodName,
            Pack(
                OperationCodes[(int)operation],
                checked((byte)argument1),
                checked((byte)argument2)));
    }

    private void EnsureDiscovered()
    {
        if (_fans.Count == 0)
        {
            throw new InvalidOperationException("Fan discovery must complete before this operation.");
        }
    }

    private void EnsureKnownFan(FanDevice fan)
    {
        EnsureDiscovered();
        if (!_fans.Contains(fan))
        {
            throw new ArgumentException("The fan channel does not belong to this controller.", nameof(fan));
        }
    }

    private static void EnsureSuccessful(int result, string operation)
    {
        if (result < 0)
        {
            throw new AwccException($"The firmware could not {operation}.");
        }
    }

    private sealed record RawFan(byte HardwareId, int SensorReference);

    private enum Operation
    {
        GetPowerId,
        GetFanRpm,
        GetFanPercent,
        GetFanBoost,
        GetTemperature,
        GetPowerMode,
        SetFanBoost,
        SetPowerMode,
        GetGameMode,
        SetGameMode,
        GetSystemId,
        GetFanSensor,
        GetMaxRpm,
        GetMaximumTcc,
        GetMaximumOffset,
        GetCurrentOffset,
        SetOffset,
        GetXmp,
        SetXmp
    }
}
