using FanSpeedSet.Hardware;

namespace FanSpeedSet.Tests;

[TestClass]
public sealed class AwccControllerTests
{
    [TestMethod]
    public void PackPlacesOperationAndArgumentsInFirmwareByteOrder()
    {
        var packed = AwccController.Pack(0x02, 0x31, 0x64);

        Assert.AreEqual(0x00643102u, packed);
    }

    [TestMethod]
    public void DiscoverReturnsOnlyMappedCpuAndGpuFanChannels()
    {
        using var transport = CreateSupportedTransport();
        using var controller = new AwccController(transport);

        var result = controller.Discover();

        Assert.HasCount(2, result.Fans);
        Assert.AreEqual(FanRole.Cpu, result.Fans[0].Role);
        Assert.AreEqual("CPU fan", result.Fans[0].DisplayName);
        Assert.AreEqual(5000, result.Fans[0].MaxRpm);
        Assert.AreEqual(FanRole.Gpu, result.Fans[1].Role);
        Assert.AreEqual("GPU fan", result.Fans[1].DisplayName);
        Assert.AreEqual(4600, result.Fans[1].MaxRpm);
        Assert.AreEqual(0x96, result.OriginalPowerCode);
        Assert.AreEqual("Thermal_Information", result.ApiName);
    }

    [TestMethod]
    public void DiscoverContinuesWhenCurrentPowerProfileReadFails()
    {
        using var transport = CreateSupportedTransport();
        transport.AddException(
            "Thermal_Information",
            AwccController.Pack(0x0b),
            new AwccException("Power profile unavailable"));
        using var controller = new AwccController(transport);

        var result = controller.Discover();

        Assert.HasCount(2, result.Fans);
        Assert.IsNull(result.OriginalPowerCode);
        Assert.AreEqual(0x96, result.AutomaticPowerCode);
    }

    [TestMethod]
    public void DiscoverHandlesObservedFourFanInventoryEndingInProviderFailure()
    {
        using var transport = CreateObservedHardwareTransport();
        using var controller = new AwccController(transport);

        var result = controller.Discover();

        Assert.HasCount(4, result.Fans);
        Assert.AreEqual(FanRole.Cpu, result.Fans[0].Role);
        Assert.AreEqual("CPU fan 1", result.Fans[0].DisplayName);
        Assert.AreEqual(FanRole.Cpu, result.Fans[1].Role);
        Assert.AreEqual("CPU fan 2", result.Fans[1].DisplayName);
        Assert.AreEqual(FanRole.Gpu, result.Fans[2].Role);
        Assert.AreEqual("GPU fan 1", result.Fans[2].DisplayName);
        Assert.AreEqual(FanRole.Gpu, result.Fans[3].Role);
        Assert.AreEqual("GPU fan 2", result.Fans[3].DisplayName);
        Assert.AreEqual(0xA0, result.OriginalPowerCode);
        Assert.AreEqual(0xA0, result.AutomaticPowerCode);
    }

    [TestMethod]
    public void ApplyBoostUnlocksManualModeOnceThenSetsEachRequestedFan()
    {
        using var transport = CreateSupportedTransport();
        using var controller = new AwccController(transport);
        var fans = controller.Discover().Fans;
        transport.Invocations.Clear();

        controller.ApplyBoost(fans[0], 42);
        controller.ApplyBoost(fans[1], 67);

        CollectionAssert.AreEqual(
            new[]
            {
                new Invocation("Thermal_Control", AwccController.Pack(1, 0)),
                new Invocation("Thermal_Control", AwccController.Pack(2, 0x31, 42)),
                new Invocation("Thermal_Control", AwccController.Pack(2, 0x32, 67))
            },
            transport.Invocations);
        Assert.IsTrue(controller.IsManualControlActive);
    }

    [TestMethod]
    public void ReadAllUsesMappedCpuAndGpuTemperatureSensorCodes()
    {
        using var transport = CreateSupportedTransport();
        using var controller = new AwccController(transport);
        controller.Discover();
        transport.Invocations.Clear();
        transport.Add("Thermal_Information", AwccController.Pack(5, 0x31), 3100);
        transport.Add("Thermal_Information", AwccController.Pack(6, 0x31), 62);
        transport.Add("Thermal_Information", AwccController.Pack(0x0c, 0x31), 40);
        transport.Add("Thermal_Information", AwccController.Pack(4, 1), 72);
        transport.Add("Thermal_Information", AwccController.Pack(5, 0x32), 2800);
        transport.Add("Thermal_Information", AwccController.Pack(6, 0x32), 55);
        transport.Add("Thermal_Information", AwccController.Pack(0x0c, 0x32), 35);
        transport.Add("Thermal_Information", AwccController.Pack(4, 6), 66);

        var readings = controller.ReadAll();

        Assert.AreEqual(72, readings[0].TemperatureCelsius);
        Assert.AreEqual(66, readings[1].TemperatureCelsius);
        CollectionAssert.Contains(
            transport.Invocations,
            new Invocation("Thermal_Information", AwccController.Pack(4, 1)));
        CollectionAssert.Contains(
            transport.Invocations,
            new Invocation("Thermal_Information", AwccController.Pack(4, 6)));
    }

