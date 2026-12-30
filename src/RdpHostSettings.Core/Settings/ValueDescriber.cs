using RdpHostSettings.Core.Catalog;
using RdpHostSettings.Core.Localization;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;

namespace RdpHostSettings.Core.Settings;

/// <summary>Le etichette che accompagnano un valore.</summary>
public enum ValueLabel
{
    NotDefinedByWindows,
    WholeComputer,
    UncertainEffect,

    /// <summary>Attivo nel registro, ma gpedit mostra "Non configurata".</summary>
    RegistryOnly,

    /// <summary>Il criterio non esiste nell'ADMX di questo Windows.</summary>
    NotInGpedit,

    /// <summary>Il valore attivo non è quello dei Criteri di gruppo locali.</summary>
    ControlledElsewhere,
}

/// <param name="Main">Lo stato con i nomi di Windows, per esempio "Attivata: Media".</param>
/// <param name="Raw">Il dato come in regedit, se il testo principale non lo mostra già.</param>
public sealed record ValueText(string Main, string? Raw = null);

/// <summary>Descrive i valori con i nomi di gpedit e di regedit.</summary>
public sealed class ValueDescriber(SettingsCatalog catalog, PolicyCatalog policies, Localizer text)
{
    /// <summary>Il nome del criterio, oppure quello del valore di registro.</summary>
    public string Title(ValueId id) => policies.FindByValue(id) is { Count: > 0 } found
        ? string.Join(" / ", found.Select(policy => policy.DisplayName))
        : id.Name;

    public ValueText Describe(ValueId id, ValueState state)
    {
        if (policies.FindByValue(id) is not { Count: > 0 } found)
        {
            return new ValueText(state.Effective?.ToString() ?? text["Value_Absent"]);
        }

        // Ogni riga parla di un solo valore: gli altri dello stesso criterio hanno la loro.
        var policy = found[0];
        var status = PolicyRules.Evaluate(policy, other => other == id ? state : ValueState.Absent);
        var element = policy.Elements.FirstOrDefault(item => item.ValueId == id);
        var name = StateName(status.State);
        return status.State switch
        {
            PolicyState.Enabled when element is not null && state.Effective is { } data => WithOption(name, OptionName(element, data), data),
            PolicyState.Unknown when state.Effective is { } data => new ValueText(Unexpected(data)),
            _ => new ValueText(name, state.Effective?.ToString()),
        };
    }

    public string StateName(PolicyState state) => text["PolicyState_" + state];

    /// <summary>Il nome dell'opzione in gpedit, oppure il numero con l'avviso se Windows non lo prevede.</summary>
    public string OptionName(PolicyElement element, RegistryData data) => element switch
    {
        ChoiceElement choice when choice.Find(data) is { } item => item.DisplayName,
        NumberElement number when IsExpected(number, data) => Plain(data),
        TextElement when IsExpected(element, data) => data.ToString(),
        _ => Unexpected(data),
    };

    public string Unexpected(RegistryData data) => text.Format("Value_Unexpected", Plain(data));

    public IReadOnlyList<ValueLabel> Labels(ValueId id, ValueState state)
    {
        var labels = new List<ValueLabel>();
        var isDefined = policies.IsDefined(id);
        if (state.Local is { } local && !Equals(local.Data, state.Effective))
        {
            labels.Add(ValueLabel.ControlledElsewhere);
        }
        else if (isDefined && state is { Local: null, Effective: not null })
        {
            labels.Add(ValueLabel.RegistryOnly);
        }

        if (state.Effective is { } data && !IsExpected(id, data))
        {
            labels.Add(ValueLabel.NotDefinedByWindows);
        }

        if (catalog.Find(id) is { } setting)
        {
            if (setting.Kind == SettingKind.Policy && !isDefined)
            {
                labels.Add(ValueLabel.NotInGpedit);
            }

            if (setting.Scope == SettingScope.Computer)
            {
                labels.Add(ValueLabel.WholeComputer);
            }

            if (setting.IsUncertain)
            {
                labels.Add(ValueLabel.UncertainEffect);
            }
        }

        return labels;
    }

    public string LabelName(ValueLabel label) => text["Label_" + label];

    /// <summary>Vero se almeno un criterio di Windows prevede questo dato, o se nessun criterio definisce il valore.</summary>
    private bool IsExpected(ValueId id, RegistryData data)
    {
        var found = policies.FindByValue(id);
        return found.Count == 0 || found.Any(policy =>
            (policy.Toggle == id && (data.Equals(policy.EnabledValue.Data) || data.Equals(policy.DisabledValue.Data))) ||
            policy.EnabledList.Concat(policy.DisabledList).Any(item => item.ValueId == id && data.Equals(item.Entry.Data)) ||
            policy.Elements.Any(element => element.ValueId == id && IsExpected(element, data)));
    }

    private static bool IsExpected(PolicyElement element, RegistryData data) => element switch
    {
        ChoiceElement choice => choice.Find(data) is not null,
        NumberElement number => data.Number is { } value && value >= number.Min && value <= number.Max,
        _ => data.Value is string,
    };

    private static ValueText WithOption(string state, string option, RegistryData data) =>
        new($"{state}: {option}", option == data.ToString() ? null : data.ToString());

    private static string Plain(RegistryData data) => data.Number is { } number ? number.ToString() : data.ToString();
}
