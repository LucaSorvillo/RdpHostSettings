using RdpHostSettings.Core.Localization;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;

namespace RdpHostSettings.Core.Settings;

/// <param name="Detail">Il nome del valore per un criterio, la chiave per un valore di registro.</param>
/// <param name="Note">Una precisazione, per esempio se il valore attivo non cambia.</param>
/// <param name="Labels">Le etichette del valore dopo la modifica.</param>
public sealed record ChangeDescription(
    string Title, string Detail, ValueText Before, ValueText After, string? Note, IReadOnlyList<ValueLabel> Labels);

/// <summary>Trasforma una modifica nella riga "prima → dopo" dell'anteprima e dell'esito.</summary>
public sealed class ChangeDescriber(PolicyCatalog policies, ValueDescriber values, Localizer text)
{
    public ChangeDescription Describe(SettingChange change) => change switch
    {
        ValueChange value => Describe(value),
        SwitchChange toggle => new ChangeDescription(
            SwitchName(toggle.Switch), string.Empty, new ValueText(SwitchState(toggle.Before)), new ValueText(SwitchState(toggle.After)), null, []),
        _ => throw new ArgumentOutOfRangeException(nameof(change)),
    };

    /// <summary>Un valore che il preset lascia com'è: al posto del "dopo" c'è la spiegazione.</summary>
    public ChangeDescription DescribeUnmodified(ValueId id, ValueState state) => new(
        values.Title(id), Detail(id), values.Describe(id, state), new ValueText(text["Change_Unmodified"]), null, Labels(id, state));

    public string SwitchName(RemoteDesktopSwitch name) => text["Switch_" + name];

    public string SwitchState(bool isOn) => text[isOn ? "Switch_On" : "Switch_Off"];

    private ChangeDescription Describe(ValueChange change)
    {
        // Se il valore attivo non cambia, a cambiare è solo quello che mostra gpedit.
        var note = !change.IsAlignmentOnly ? null
            : text[change.After.Local is null ? "Change_LeavesLocalPolicy" : "Change_JoinsLocalPolicy"];
        return new ChangeDescription(
            values.Title(change.Id),
            Detail(change.Id),
            values.Describe(change.Id, change.Before),
            values.Describe(change.Id, change.After),
            note,
            Labels(change.Id, change.After));
    }

    private string Detail(ValueId id) => policies.IsDefined(id) ? id.Name : RegistryPath.Display(id.Key);

    /// <summary>Chi controlla il valore riguarda lo stato attuale, non la modifica.</summary>
    private List<ValueLabel> Labels(ValueId id, ValueState state) =>
        [.. values.Labels(id, state).Where(label => label is not (ValueLabel.RegistryOnly or ValueLabel.ControlledElsewhere))];
}
