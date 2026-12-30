using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RdpHostSettings.Core.Storage;

namespace RdpHostSettings.ViewModels;

public sealed partial class BackupItem(Backup backup, BackupViewModel owner, string name, string description)
{
    public Backup Backup => backup;

    public string Name => name;

    public string Description => description;

    public bool IsInitial => backup.Kind == BackupKind.Initial;

    public bool CanDelete => !IsInitial;

    public string Glyph => backup.Kind switch
    {
        BackupKind.Initial => "\uE80F",
        BackupKind.Imported => "\uE8B5",
        _ => "\uE81C",
    };

    public IRelayCommand Restore => owner.RestoreCommand;

    public IRelayCommand Export => owner.ExportCommand;

    public IRelayCommand Delete => owner.DeleteCommand;
}

public sealed partial class BackupViewModel : PageViewModel
{
    private readonly ShellViewModel _main;

    public BackupViewModel(AppHost host, IShell shell, ShellViewModel main)
        : base(host, shell)
    {
        _main = main;
        UnreadableMessage = NoticeTitle = NoticeMessage = string.Empty;
        Refresh();
    }

    public string Intro => Text.Format("Backup_Intro", BackupStore.MaxAutomatic);

    public ObservableCollection<BackupItem> Items { get; } = [];

    [ObservableProperty]
    public partial string UnreadableMessage { get; private set; }

    /// <summary>L'esito dell'ultima importazione o esportazione.</summary>
    [ObservableProperty]
    public partial bool IsNoticeOpen { get; set; }

    [ObservableProperty]
    public partial bool IsNoticeError { get; private set; }

    [ObservableProperty]
    public partial string NoticeTitle { get; private set; }

    [ObservableProperty]
    public partial string NoticeMessage { get; private set; }

    protected override void Refresh()
    {
        var backups = Session.Backups.List();
        if (!backups.Select(backup => backup.Id).SequenceEqual(Items.Select(item => item.Backup.Id)))
        {
            Items.Clear();
            foreach (var backup in backups)
            {
                Items.Add(Describe(backup));
            }
        }

        UnreadableMessage = Session.Backups.Unreadable is { Count: > 0 } files
            ? Text.Format("Backup_Unreadable", string.Join(", ", files))
            : string.Empty;
    }

    private BackupItem Describe(Backup backup)
    {
        var date = backup.CreatedAt.LocalDateTime.ToString("G");
        var kind = Text["Backup_" + backup.Kind];
        return backup.Kind == BackupKind.Initial
            ? new BackupItem(backup, this, kind, $"{Text["Backup_InitialDescription"]} \u00B7 {date} \u00B7 {backup.Windows}")
            : new BackupItem(backup, this, date, $"{kind} \u00B7 {backup.Windows}");
    }

    [RelayCommand]
    private Task RestoreAsync(BackupItem item) => _main.RestoreAsync(item.Backup, item.Name);

    [RelayCommand]
    private async Task ExportAsync(BackupItem item)
    {
        var name = item.IsInitial ? "initial" : item.Backup.CreatedAt.LocalDateTime.ToString("yyyy-MM-dd HH.mm");
        if (await Shell.PickFileToSaveAsync($"RDP Host Settings {name}") is not { } path)
        {
            return;
        }

        try
        {
            File.WriteAllText(path, BackupStore.Export(item.Backup));
            Notify(Text["Backup_Exported"], path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Notify(Text["Backup_ExportFailed"], error.Message, isError: true);
        }
    }

    [RelayCommand]
    private async Task DeleteAsync(BackupItem item)
    {
        if (!await Shell.ConfirmAsync(Text["Backup_DeleteTitle"], Text.Format("Backup_DeleteMessage", item.Name), Text["Backup_DeleteAccept"]))
        {
            return;
        }

        try
        {
            Session.Backups.Delete(item.Backup);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Notify(Text["Backup_Title"], Text.Format("Common_Error", error.Message), isError: true);
        }

        Refresh();
    }

    [RelayCommand]
    private async Task ImportAsync()
    {
        if (await Shell.PickFileToOpenAsync() is not { } path)
        {
            return;
        }

        try
        {
            Import(File.ReadAllText(path));
        }
        catch (StateFileException error)
        {
            Notify(Text["Backup_ImportFailed"], Text["StateFileError_" + error.Error], isError: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Notify(Text["Backup_ImportFailed"], error.Message, isError: true);
        }
    }

    /// <summary>Aggiunge un backup o una combinazione letti da un file e dice quali valori sono stati ignorati.</summary>
    private void Import(string json)
    {
        var content = Session.Import(json);
        var lines = new List<string>
        {
            content.Backup is { } backup
                ? Text.Count("Backup_ImportedBackup", backup.Entries.Count)
                : Text.Format("Backup_ImportedPreset", content.Preset!.Name),
        };
        lines.AddRange(content.Ignored.GroupBy(value => value.Reason).Select(group =>
            Text.Format("Backup_Ignored_" + group.Key, string.Join(", ", group.Select(value => value.Id.Name).Distinct()))));
        if (content.HasIgnoredSwitches)
        {
            lines.Add(Text["Backup_IgnoredSwitches"]);
        }

        Notify(Text["Backup_ImportedTitle"], string.Join('\n', lines));
        Refresh();
    }

    private void Notify(string title, string message, bool isError = false)
    {
        IsNoticeOpen = false;
        IsNoticeError = isError;
        NoticeTitle = title;
        NoticeMessage = message;
        IsNoticeOpen = true;
    }
}
