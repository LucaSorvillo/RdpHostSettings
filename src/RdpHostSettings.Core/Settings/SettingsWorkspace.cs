using RdpHostSettings.Core.Backend;
using RdpHostSettings.Core.Catalog;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;

namespace RdpHostSettings.Core.Settings;

/// <summary>
/// Lo stato attuale del PC più le modifiche in sospeso. Cambiare qualcosa qui non scrive nulla sul sistema:
/// per quello serve <see cref="ApplyEngine"/>.
/// </summary>
public sealed class SettingsWorkspace
{
    private readonly ISystemBackend _backend;
    private readonly Dictionary<ValueId, ValueState> _pending = [];
    private readonly Dictionary<RemoteDesktopSwitch, bool> _pendingSwitches = [];
    private readonly HashSet<ValueId> _managed;

    public SettingsWorkspace(SettingsCatalog catalog, PolicyCatalog policies, ISystemBackend backend)
    {
        Catalog = catalog;
        Policies = policies;
        _backend = backend;
        _managed = [.. catalog.Settings.Select(setting => setting.Id), .. policies.Policies.SelectMany(policy => policy.Values)];
        Current = SystemSnapshot.Read(backend, _managed);
    }

    /// <summary>Le modifiche in sospeso o lo stato del sistema sono cambiati.</summary>
    public event EventHandler? Changed;

    public SettingsCatalog Catalog { get; }

    public PolicyCatalog Policies { get; }

    public SystemSnapshot Current { get; private set; }

    /// <summary>I soli valori che l'app può scrivere: quelli del catalogo e dei criteri RDP dell'ADMX.</summary>
    public IReadOnlySet<ValueId> ManagedValues => _managed;

    public bool HasChanges => _pending.Count + _pendingSwitches.Count > 0;

    /// <summary>Rilegge il sistema. Le modifiche in sospeso che nel frattempo sono diventate realtà spariscono.</summary>
    public void Reload()
    {
        Current = SystemSnapshot.Read(_backend, _managed);
        foreach (var (id, state) in _pending.ToList())
        {
            Store(id, state);
        }

        foreach (var (name, value) in _pendingSwitches.ToList())
        {
            Store(name, value);
        }

        Raise();
    }

    public void Discard()
    {
        _pending.Clear();
        _pendingSwitches.Clear();
        Raise();
    }

    public ValueState GetDesired(ValueId id) => _pending.GetValueOrDefault(id) ?? Current.Get(id);

    public bool IsPending(ValueId id) => _pending.ContainsKey(id);

    public void SetDesired(IEnumerable<KeyValuePair<ValueId, ValueState>> states)
    {
        foreach (var (id, state) in states)
        {
            Store(id, state);
        }

        Raise();
    }

    // Criteri

    public PolicyStatus GetPolicy(PolicyDefinition policy, bool desired = true) =>
        PolicyRules.Evaluate(policy, desired ? GetDesired : Current.Get);

    public void SetPolicy(PolicyDefinition policy, PolicyState state, IReadOnlyDictionary<string, RegistryData?>? options = null) =>
        SetDesired(PolicyRules.Compose(policy, state, options));

    /// <summary>Scrive nei Criteri di gruppo locali ciò che oggi è "Solo registro", senza cambiare i valori attivi.</summary>
    public void Align(IEnumerable<PolicyDefinition> policies) =>
        SetDesired(policies.SelectMany(policy => policy.Values).Distinct()
            .Where(id => GetDesired(id) is { Local: null, Effective: not null })
            .Select(id => KeyValuePair.Create(id, AsPolicy(id, GetDesired(id).Effective))));

    // Valori di registro del catalogo

    public void SetRegistryValue(ValueId id, RegistryData? data) => SetDesired([KeyValuePair.Create(id, AsPolicy(id, data))]);

    // Preset

    /// <summary>Il preset che corrisponde allo stato attuale o a quello in sospeso, oppure null se è Custom.</summary>
    public Preset? DetectPreset(bool desired = false, IEnumerable<Preset>? saved = null)
    {
        Func<ValueId, ValueState> read = desired ? GetDesired : Current.Get;
        return Catalog.Presets.Concat(saved ?? []).FirstOrDefault(preset => preset.Values.All(value =>
            !value.Value.IsModified || Matches(read(value.Key), value.Value.Data)));

        // Un criterio "Disattivata" che elimina il valore non è "Non configurata", anche se nel registro non si vede.
        static bool Matches(ValueState state, RegistryData? data) =>
            Equals(state.Effective, data) && (data is not null || state.Local is null);
    }

