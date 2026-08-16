using System.Management;
using System.Runtime.Versioning;
using FanSpeedSet.Diagnostics;

namespace FanSpeedSet.Hardware;

[SupportedOSPlatform("windows")]
internal sealed class WmiAwccTransport : IAwccTransport
{
    private const string NamespacePath = @"\\.\root\WMI";
    private const string ClassName = "AWCCWmiMethodFunction";

    private readonly ManagementClass _managementClass;
    private readonly ManagementObject _instance;

    public WmiAwccTransport()
    {
        var options = new ConnectionOptions
        {
            EnablePrivileges = true,
            Impersonation = ImpersonationLevel.Impersonate,
            Authentication = AuthenticationLevel.PacketPrivacy
        };
        var scope = new ManagementScope(NamespacePath, options);
        scope.Connect();
        StartupLog.Write("Connected to the AWCC WMI namespace");

        _managementClass = new ManagementClass(scope, new ManagementPath(ClassName), null);
        _managementClass.Get();
        Methods = _managementClass.Methods
            .Cast<MethodData>()
            .Select(method => method.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        using var searcher = new ManagementObjectSearcher(
            scope,
            new ObjectQuery($"SELECT * FROM {ClassName}"));
        using var instances = searcher.Get();
        var candidates = instances.Cast<ManagementObject>().ToArray();
        var selected = candidates.FirstOrDefault(IsActive) ?? candidates.FirstOrDefault();
        if (selected is null)
        {
            throw new AwccException("Alienware firmware control is installed, but no AWCC WMI instance was found.");
        }

        var instancePath = new ManagementPath(selected.Path.Path);
        StartupLog.Write($"Selected AWCC WMI instance: {instancePath.Path}");
        foreach (var candidate in candidates)
        {
            candidate.Dispose();
        }

        _instance = new ManagementObject(scope, instancePath, null);
        _instance.Get();
    }

    public IReadOnlySet<string> Methods { get; }

    public int Invoke(string methodName, uint argument)
    {
        if (!Methods.Contains(methodName))
        {
            throw new AwccException($"The firmware does not expose the AWCC method '{methodName}'.");
        }

        try
        {
            using var input = _managementClass.GetMethodParameters(methodName);
            input["arg2"] = argument;
            using var output = _instance.InvokeMethod(methodName, input, null)
                ?? throw new AwccException($"The AWCC method '{methodName}' returned no result.");

            var result = output["argr"] switch
            {
                uint unsignedValue => unchecked((int)unsignedValue),
                int signedValue => signedValue,
                IConvertible value => unchecked((int)value.ToUInt32(null)),
                _ => throw new AwccException($"The AWCC method '{methodName}' returned an invalid result.")
            };
            StartupLog.Write($"AWCC {methodName}(0x{argument:X8}) returned 0x{result:X8}");
            return result;
        }
        catch (ManagementException exception)
        {
            var nativeCode = unchecked((uint)(int)exception.ErrorCode);
            StartupLog.Write(
                $"AWCC {methodName}(0x{argument:X8}) failed: {exception.ErrorCode} (0x{nativeCode:X8}) {exception}");
            throw new AwccException(
                $"The Alienware firmware provider rejected {methodName} (0x{nativeCode:X8}).",
                exception);
        }
    }

    public void Dispose()
    {
        _instance.Dispose();
        _managementClass.Dispose();
    }

    private static bool IsActive(ManagementObject candidate)
    {
        try
        {
            return candidate["Active"] is true;
        }
        catch (ManagementException)
        {
            return false;
        }
    }
}