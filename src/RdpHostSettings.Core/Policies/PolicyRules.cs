using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Core.Policies;

public enum PolicyState
{
    NotConfigured,
    Enabled,
    Disabled,

    /// <summary>C'è un valore, ma non è né quello di "Attivata" né quello di "Disattivata".</summary>
    Unknown,
}

public enum PolicyOrigin
{
    None,

    /// <summary>Scritto nei Criteri di gruppo locali e attivo.</summary>
    LocalPolicy,

    /// <summary>Attivo, ma scritto da uno script direttamente nel registro: gpedit mostra "Non configurata".</summary>
    RegistryOnly,

    /// <summary>Il valore attivo non è quello dei Criteri di gruppo locali: lo decide qualcos'altro, per esempio un dominio.</summary>
    Overridden,
}

/// <param name="Options">Per ogni opzione il dato attuale, oppure null se manca.</param>
public sealed record PolicyStatus(PolicyState State, PolicyOrigin Origin, IReadOnlyDictionary<string, RegistryData?> Options);

/// <summary>Traduce lo stato di un criterio in valori di registro e viceversa, con le stesse regole di gpedit.</summary>
public static class PolicyRules
{
    public static PolicyStatus Evaluate(PolicyDefinition policy, Func<ValueId, ValueState> read)
    {
        var states = policy.Values.ToDictionary(id => id, read);
        var hasLocal = states.Values.Any(state => state.Local is not null);
        var isHonored = states.Values.All(state => state.Local is null || Equals(state.Local.Data, state.Effective));
        var hasUnlisted = states.Values.Any(state => state is { Local: null, Effective: not null });

        var origin = !isHonored ? PolicyOrigin.Overridden
            : hasUnlisted ? PolicyOrigin.RegistryOnly
            : hasLocal ? PolicyOrigin.LocalPolicy
            : PolicyOrigin.None;

        // I valori da eliminare si vedono solo nei Criteri di gruppo locali; negli altri casi conta ciò che è attivo.
        var useLocal = origin == PolicyOrigin.LocalPolicy;
        PolicyEntry? Entry(ValueId id) => useLocal
            ? states[id].Local
            : states[id].Effective is { } data ? new PolicyEntry(data) : null;

        var options = policy.Elements.ToDictionary(element => element.Id, element => Entry(element.ValueId)?.Data);
        return new PolicyStatus(Infer(policy, Entry), origin, options);
    }

    /// <summary>I valori che portano il criterio nello stato indicato. "Non configurata" li toglie tutti.</summary>
    /// <param name="options">I dati delle opzioni, usati solo per "Attivata". Un'opzione assente resta non scritta.</param>
    public static IReadOnlyDictionary<ValueId, ValueState> Compose(
        PolicyDefinition policy, PolicyState state, IReadOnlyDictionary<string, RegistryData?>? options = null)
    {
        var result = policy.Values.ToDictionary(id => id, _ => ValueState.Absent);
        void Put(ValueId id, PolicyEntry entry) => result[id] = ValueState.FromPolicy(entry);

        switch (state)
        {
            case PolicyState.Enabled:
                if (policy.Toggle is { } on)
                {
                    Put(on, policy.EnabledValue);
                }

                foreach (var item in policy.EnabledList)
                {
                    Put(item.ValueId, item.Entry);
                }

                foreach (var element in policy.Elements)
                {
                    if (options?.GetValueOrDefault(element.Id) is { } data)
                    {
                        Put(element.ValueId, new PolicyEntry(data));
                    }
                }

                break;

            case PolicyState.Disabled:
                // Le opzioni si eliminano, a meno che il criterio non indichi un valore preciso per "Disattivata".
                foreach (var element in policy.Elements)
                {
                    Put(element.ValueId, PolicyEntry.Delete);
                }

                if (policy.Toggle is { } off)
                {
                    Put(off, policy.DisabledValue);
                }

                foreach (var item in policy.DisabledList)
                {
                    Put(item.ValueId, item.Entry);
                }

                break;

            case PolicyState.Unknown:
                throw new ArgumentOutOfRangeException(nameof(state), "Uno stato sconosciuto si può leggere, non scrivere.");
        }

        return result;
    }

    /// <summary>
    /// Le opzioni che gpedit propone quando si attiva un criterio. Un testo vuoto si scrive vuoto: senza, un criterio
    /// fatto solo di testi non si distinguerebbe da "Non configurata".
    /// </summary>
    public static Dictionary<string, RegistryData?> DefaultOptions(PolicyDefinition policy) =>
        policy.Elements.ToDictionary(element => element.Id, DefaultOption);

    public static RegistryData? DefaultOption(PolicyElement element) => element switch
    {
        ChoiceElement choice => choice.DefaultItem.Data,
        NumberElement number => RegistryData.DWord(number.Default),
        TextElement text => RegistryData.Text(text.Default, text.IsExpandable),
        _ => null,
    };

    private static PolicyState Infer(PolicyDefinition policy, Func<ValueId, PolicyEntry?> entry)
    {
        bool Matches(IReadOnlyList<PolicyListItem> list) => list.Count > 0 && list.All(item => item.Entry.Equals(entry(item.ValueId)));

        var toggle = policy.Toggle is { } id ? entry(id) : null;
        var isEnabled = (toggle is not null && toggle == policy.EnabledValue) || Matches(policy.EnabledList);
        var isDisabled = (toggle is not null && toggle == policy.DisabledValue) || Matches(policy.DisabledList);

        if (isEnabled != isDisabled)
        {
            return isEnabled ? PolicyState.Enabled : PolicyState.Disabled;
        }

        if (isEnabled || toggle is not null)
        {
            return PolicyState.Unknown;
        }

        // Senza un valore principale decidono le opzioni: una presente vale "Attivata", solo eliminate vale "Disattivata".
        var options = policy.Elements.Select(element => entry(element.ValueId)).OfType<PolicyEntry>().ToList();
        if (options.Count == 0)
        {
            var hasListValues = policy.EnabledList.Concat(policy.DisabledList).Any(item => entry(item.ValueId) is not null);
            return hasListValues ? PolicyState.Unknown : PolicyState.NotConfigured;
        }

        return options.Any(option => !option.IsDelete) ? PolicyState.Enabled : PolicyState.Disabled;
    }
}
