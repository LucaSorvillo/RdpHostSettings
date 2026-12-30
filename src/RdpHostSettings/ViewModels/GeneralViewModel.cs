using CommunityToolkit.Mvvm.Input;
using RdpHostSettings.Core.Settings;
using RdpHostSettings.Core.Storage;

namespace RdpHostSettings.ViewModels;

public sealed partial class GeneralViewModel(AppHost host, IShell shell) : PageViewModel(host, shell)
{
    public bool IsRemoteDesktopOn
    {
        get => Workspace.GetSwitch(RemoteDesktopSwitch.Enabled);
        set => Workspace.SetSwitch(RemoteDesktopSwitch.Enabled, value);
    }

    public bool IsNlaOn
    {
        get => Workspace.GetSwitch(RemoteDesktopSwitch.NetworkLevelAuthentication);
        set => Workspace.SetSwitch(RemoteDesktopSwitch.NetworkLevelAuthentication, value);
    }

    /// <summary>Se decide un criterio, l'interruttore non avrebbe effetto.</summary>
    public bool CanChangeRemoteDesktop => CanEdit && !Workspace.Current.RemoteDesktop.IsEnabledByPolicy;

    public bool CanChangeNla => CanEdit && !Workspace.Current.RemoteDesktop.IsNlaByPolicy;

    public string RemoteDesktopDescription =>
        Text[Workspace.Current.RemoteDesktop.IsEnabledByPolicy ? "General_ByPolicy" : "General_RemoteDesktopDescription"];

    public string NlaDescription => Text[Workspace.Current.RemoteDesktop.IsNlaByPolicy ? "General_ByPolicy" : "General_NlaDescription"];

    public string Port => Workspace.Current.RemoteDesktop.Port.ToString();

    public string ServiceState => Text["ServiceState_" + Workspace.Current.RemoteDesktop.ServiceState];

    public string ActivePreset => Workspace.DetectPreset(saved: Session.Presets.List())?.Name ?? PresetStore.CustomName;

    public string RestartState => Text[Session.IsRestartNeeded ? "General_RestartNeeded" : "General_RestartNotNeeded"];

    // Le proprietà si calcolano dallo stato attuale: basta dire che possono essere cambiate tutte.
    protected override void Refresh() => OnPropertyChanged(string.Empty);

    [RelayCommand]
    private void OpenPresets() => Shell.Navigate(PageKey.Presets);
}
