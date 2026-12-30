using RdpHostSettings.Core.Backend;
using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Core.Simulation;

/// <summary>
/// Un PC in memoria che si comporta come quello vero: i Criteri di gruppo locali arrivano nel registro solo con
/// l'aggiornamento dei criteri, e quelli del dominio vincono.
/// </summary>
public sealed class SimulatedBackend : ISystemBackend, IRegistryStore, ILocalPolicyStore, IRemoteDesktopService, ISystemInfoReader, IRestartService
{
    private readonly HashSet<string> _keys = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<ValueId, RegistryData> _values;
    private readonly Dictionary<ValueId, PolicyEntry> _localPolicy;
    private readonly IReadOnlyDictionary<ValueId, RegistryData> _managed;
    private RemoteDesktopStatus _remoteDesktop;
    private SystemInfo _system;

    public SimulatedBackend(Scenario scenario)
    {
        foreach (var key in scenario.Keys)
        {
            AddKey(key);
        }

        _values = new(scenario.Values);
        _localPolicy = new(scenario.LocalPolicy);
        _managed = scenario.Managed;
        _remoteDesktop = scenario.RemoteDesktop;
        _system = scenario.System;
    }

    /// <summary>Per provare gli errori: se restituisce vero, la scrittura o l'eliminazione di quel valore fallisce.</summary>
    public Func<ValueId, bool>? FailsOn { get; set; }

    /// <summary>Per provare gli errori: fa fallire il salvataggio dei Criteri di gruppo locali.</summary>
    public bool FailsOnPolicySave { get; set; }

    /// <summary>Per provare gli errori: fa fallire Desktop remoto e NLA.</summary>
    public bool FailsOnSwitches { get; set; }

    public int RestartCount { get; private set; }

    /// <summary>Quante volte è stato scritto qualcosa, riuscito o no.</summary>
    public int WriteCount { get; private set; }

    internal IReadOnlyDictionary<ValueId, RegistryData> Values => _values;

    internal IReadOnlyDictionary<ValueId, PolicyEntry> LocalEntries => _localPolicy;

    internal IReadOnlySet<string> Keys => _keys;

    public IRegistryStore Registry => this;

    public ILocalPolicyStore LocalPolicy => this;

    public IRemoteDesktopService RemoteDesktop => this;

    public ISystemInfoReader Info => this;

    public IRestartService Restart => this;

    public bool KeyExists(string key) => _keys.Contains(RegistryPath.Normalize(key));

    public RegistryData? Read(ValueId id) => _values.GetValueOrDefault(id);

    public void Write(ValueId id, RegistryData data)
    {
        ThrowIfFailing(id);
        AddKey(id.Key);
        _values[id] = data;
    }

    public void Delete(ValueId id)
    {
        ThrowIfFailing(id);
        _values.Remove(id);
    }

    public bool DeleteKeyIfEmpty(string key)
    {
        WriteCount++;
        var path = RegistryPath.Normalize(key);
        var isInUse = _values.Keys.Any(id => id.Key.Equals(path, StringComparison.OrdinalIgnoreCase))
            || _keys.Any(other => other.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase));
        return !isInUse && _keys.Remove(path);
    }

    IReadOnlyDictionary<ValueId, PolicyEntry> ILocalPolicyStore.Read() => new Dictionary<ValueId, PolicyEntry>(_localPolicy);

    public void Apply(IReadOnlyDictionary<ValueId, PolicyEntry?> changes)
    {
        WriteCount++;
        if (FailsOnPolicySave)
        {
            throw new IOException("Simulazione: salvataggio dei Criteri di gruppo locali non riuscito.");
        }

        foreach (var (id, entry) in changes)
        {
            var wasListed = _localPolicy.ContainsKey(id);
            if (entry is null)
            {
                _localPolicy.Remove(id);
            }
            else
            {
                _localPolicy[id] = entry;
            }

            // Windows toglie dal registro solo ciò che aveva scritto lui: i valori lasciati da uno script restano.
            if (entry?.Data is { } data)
            {
                AddKey(id.Key);
                _values[id] = data;
            }
            else if (wasListed || entry is not null)
            {
                _values.Remove(id);
            }
        }

        // L'aggiornamento riapplica tutti i criteri, e quelli del dominio vincono.
        foreach (var (id, data) in _managed)
        {
            AddKey(id.Key);
            _values[id] = data;
        }
    }

    RemoteDesktopStatus IRemoteDesktopService.Read() => _remoteDesktop;

    public void SetEnabled(bool isEnabled) => SetSwitch(_remoteDesktop with { IsEnabled = isEnabled });

    public void SetNlaRequired(bool isRequired) => SetSwitch(_remoteDesktop with { IsNlaRequired = isRequired });

    SystemInfo ISystemInfoReader.Read() => _system;

    void IRestartService.Restart()
    {
        RestartCount++;
        _system = _system with { LastBoot = DateTimeOffset.Now };
    }

    private void AddKey(string key)
    {
        for (var path = RegistryPath.Normalize(key); path.Length > 0; path = path.Contains('\\') ? path[..path.LastIndexOf('\\')] : string.Empty)
        {
            _keys.Add(path);
        }
    }

    private void SetSwitch(RemoteDesktopStatus status)
    {
        WriteCount++;
        if (FailsOnSwitches)
        {
            throw new InvalidOperationException("Simulazione: WMI non risponde.");
        }

        _remoteDesktop = status;
    }

    private void ThrowIfFailing(ValueId id)
    {
        WriteCount++;
        if (FailsOn?.Invoke(id) == true)
        {
            throw new UnauthorizedAccessException($"Simulazione: accesso negato a {id}.");
        }
    }
}