    /// <summary>Mette in sospeso i valori del preset. Tocca solo quelli del catalogo.</summary>
    public void SelectPreset(Preset preset)
    {
        foreach (var setting in Catalog.Settings)
        {
            if (preset.Values.GetValueOrDefault(setting.Id) is { IsModified: true } value)
            {
                Store(setting.Id, AsPolicy(setting.Id, value.Data));
            }
            else
            {
                _pending.Remove(setting.Id);
            }
        }

        Raise();
    }

    /// <summary>I valori attuali o in sospeso del catalogo, da salvare come preset personale.</summary>
    public Dictionary<ValueId, PresetValue> CapturePreset() =>
        Catalog.Settings.ToDictionary(setting => setting.Id, setting => new PresetValue(true, GetDesired(setting.Id).Effective));

    /// <summary>I criteri RDP configurati che nessun preset tocca.</summary>
    public IReadOnlyList<PolicyDefinition> GetOtherConfiguredPolicies() =>
    [
        .. Policies.Policies.Where(policy =>
            policy.Values.All(id => Catalog.Find(id) is null) &&
            PolicyRules.Evaluate(policy, Current.Get) is not { State: PolicyState.NotConfigured, Origin: PolicyOrigin.None }),
    ];

    /// <summary>Porta a "Non configurata" gli altri criteri RDP, oppure li lascia come sono.</summary>
    public void ResetOtherPolicies(bool reset) => SetDesired(GetOtherConfiguredPolicies().SelectMany(policy => policy.Values).Distinct()
        .Select(id => KeyValuePair.Create(id, reset ? ValueState.Absent : Current.Get(id))));

    // Interruttori della pagina Generale

    public bool GetSwitch(RemoteDesktopSwitch name, bool desired = true)
    {
        if (desired && _pendingSwitches.TryGetValue(name, out var value))
        {
            return value;
        }

        return name == RemoteDesktopSwitch.Enabled ? Current.RemoteDesktop.IsEnabled : Current.RemoteDesktop.IsNlaRequired;
    }

    public void SetSwitch(RemoteDesktopSwitch name, bool value)
    {
        Store(name, value);
        Raise();
    }

    // Modifiche

    /// <summary>Le modifiche in sospeso: prima i criteri e i valori nell'ordine del catalogo, poi gli altri criteri e gli interruttori.</summary>
    public IReadOnlyList<SettingChange> GetChanges()
    {
        var order = Catalog.Settings.Select(setting => setting.Id)
            .Concat(Policies.Policies.SelectMany(policy => policy.Values))
            .Distinct();
        return
        [
            .. order.Where(_pending.ContainsKey).Select(id => new ValueChange(id, Current.Get(id), _pending[id])),
            .. _pendingSwitches.OrderBy(item => item.Key).Select(item => new SwitchChange(item.Key, !item.Value, item.Value)),
        ];
    }

    /// <summary>Il testo obbligatorio di un criterio attivato è vuoto: gpedit non lo accetterebbe.</summary>
    public IReadOnlyList<PolicyDefinition> GetIncompletePolicies() =>
    [
        .. Policies.Policies.Where(policy =>
            policy.Values.Any(IsPending) &&
            GetPolicy(policy) is { State: PolicyState.Enabled } status &&
            policy.Elements.Any(element => element.IsRequired && status.Options[element.Id] is null or { Value: "" })),
    ];

    /// <summary>
    /// Lo stato con cui scrivere un valore: va anche nei Criteri di gruppo locali se lo definisce un criterio di questo
    /// Windows, o se una voce c'è già (altrimenti il prossimo aggiornamento dei criteri rimetterebbe quella).
    /// </summary>
    private ValueState AsPolicy(ValueId id, RegistryData? data) =>
        data is not null && (Policies.IsDefined(id) || Current.Get(id).Local is not null)
            ? ValueState.FromPolicy(new PolicyEntry(data))
            : ValueState.RegistryOnly(data);

    private void Store(ValueId id, ValueState state)
    {
        if (!_managed.Contains(id))
        {
            throw new InvalidOperationException($"{id} non è tra i valori gestiti dall'app.");
        }

        if (state == Current.Get(id))
        {
            _pending.Remove(id);
        }
        else
        {
            _pending[id] = state;
        }
    }

    private void Store(RemoteDesktopSwitch name, bool value)
    {
        if (GetSwitch(name, desired: false) == value)
        {
            _pendingSwitches.Remove(name);
        }
        else
        {
            _pendingSwitches[name] = value;
        }
    }

    private void Raise() => Changed?.Invoke(this, EventArgs.Empty);
}
