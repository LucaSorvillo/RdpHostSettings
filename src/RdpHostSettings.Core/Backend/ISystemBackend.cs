using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Core.Backend;

/// <summary>Il registro sotto HKLM, vista a 64 bit.</summary>
public interface IRegistryStore
{
    bool KeyExists(string key);

    RegistryData? Read(ValueId id);

    /// <summary>Scrive il valore e, se serve, crea la chiave.</summary>
    void Write(ValueId id, RegistryData data);

    void Delete(ValueId id);

    /// <summary>Elimina la chiave se non contiene né valori né sottochiavi. Restituisce vero se l'ha eliminata.</summary>
    bool DeleteKeyIfEmpty(string key);
}

/// <summary>I Criteri di gruppo locali del computer.</summary>
public interface ILocalPolicyStore
{
    IReadOnlyDictionary<ValueId, PolicyEntry> Read();

    /// <summary>
    /// Scrive o toglie (null) le voci indicate con un solo salvataggio, fa aggiornare i criteri e aspetta che siano attivi.
    /// </summary>
    void Apply(IReadOnlyDictionary<ValueId, PolicyEntry?> changes);
}

/// <param name="IsEnabledByPolicy">Un criterio decide se Desktop remoto è attivo: l'interruttore non avrebbe effetto.</param>
/// <param name="IsNlaByPolicy">Un criterio decide se serve l'autenticazione a livello di rete.</param>
/// <param name="ServiceState">Lo stato di TermService.</param>
public sealed record RemoteDesktopStatus(
    bool IsEnabled, bool IsNlaRequired, int Port, ServiceState ServiceState, bool IsEnabledByPolicy, bool IsNlaByPolicy);

public enum ServiceState
{
    Unknown,
    Stopped,
    Starting,
    Running,
    Stopping,
    Paused,
}

/// <summary>Desktop remoto acceso o spento e NLA, tramite WMI.</summary>
public interface IRemoteDesktopService
{
    RemoteDesktopStatus Read();

    void SetEnabled(bool isEnabled);

    void SetNlaRequired(bool isRequired);
}

/// <param name="ProductName">Per esempio "Windows 11 Pro".</param>
/// <param name="EditionId">Per esempio "Professional"; le edizioni Home iniziano con "Core".</param>
/// <param name="Version">Per esempio "26H2".</param>
/// <param name="LastBoot">Quando è stato avviato il PC: serve a capire se il riavvio richiesto è già avvenuto.</param>
public sealed record SystemInfo(
    string ProductName, string EditionId, string Version, int Build, bool IsRemoteSession, bool IsAdministrator, DateTimeOffset LastBoot)
{
    /// <summary>Le edizioni Home non possono fare da host di Desktop remoto.</summary>
    public bool CanHostRemoteDesktop => !EditionId.StartsWith("Core", StringComparison.OrdinalIgnoreCase);
}

public interface ISystemInfoReader
{
    SystemInfo Read();
}

public interface IRestartService
{
    void Restart();
}

/// <summary>Tutto ciò che l'app tocca fuori da sé. In simulazione è in memoria.</summary>
public interface ISystemBackend
{
    IRegistryStore Registry { get; }

    ILocalPolicyStore LocalPolicy { get; }

    IRemoteDesktopService RemoteDesktop { get; }

    ISystemInfoReader Info { get; }

    IRestartService Restart { get; }
}
