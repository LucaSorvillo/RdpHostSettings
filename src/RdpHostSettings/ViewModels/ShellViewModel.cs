using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RdpHostSettings.Core.Settings;

namespace RdpHostSettings.ViewModels;

/// <summary>Le parti sempre visibili: avvisi in alto e barra delle modifiche in basso.</summary>
public sealed partial class ShellViewModel : PageViewModel
{
    private bool _isRestartPostponed;

    public ShellViewModel(AppHost host, IShell shell)
        : base(host, shell)
    {
        PendingText = string.Empty;
        Refresh();
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    public partial bool HasChanges { get; private set; }

    [ObservableProperty]
    public partial string PendingText { get; private set; }

    [ObservableProperty]
    public partial bool IsRestartNeeded { get; private set; }

    public bool IsSimulation => Host.IsSimulation;

    public string SimulationMessage => Text.Format("Simulation_Message", Host.Scenario?.Name.For(Text.Language));

    public bool IsReadOnly => !CanEdit;

    public string ReadOnlyMessage => IsReadOnly ? Text["ReadOnly_" + Session.ReadOnlyReason] : string.Empty;

    public bool HasDataError => Session.InitialBackupError is not null;

    public string DataErrorMessage => Text.Format("Data_ErrorMessage", Session.InitialBackupError?.Message);

    public string RestartMessage => Workspace.Current.System.IsRemoteSession
        ? Text["Restart_Message"] + " " + Text["Restart_Remote"]
        : Text["Restart_Message"];

    /// <summary>Mostra le modifiche in sospeso, con la possibilità di applicarle.</summary>
    [RelayCommand]
    public Task ReviewAsync() => ReviewAsync(Text["Review_Title"]);

    /// <summary>Mette in sospeso il ritorno a un backup e mostra la stessa anteprima delle altre modifiche.</summary>
    public async Task RestoreAsync(Core.Storage.Backup backup, string name)
    {
        Session.SelectBackup(backup);
        if (!Workspace.HasChanges)
        {
            await Shell.ShowMessageAsync(Text.Format("Review_RestoreTitle", name), Text["Review_NothingToRestore"]);
            return;
        }

        await ReviewAsync(Text.Format("Review_RestoreTitle", name));
    }

    protected override void Refresh()
    {
        var count = Workspace.GetChanges().Count;
        HasChanges = count > 0;
        PendingText = Text.Count("Pending", count);
        IsRestartNeeded = Session.IsRestartNeeded && !_isRestartPostponed;
    }

    private async Task ReviewAsync(string title)
    {
        var rows = Workspace.GetChanges().Select(change => ChangeRow.Create(Host.Changes.Describe(change), Host)).ToList();
        if (await Shell.ReviewAsync(title, rows, CanEdit))
        {
            await ApplyAsync();
        }
    }

    private bool CanApply() => HasChanges && CanEdit;

    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task ApplyAsync()
    {
        if (Workspace.GetIncompletePolicies() is { Count: > 0 } incomplete)
        {
            var names = string.Join(", ", incomplete.Select(policy => $"\"{policy.DisplayName}\""));
            await Shell.ShowMessageAsync(Text["Apply_IncompleteTitle"], Text.Format("Apply_IncompleteMessage", names));
            return;
        }

        foreach (var change in Workspace.GetChanges().OfType<SwitchChange>().Where(change => change.NeedsConfirmation))
        {
            if (!await ConfirmSwitchingOffAsync(change.Switch))
            {
                return;
            }
        }

        try
        {
            var report = await Shell.RunWithProgressAsync(Text["Apply_Running"], Text["Apply_RunningDetail"], Session.ApplyAsync);
            _isRestartPostponed = false;
            await Shell.ShowReportAsync(report, [.. report.Rows.Select(row => ChangeRow.Create(row, Host))]);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            await Shell.ShowMessageAsync(Text["Apply_Failed"], $"{Text["Apply_NothingWritten"]}\n\n{Text.Format("Common_Error", error.Message)}");
        }

        Refresh();
    }

    private Task<bool> ConfirmSwitchingOffAsync(RemoteDesktopSwitch name)
    {
        var message = Text[$"Confirm_Disable{name}Message"];
        if (name == RemoteDesktopSwitch.Enabled && Workspace.Current.System.IsRemoteSession)
        {
            message += "\n\n" + Text["Confirm_DisableEnabledRemote"];
        }

        return Shell.ConfirmAsync(Text[$"Confirm_Disable{name}Title"], message, Text["Confirm_Disable"]);
    }

    [RelayCommand]
    private void Discard() => Workspace.Discard();

    /// <summary>Rilegge lo stato del PC.</summary>
    [RelayCommand]
    private void Reload() => Workspace.Reload();

    /// <summary>Il riavvio parte solo da qui, dopo una conferma.</summary>
    [RelayCommand]
    private async Task RestartAsync()
    {
        var message = Text["Restart_ConfirmMessage"];
        if (Workspace.Current.System.IsRemoteSession)
        {
            message += "\n\n" + Text["Restart_ConfirmRemote"];
        }

        if (!await Shell.ConfirmAsync(Text["Restart_ConfirmTitle"], message, Text["Restart_Now"]))
        {
            return;
        }

        try
        {
            Session.Restart();
            if (IsSimulation)
            {
                Workspace.Reload();
                await Shell.ShowMessageAsync(Text["Simulation_Title"], Text["Restart_Simulated"]);
            }
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            await Shell.ShowMessageAsync(Text["Restart_Title"], Text.Format("Common_Error", error.Message));
        }
    }

    [RelayCommand]
    private void PostponeRestart()
    {
        _isRestartPostponed = true;
        Refresh();
    }
}
