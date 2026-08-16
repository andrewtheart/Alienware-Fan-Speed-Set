using System.Text.Json;
using FanSpeedSet.Hardware;
using FanSpeedSet.ViewModels;

namespace FanSpeedSet.Settings;

internal enum CloseBehaviorPreference
{
    Ask,
    MinimizeToTray,
    Exit
}

internal sealed class FanSettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _filePath;

    public FanSettingsStore(string? filePath = null)
    {
        _filePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FanSpeedSet",
            "settings.json");
    }

    public IReadOnlyDictionary<string, FanChannelSettings> Load()
    {
        return LoadDocument().Fans;
    }

    public CloseBehaviorPreference LoadClosePreference()
    {
        return LoadDocument().ClosePreference;
    }

    public void SaveClosePreference(CloseBehaviorPreference preference)
    {
        var document = LoadDocument();
        document.ClosePreference = preference;
        WriteDocument(document);
    }

    public void Save(IEnumerable<FanChannelViewModel> channels)
    {
        var document = LoadDocument();
        document.Fans = channels.ToDictionary(
            channel => GetKey(channel.Device),
            channel => channel.ExportSettings());
        WriteDocument(document);
    }

    public static string GetKey(FanDevice device) => device.HardwareId.ToString("X2");

    private FanSettingsDocument LoadDocument()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return new FanSettingsDocument();
            }

            var document = JsonSerializer.Deserialize<FanSettingsDocument>(
                File.ReadAllText(_filePath),
                SerializerOptions);
            return document ?? new FanSettingsDocument();
        }
        catch (JsonException)
        {
            return new FanSettingsDocument();
        }
        catch (IOException)
        {
            return new FanSettingsDocument();
        }
        catch (UnauthorizedAccessException)
        {
            return new FanSettingsDocument();
        }
    }

    private void WriteDocument(FanSettingsDocument document)
    {
        var directory = Path.GetDirectoryName(_filePath)
            ?? throw new InvalidOperationException("The settings path has no parent directory.");
        Directory.CreateDirectory(directory);

        var temporaryPath = _filePath + ".tmp";
        File.WriteAllText(
            temporaryPath,
            JsonSerializer.Serialize(document, SerializerOptions));
        File.Move(temporaryPath, _filePath, true);
    }

    private sealed class FanSettingsDocument
    {
        public CloseBehaviorPreference ClosePreference { get; set; }

        public Dictionary<string, FanChannelSettings> Fans { get; set; } = [];
    }
}