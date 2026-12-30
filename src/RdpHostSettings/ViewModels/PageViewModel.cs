using CommunityToolkit.Mvvm.ComponentModel;
using RdpHostSettings.Core.Localization;
using RdpHostSettings.Core.Settings;

namespace RdpHostSettings.ViewModels;

/// <summary>Base delle pagine: si aggiorna quando cambiano le modifiche in sospeso o lo stato del PC.</summary>
public abstract partial class PageViewModel : ObservableObject
{
    protected PageViewModel(AppHost host, IShell shell)
    {
        Host = host;
        Shell = shell;
        Workspace.Changed += OnWorkspaceChanged;
    }

    protected AppHost Host { get; }

    protected IShell Shell { get; }

    protected HostSession Session => Host.Session;

    protected SettingsWorkspace Workspace => Host.Session.Workspace;

    protected Localizer Text => Host.Text;

    /// <summary>Le impostazioni si possono cambiare.</summary>
    public bool CanEdit => Session.ReadOnlyReason == ReadOnlyReason.None;

    /// <summary>Da chiamare quando la pagina non serve più, cioè al cambio di lingua.</summary>
    public void Detach() => Workspace.Changed -= OnWorkspaceChanged;

    protected abstract void Refresh();

    private void OnWorkspaceChanged(object? sender, EventArgs e) => Refresh();
}
