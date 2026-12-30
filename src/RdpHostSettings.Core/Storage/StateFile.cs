using System.Text.Json;
using System.Text.Json.Nodes;
using RdpHostSettings.Core.Catalog;
using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Core.Storage;

/// <summary>Il formato JSON, con versione, dei backup e dei preset personali: lo stesso per l'archivio e per l'esportazione.</summary>
internal static class StateFile
{
    public const string FormatName = "RdpHostSettings";
    public const int CurrentVersion = 1;

    private const string PresetKind = "preset";

    public static string Write(Backup backup) => Serialize(new FileContent
    {
        Format = FormatName,
        Version = CurrentVersion,
        Kind = JsonNamingPolicy.CamelCase.ConvertName(backup.Kind.ToString()),
        CreatedAt = backup.CreatedAt,
        Windows = backup.Windows,
        RemoteDesktop = backup.Switches,
        Values = [.. backup.Entries.Select(entry => ToValue(entry.Id, entry.State.Effective) with
        {
            KeyExisted = entry.KeyExisted,
            LocalPolicy = entry.State.Local is { } local ? ToLocal(local) : null,
        })],
    });

    public static string Write(Preset preset) => Serialize(new FileContent
    {
        Format = FormatName,
        Version = CurrentVersion,
        Kind = PresetKind,
        Name = preset.Name,
        Values = [.. preset.Values.Where(value => value.Value.IsModified).Select(value => ToValue(value.Key, value.Value.Data))],
    });

    /// <summary>Legge un file dell'archivio dell'app, di cui ci si fida.</summary>
    /// <exception cref="StateFileException">Il file non è leggibile.</exception>
    public static StateFileContent Read(string id, string json) => Read(id, json, accept: null);

    /// <summary>Legge un file scelto dall'utente: tiene solo i valori del catalogo e dice quali ha ignorato.</summary>
    /// <exception cref="StateFileException">Il file non è leggibile o non contiene nulla di utilizzabile.</exception>
    public static StateFileContent Import(string id, string json, SettingsCatalog catalog)
    {
        var content = Read(id, json, (valueId, state) => Check(catalog, valueId, state));
        if (content is { Backup.Entries.Count: 0 } or { Preset.Values.Count: 0 })
        {
            throw new StateFileException(StateFileError.NothingUsable);
        }

        // Desktop remoto e NLA non sono nel catalogo: un file importato non li può cambiare.
        return content.Backup is { } backup
            ? content with { Backup = backup with { Kind = BackupKind.Imported, Switches = null }, HasIgnoredSwitches = backup.Switches is not null }
            : content;
    }

    private static StateFileContent Read(string id, string json, Func<ValueId, ValueState, IgnoredReason?>? accept)
    {
        FileContent file;
        try
        {
            // La versione si controlla prima del resto: un formato futuro può avere campi diversi.
            var header = JsonNode.Parse(json) as JsonObject;
            if ((string?)header?["format"] != FormatName || header["version"] is not { } version)
            {
                throw new StateFileException(StateFileError.UnknownFormat);
            }

            if ((int)version > CurrentVersion)
            {
                throw new StateFileException(StateFileError.NewerVersion);
            }

            file = header.Deserialize<FileContent>(JsonFormat.Options)!;
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException)
        {
            throw new StateFileException(StateFileError.UnknownFormat, error);
        }

        var ignored = new List<IgnoredValue>();
        var entries = new Dictionary<ValueId, BackupEntry>();
        foreach (var value in file.Values)
        {
            var valueId = new ValueId(value.Key, value.Name);
            IgnoredReason? reason;
            ValueState? state = null;
            try
            {
                state = new ValueState(ToData(value), value.LocalPolicy is { } local ? ToEntry(local) : null);
                reason = accept?.Invoke(valueId, state);
                if (reason is null)
                {
                    entries[valueId] = new BackupEntry(valueId, state, value.KeyExisted ?? true);
                }
            }
            catch (FormatException error)
            {
                if (accept is null)
                {
                    throw new StateFileException(StateFileError.UnknownFormat, error);
                }

                reason = IgnoredReason.InvalidData;
            }

            // I backup dell'app elencano anche i criteri non configurati: se sono fuori dal catalogo non c'è nulla da segnalare.
            if (reason is { } why && !(why == IgnoredReason.NotInCatalog && state == ValueState.Absent))
            {
                ignored.Add(new IgnoredValue(valueId, why));
            }
        }

        if (file.Kind == PresetKind)
        {
            var values = entries.Values.ToDictionary(entry => entry.Id, entry => new PresetValue(true, entry.State.Effective));
            return new StateFileContent(null, new Preset(id, file.Name ?? string.Empty, false, LocalizedText.Empty, values), ignored);
        }

        if (!Enum.TryParse<BackupKind>(file.Kind, ignoreCase: true, out var kind))
        {
            throw new StateFileException(StateFileError.UnknownFormat);
        }

        var backup = new Backup
        {
            Id = id,
            Kind = kind,
            CreatedAt = file.CreatedAt ?? DateTimeOffset.MinValue,
            Windows = file.Windows ?? string.Empty,
            Switches = file.RemoteDesktop,
            Entries = [.. entries.Values],
        };
        return new StateFileContent(backup, null, ignored);
    }

