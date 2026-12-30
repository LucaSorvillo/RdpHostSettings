using System.Text.Json;
using System.Text.Json.Serialization;
using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Core.Catalog;

/// <summary>Legge il catalogo e rifiuta quelli incompleti: un errore qui diventerebbe una scrittura sbagliata nel registro.</summary>
internal static class CatalogReader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static SettingsCatalog Read(string json)
    {
        var file = JsonSerializer.Deserialize<CatalogFile>(json, Options) ?? throw new InvalidDataException("Catalogo vuoto.");
        if (file.Schema != 1)
        {
            throw new InvalidDataException($"Versione del catalogo non gestita: {file.Schema}.");
        }

        var groups = file.Groups.Select(ReadGroup).ToList();
        var entries = file.Groups
            .SelectMany(group => group.Settings.Select(setting => (Id: new ValueId(group.Key, setting.Name), Setting: setting)))
            .ToList();

        var presets = file.Presets.Select(preset => new Preset(
            preset.Id,
            preset.Name,
            IsBuiltIn: true,
            preset.Description,
            entries.ToDictionary(entry => entry.Id, entry => ReadPresetValue(entry.Setting, preset.Id)))).ToList();

        return new SettingsCatalog(file.Source, groups, presets, file.RecommendedPolicies);
    }

    private static SettingGroup ReadGroup(GroupFile group)
    {
        var kind = group.Kind switch
        {
            "policy" => SettingKind.Policy,
            "registry" => SettingKind.Registry,
            _ => throw new InvalidDataException($"Tipo di gruppo sconosciuto: {group.Kind}."),
        };

        var key = RegistryPath.Normalize(group.Key);
        return new SettingGroup(kind, key, group.Description ?? LocalizedText.Empty, [.. group.Settings.Select(setting => ReadSetting(kind, key, setting))]);
    }

    private static CatalogSetting ReadSetting(SettingKind kind, string key, SettingFile setting)
    {
        if (setting.Type != "REG_DWORD")
        {
            throw new InvalidDataException($"{setting.Name}: il catalogo gestisce solo REG_DWORD.");
        }

        var allowed = setting.Allowed.Values is { Count: > 0 } values
            ? new AllowedNumbers(values, values.Min(), values.Max())
            : new AllowedNumbers([], setting.Allowed.Min ?? throw Missing(setting, "min"), setting.Allowed.Max ?? throw Missing(setting, "max"));

        foreach (var number in setting.Presets.Values.Append(setting.Default ?? allowed.Min))
        {
            if (!allowed.Contains(number))
            {
                throw new InvalidDataException($"{setting.Name}: {number} non è tra i valori ammessi.");
            }
        }

        return new CatalogSetting
        {
            Id = new ValueId(key, setting.Name),
            Kind = kind,
            Default = ToData(setting.Default),
            Allowed = allowed,
            Scope = setting.Scope switch
            {
                "rdp" => SettingScope.Rdp,
                "computer" => SettingScope.Computer,
                _ => throw new InvalidDataException($"{setting.Name}: ambito sconosciuto."),
            },
            IsUncertain = setting.Uncertain,
            RestartRequired = setting.Restart,
            Note = setting.Note ?? LocalizedText.Empty,
        };
    }

    private static PresetValue ReadPresetValue(SettingFile setting, string presetId)
    {
        if (presetId == SettingsCatalog.DefaultPresetId)
        {
            return new PresetValue(true, ToData(setting.Default));
        }

        var isUnmodified = setting.UnmodifiedBy?.Contains(presetId) == true;
        if (setting.Presets.TryGetValue(presetId, out var number) == isUnmodified)
        {
            throw new InvalidDataException($"{setting.Name}: indicare per {presetId} un valore oppure \"unmodifiedBy\".");
        }

        return isUnmodified ? PresetValue.Unmodified : new PresetValue(true, RegistryData.DWord(number));
    }

    private static RegistryData? ToData(uint? number) => number is { } value ? RegistryData.DWord(value) : null;

    private static InvalidDataException Missing(SettingFile setting, string field) => new($"{setting.Name}: manca \"{field}\".");

    private sealed record CatalogFile
    {
        public required int Schema { get; init; }
        public required CatalogSource Source { get; init; }
        public required List<PresetFile> Presets { get; init; }
        public required List<string> RecommendedPolicies { get; init; }
        public required List<GroupFile> Groups { get; init; }
    }

    private sealed record PresetFile
    {
        public required string Id { get; init; }
        public required string Name { get; init; }
        public required LocalizedText Description { get; init; }
    }

    private sealed record GroupFile
    {
        public required string Kind { get; init; }
        public required string Key { get; init; }
        public LocalizedText? Description { get; init; }
        public required List<SettingFile> Settings { get; init; }
    }

    private sealed record SettingFile
    {
        public required string Name { get; init; }
        public required string Type { get; init; }
        public required uint? Default { get; init; }
        public required Dictionary<string, uint> Presets { get; init; }
        public List<string>? UnmodifiedBy { get; init; }
        public required AllowedFile Allowed { get; init; }
        public required string Scope { get; init; }
        public bool Uncertain { get; init; }
        public required bool Restart { get; init; }
        public LocalizedText? Note { get; init; }
    }

    private sealed record AllowedFile
    {
        public List<uint>? Values { get; init; }
        public uint? Min { get; init; }
        public uint? Max { get; init; }
    }
}
