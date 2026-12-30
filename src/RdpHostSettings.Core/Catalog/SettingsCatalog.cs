using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Core.Catalog;

public enum SettingKind
{
    /// <summary>Valore scritto da un criterio di gruppo.</summary>
    Policy,

    /// <summary>Valore che esiste solo nel registro.</summary>
    Registry,
}

public enum SettingScope
{
    Rdp,

    /// <summary>Vale per tutto il PC, non solo per Desktop remoto.</summary>
    Computer,
}

/// <summary>I numeri accettati per un valore: un elenco oppure un intervallo.</summary>
public sealed record AllowedNumbers(IReadOnlyList<uint> Values, uint Min, uint Max)
{
    public bool IsRange => Values.Count == 0;

    public bool Contains(uint number) => IsRange ? number >= Min && number <= Max : Values.Contains(number);
}

public sealed record CatalogSetting
{
    public required ValueId Id { get; init; }

    public required SettingKind Kind { get; init; }

    /// <summary>Il valore di Windows, oppure null se di norma è assente.</summary>
    public required RegistryData? Default { get; init; }

    public required AllowedNumbers Allowed { get; init; }

    public required SettingScope Scope { get; init; }

    public required bool IsUncertain { get; init; }

    public required bool RestartRequired { get; init; }

    public required LocalizedText Note { get; init; }
}

public sealed record SettingGroup(SettingKind Kind, string Key, LocalizedText Description, IReadOnlyList<CatalogSetting> Settings);

/// <summary>Il valore di un preset per un'impostazione. <c>IsModified</c> falso: il preset la lascia com'è.</summary>
public sealed record PresetValue(bool IsModified, RegistryData? Data)
{
    public static PresetValue Unmodified { get; } = new(false, null);
}

public sealed record Preset(
    string Id,
    string Name,
    bool IsBuiltIn,
    LocalizedText Description,
    IReadOnlyDictionary<ValueId, PresetValue> Values);

public sealed record CatalogSource(string Name, string Author, string Url, string Commit, string License);

/// <summary>Le impostazioni dei preset, lette da un solo file dati.</summary>
public sealed class SettingsCatalog
{
    public const string DefaultPresetId = "default";
    public const string StandardPresetId = "betterrdp-standard";
    public const string GamingPresetId = "betterrdp-gaming";

    private readonly Dictionary<ValueId, CatalogSetting> _byId;

    internal SettingsCatalog(
        CatalogSource source,
        IReadOnlyList<SettingGroup> groups,
        IReadOnlyList<Preset> presets,
        IReadOnlyList<string> recommendedPolicies)
    {
        Source = source;
        Groups = groups;
        Presets = presets;
        RecommendedPolicies = recommendedPolicies;
        Settings = [.. groups.SelectMany(group => group.Settings)];
        _byId = Settings.ToDictionary(setting => setting.Id);
    }

    public CatalogSource Source { get; }

    public IReadOnlyList<SettingGroup> Groups { get; }

    public IReadOnlyList<CatalogSetting> Settings { get; }

    public IReadOnlyList<Preset> Presets { get; }

    /// <summary>Nomi ADMX dei criteri da mostrare subito, oltre a quelli dei preset.</summary>
    public IReadOnlyList<string> RecommendedPolicies { get; }

    public CatalogSetting? Find(ValueId id) => _byId.GetValueOrDefault(id);

    public Preset GetPreset(string id) => Presets.First(preset => preset.Id == id);

    public static SettingsCatalog Load() => CatalogReader.Read(EmbeddedFiles.ReadText("catalog.json"));
}
