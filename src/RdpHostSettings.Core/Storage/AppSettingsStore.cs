using System.Text.Json;

namespace RdpHostSettings.Core.Storage;

public enum AppTheme
{
    System,
    Light,
    Dark,
}

public sealed record AppSettings
{
    /// <summary>"it", "en" oppure null per seguire Windows.</summary>
    public string? Language { get; init; }

    public AppTheme Theme { get; init; }

    /// <summary>Quando sono state applicate modifiche che chiedono il riavvio.</summary>
    public DateTimeOffset? RestartNeededSince { get; init; }
}

public sealed class AppSettingsStore(IDataStore data)
{
    private const string FilePath = "settings.json";

    public AppSettings Load()
    {
        try
        {
            return data.Read(FilePath) is { } json
                ? JsonSerializer.Deserialize<AppSettings>(json, JsonFormat.Options) ?? new AppSettings()
                : new AppSettings();
        }
        catch (JsonException)
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings) => data.Write(FilePath, JsonSerializer.Serialize(settings, JsonFormat.Options));
}
