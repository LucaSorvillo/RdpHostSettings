using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Core.Settings;

/// <summary>Una modifica da rivedere, applicare o annullare.</summary>
public abstract record SettingChange;

/// <summary>Un valore di registro, scritto da un criterio oppure no.</summary>
public sealed record ValueChange(ValueId Id, ValueState Before, ValueState After) : SettingChange
{
    /// <summary>Il valore attivo non cambia: lo si scrive soltanto anche nei Criteri di gruppo locali.</summary>
    public bool IsAlignmentOnly => Equals(Before.Effective, After.Effective);
}

public enum RemoteDesktopSwitch
{
    Enabled,
    NetworkLevelAuthentication,
}

/// <summary>Desktop remoto oppure NLA, accesi o spenti.</summary>
public sealed record SwitchChange(RemoteDesktopSwitch Switch, bool Before, bool After) : SettingChange
{
    /// <summary>Spegnere Desktop remoto o NLA può chiudere fuori l'utente o abbassare la sicurezza: serve una conferma.</summary>
    public bool NeedsConfirmation => !After;
}
