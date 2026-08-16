namespace FanSpeedSet.Diagnostics;

internal static class StartupLog
{
    private static readonly object SyncRoot = new();
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FanSpeedSet");

    public static string FilePath { get; } = Path.Combine(DirectoryPath, "startup.log");

    public static void Begin()
    {
        Directory.CreateDirectory(DirectoryPath);
        File.WriteAllText(FilePath, $"{DateTimeOffset.Now:O} Process started{Environment.NewLine}");
    }

    public static void Write(string message)
    {
        lock (SyncRoot)
        {
            Directory.CreateDirectory(DirectoryPath);
            File.AppendAllText(FilePath, $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}");
        }
    }
}