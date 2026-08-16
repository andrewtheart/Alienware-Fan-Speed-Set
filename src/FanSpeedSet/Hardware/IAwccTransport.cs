namespace FanSpeedSet.Hardware;

internal interface IAwccTransport : IDisposable
{
    IReadOnlySet<string> Methods { get; }

    int Invoke(string methodName, uint argument);
}