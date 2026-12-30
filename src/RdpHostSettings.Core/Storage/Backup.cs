using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Settings;

namespace RdpHostSettings.Core.Storage;

public enum BackupKind
{
    /// <summary>Lo stato trovato al primo avvio.</summary>
    Initial,

    /// <summary>Creato prima di ogni Applica.</summary>
    Automatic,

    Imported,
}

/// <param name="KeyExisted">Se la chiave c'era quando è stato fatto il backup: se no, tornando indietro si può eliminare.</param>
public sealed record BackupEntry(ValueId Id, ValueState State, bool KeyExisted);

public sealed record BackupSwitches(bool IsEnabled, bool IsNlaRequired);

/// <summary>Lo stato di tutti i valori gestiti in un certo momento, assenti compresi.</summary>
public sealed record Backup
{
    /// <summary>Il percorso del file nell'archivio dell'app.</summary>
    public required string Id { get; init; }

    public required BackupKind Kind { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>La versione di Windows su cui è stato fatto.</summary>
    public required string Windows { get; init; }

    /// <summary>Null nei backup importati, che contengono solo valori del catalogo.</summary>
    public required BackupSwitches? Switches { get; init; }

    public required IReadOnlyList<BackupEntry> Entries { get; init; }

    /// <summary>Vero se il backup dice che la chiave non esisteva.</summary>
    public bool SaysKeyWasMissing(string key) =>
        Entries.Any(entry => !entry.KeyExisted && string.Equals(entry.Id.Key, RegistryPath.Normalize(key), StringComparison.OrdinalIgnoreCase));

    public static Backup Capture(string id, BackupKind kind, SystemSnapshot snapshot, DateTimeOffset now) => new()
    {
        Id = id,
        Kind = kind,
        CreatedAt = now,
        Windows = $"{snapshot.System.ProductName} {snapshot.System.Version} ({snapshot.System.Build})",
        Switches = new BackupSwitches(snapshot.RemoteDesktop.IsEnabled, snapshot.RemoteDesktop.IsNlaRequired),
        Entries = [.. snapshot.Values.Select(pair => new BackupEntry(pair.Key, pair.Value, snapshot.KeyExists(pair.Key.Key)))],
    };
}
