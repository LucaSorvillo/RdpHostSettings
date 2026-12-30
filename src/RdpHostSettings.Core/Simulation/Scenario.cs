using System.Text.Json;
using System.Text.Json.Nodes;
using RdpHostSettings.Core.Backend;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Storage;

namespace RdpHostSettings.Core.Simulation;

/// <summary>Un PC finto, descritto in un file JSON.</summary>
public sealed class Scenario
{
    public const string DefaultName = "windows-pulito";

    private const string ResourcePrefix = "scenario.";

    public required LocalizedText Name { get; init; }

    public required SystemInfo System { get; init; }

    public required RemoteDesktopStatus RemoteDesktop { get; init; }

    public required IReadOnlyList<string> Keys { get; init; }

    public required IReadOnlyDictionary<ValueId, RegistryData> Values { get; init; }

    public required IReadOnlyDictionary<ValueId, PolicyEntry> LocalPolicy { get; init; }

    /// <summary>Valori imposti da un dominio o da MDM: vincono sui Criteri di gruppo locali.</summary>
    public required IReadOnlyDictionary<ValueId, RegistryData> Managed { get; init; }

    /// <summary>I nomi degli scenari inclusi nell'app.</summary>
    public static IReadOnlyList<string> BuiltInNames =>
        [.. EmbeddedFiles.List(ResourcePrefix).Select(name => name[ResourcePrefix.Length..^".json".Length])];

    /// <param name="nameOrPath">Il nome di uno scenario incluso oppure il percorso di un file JSON.</param>
    public static Scenario Load(string nameOrPath) => Parse(
        BuiltInNames.Contains(nameOrPath, StringComparer.OrdinalIgnoreCase)
            ? EmbeddedFiles.ReadText(ResourcePrefix + nameOrPath.ToLowerInvariant() + ".json")
            : File.ReadAllText(nameOrPath));

    public static Scenario Parse(string json)
    {
        var file = JsonSerializer.Deserialize<ScenarioFile>(json, JsonFormat.Options) ?? throw new InvalidDataException("Scenario vuoto.");

        // Le chiavi citate dai valori esistono anche se non sono elencate.
        var values = file.Values.ToDictionary(value => new ValueId(value.Key, value.Name), value => RegistryDataJson.Read(value.Type, value.Value));
        return new Scenario
        {
            Name = file.Name,
            System = new SystemInfo(
                file.System.ProductName, file.System.EditionId, file.System.Version, file.System.Build,
                file.System.IsRemoteSession, file.System.IsAdministrator, DateTimeOffset.Now.AddHours(-3)),
            RemoteDesktop = file.RemoteDesktop,
            Keys = [.. file.Keys.Select(RegistryPath.Normalize).Concat(values.Keys.Select(id => id.Key)).Distinct(StringComparer.OrdinalIgnoreCase)],
            Values = values,
            LocalPolicy = file.LocalPolicy.ToDictionary(
                value => new ValueId(value.Key, value.Name),
                value => value.Delete ? PolicyEntry.Delete : new PolicyEntry(RegistryDataJson.Read(value.Type, value.Value))),
            Managed = file.Managed.ToDictionary(value => new ValueId(value.Key, value.Name), value => RegistryDataJson.Read(value.Type, value.Value)),
        };
    }

    private sealed record ScenarioFile
    {
        public required LocalizedText Name { get; init; }
        public required SystemFile System { get; init; }
        public required RemoteDesktopStatus RemoteDesktop { get; init; }
        public required List<string> Keys { get; init; }
        public required List<ValueFile> Values { get; init; }
        public List<ValueFile> LocalPolicy { get; init; } = [];
        public List<ValueFile> Managed { get; init; } = [];
    }

    private sealed record SystemFile(
        string ProductName, string EditionId, string Version, int Build, bool IsRemoteSession, bool IsAdministrator);

    private sealed record ValueFile
    {
        public required string Key { get; init; }
        public required string Name { get; init; }
        public string? Type { get; init; }
        public JsonNode? Value { get; init; }
        public bool Delete { get; init; }
    }
}