    [TestMethod]
    public void RestoreAutomaticControlReappliesOriginalFirmwareProfile()
    {
        using var transport = CreateSupportedTransport();
        using var controller = new AwccController(transport);
        var cpuFan = controller.Discover().Fans[0];
        controller.ApplyBoost(cpuFan, 50);
        transport.Invocations.Clear();

        controller.RestoreAutomaticControl();

        CollectionAssert.AreEqual(
            new[]
            {
                new Invocation("Thermal_Control", AwccController.Pack(1, 0x96))
            },
            transport.Invocations);
        Assert.IsFalse(controller.IsManualControlActive);
    }

    private static FakeAwccTransport CreateSupportedTransport()
    {
        var transport = new FakeAwccTransport(
            "Thermal_Information",
            "Thermal_Control",
            "GetFanSensors");

        transport.Add("Thermal_Information", AwccController.Pack(0x0b), 0x96);
        transport.Add("Thermal_Information", AwccController.Pack(3, 0), 0x31);
        transport.Add("GetFanSensors", AwccController.Pack(2, 0x31), 1);
        transport.Add("Thermal_Information", AwccController.Pack(3, 1), 0x32);
        transport.Add("GetFanSensors", AwccController.Pack(2, 0x32), 6);
        transport.Add("Thermal_Information", AwccController.Pack(3, 2), 0x33);
        transport.Add("GetFanSensors", AwccController.Pack(2, 0x33), 9);
        transport.Add("Thermal_Information", AwccController.Pack(3, 3), 0x101);
        transport.Add("Thermal_Information", AwccController.Pack(3, 4), 0x106);
        transport.Add("Thermal_Information", AwccController.Pack(3, 5), 0x109);
        transport.Add("Thermal_Information", AwccController.Pack(3, 6), 0x96);
        transport.Add("Thermal_Information", AwccController.Pack(3, 7), 0);
        transport.Add("Thermal_Information", AwccController.Pack(9, 0x31), 5000);
        transport.Add("Thermal_Information", AwccController.Pack(9, 0x32), 4600);

        return transport;
    }

    private static FakeAwccTransport CreateObservedHardwareTransport()
    {
        var transport = new FakeAwccTransport(
            "Thermal_Information",
            "Thermal_Control",
            "GetFanSensors");

        transport.Add("Thermal_Information", AwccController.Pack(0x0b), 0xA0);
        transport.Add("Thermal_Information", AwccController.Pack(3, 0), 0x32);
        transport.Add("GetFanSensors", AwccController.Pack(2, 0x32), 1);
        transport.Add("Thermal_Information", AwccController.Pack(3, 1), 0x3B);
        transport.Add("GetFanSensors", AwccController.Pack(2, 0x3B), 1);
        transport.Add("Thermal_Information", AwccController.Pack(3, 2), 0x33);
        transport.Add("GetFanSensors", AwccController.Pack(2, 0x33), 6);
        transport.Add("Thermal_Information", AwccController.Pack(3, 3), 0x3C);
        transport.Add("GetFanSensors", AwccController.Pack(2, 0x3C), 6);
        transport.Add("Thermal_Information", AwccController.Pack(3, 4), 0x101);
        transport.Add("Thermal_Information", AwccController.Pack(3, 5), 0x106);
        transport.Add("Thermal_Information", AwccController.Pack(3, 6), 0xA0);
        transport.Add("Thermal_Information", AwccController.Pack(3, 7), 0xA1);
        transport.Add("Thermal_Information", AwccController.Pack(3, 8), 0xA2);
        transport.Add("Thermal_Information", AwccController.Pack(3, 9), 0xA3);
        transport.Add("Thermal_Information", AwccController.Pack(3, 10), 0xA4);
        transport.Add("Thermal_Information", AwccController.Pack(3, 11), 0xAB);
        transport.AddException(
            "Thermal_Information",
            AwccController.Pack(3, 12),
            new AwccException("Firmware inventory ended"));
        transport.Add("Thermal_Information", AwccController.Pack(9, 0x32), 5200);
        transport.Add("Thermal_Information", AwccController.Pack(9, 0x3B), 5100);
        transport.Add("Thermal_Information", AwccController.Pack(9, 0x33), 5000);
        transport.Add("Thermal_Information", AwccController.Pack(9, 0x3C), 4900);

        return transport;
    }

    private sealed class FakeAwccTransport : IAwccTransport
    {
        private readonly Dictionary<Invocation, Queue<object>> _responses = [];

        public FakeAwccTransport(params string[] methods)
        {
            Methods = methods.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        public IReadOnlySet<string> Methods { get; }

        public List<Invocation> Invocations { get; } = [];

        public void Add(string methodName, uint argument, params int[] responses)
        {
            _responses[new Invocation(methodName, argument)] = new Queue<object>(responses.Cast<object>());
        }

        public void AddException(string methodName, uint argument, Exception exception)
        {
            _responses[new Invocation(methodName, argument)] = new Queue<object>([exception]);
        }

        public int Invoke(string methodName, uint argument)
        {
            var invocation = new Invocation(methodName, argument);
            Invocations.Add(invocation);
            if (!_responses.TryGetValue(invocation, out var responses) || responses.Count == 0)
            {
                return 0;
            }

            var response = responses.Dequeue();
            if (response is Exception exception)
            {
                throw exception;
            }

            return (int)response;
        }

        public void Dispose()
        {
        }
    }
}

internal sealed record Invocation(string MethodName, uint Argument);