    private static IgnoredReason? Check(SettingsCatalog catalog, ValueId id, ValueState state)
    {
        if (catalog.Find(id) is not { } setting)
        {
            return IgnoredReason.NotInCatalog;
        }

        bool IsValid(RegistryData? data) => data is null || (data.Number is { } number && setting.Allowed.Contains(number));
        var isLocalValid = state.Local is null || (setting.Kind == SettingKind.Policy && IsValid(state.Local.Data));
        return IsValid(state.Effective) && isLocalValid ? null : IgnoredReason.InvalidData;
    }

    private static string Serialize(FileContent content) => JsonSerializer.Serialize(content, JsonFormat.Options);

    private static ValueContent ToValue(ValueId id, RegistryData? data) => new()
    {
        Key = id.Key,
        Name = id.Name,
        Absent = data is null ? true : null,
        Type = data?.TypeName,
        Value = data is null ? null : RegistryDataJson.ToNode(data),
    };

    private static LocalPolicyContent ToLocal(PolicyEntry entry) => entry.Data is { } data
        ? new LocalPolicyContent { Type = data.TypeName, Value = RegistryDataJson.ToNode(data) }
        : new LocalPolicyContent { Delete = true };

    private static RegistryData? ToData(ValueContent value) => value.Absent == true ? null : RegistryDataJson.Read(value.Type, value.Value);

    private static PolicyEntry ToEntry(LocalPolicyContent local) =>
        local.Delete == true ? PolicyEntry.Delete : new PolicyEntry(RegistryDataJson.Read(local.Type, local.Value));

    private sealed record FileContent
    {
        public required string Format { get; init; }
        public required int Version { get; init; }
        public required string Kind { get; init; }
        public string? Name { get; init; }
        public DateTimeOffset? CreatedAt { get; init; }
        public string? Windows { get; init; }
        public BackupSwitches? RemoteDesktop { get; init; }
        public required List<ValueContent> Values { get; init; }
    }

    private sealed record ValueContent
    {
        public required string Key { get; init; }
        public required string Name { get; init; }
        public bool? KeyExisted { get; init; }
        public bool? Absent { get; init; }
        public string? Type { get; init; }
        public JsonNode? Value { get; init; }
        public LocalPolicyContent? LocalPolicy { get; init; }
    }

    private sealed record LocalPolicyContent
    {
        public bool? Delete { get; init; }
        public string? Type { get; init; }
        public JsonNode? Value { get; init; }
    }
}

public enum IgnoredReason
{
    NotInCatalog,

    /// <summary>Tipo sbagliato o numero fuori da quelli ammessi.</summary>
    InvalidData,
}

public sealed record IgnoredValue(ValueId Id, IgnoredReason Reason);

/// <summary>Il contenuto di un file: un backup oppure un preset, mai tutti e due.</summary>
public sealed record StateFileContent(Backup? Backup, Preset? Preset, IReadOnlyList<IgnoredValue> Ignored)
{
    /// <summary>Il file conteneva anche Desktop remoto e NLA, che non si importano.</summary>
    public bool HasIgnoredSwitches { get; init; }
}

public enum StateFileError
{
    UnknownFormat,
    NewerVersion,
    NothingUsable,
}

public sealed class StateFileException(StateFileError error, Exception? inner = null) : Exception(error.ToString(), inner)
{
    public StateFileError Error { get; } = error;
}
