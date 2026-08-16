namespace FanSpeedSet.Hardware;

internal sealed class AwccException : Exception
{
    public AwccException(string message)
        : base(message)
    {
    }

    public AwccException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}