using RdpHostSettings.Core.Backend;
using RdpHostSettings.Core.Catalog;
using RdpHostSettings.Core.Policies;
using RdpHostSettings.Core.Storage;

namespace RdpHostSettings.Core.Settings;

public enum ReadOnlyReason
{
    None,

    /// <summary>Windows Home non può fare da host di Desktop remoto.</summary>
    UnsupportedEdition,

    NotAdministrator,
}

/// <summary>Una sessione dell'app su un PC, vero o simulato: unisce modifiche, backup, preset e riavvio.</summary>
public sealed class HostSession
{
    private readonly ISystemBackend _backend;
    private readonly AppSettingsStore _settingsStore;
    private readonly TimeProvider _time;
    private Backup? _restoring;

    public HostSession(ISystemBackend backend, IDataStore data, SettingsCatalog catalog, PolicyCatalog policies, TimeProvider? time = null)
    {
        _backend = backend;
        _time = time ?? TimeProvider.System;
        _settingsStore = new AppSettingsStore(data);
        Data = data;
        Settings = _settingsStore.Load();
        Backups = new BackupStore(data, _time);
        Presets = new PresetStore(data, catalog);
        Workspace = new SettingsWorkspace(catalog, policies, backend);
        Workspace.Changed += (_, _) =>
        {
            if (!Workspace.HasChanges)
            {
                _restoring = null;
            }
        };

        // Lo stato iniziale va salvato prima di qualsiasi scrittura. Se non riesce, ci riprova Applica e lì si ferma.
        try
        {
            Backups.EnsureInitial(Workspace.Current);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            InitialBackupError = error;
        }
    }

    public IDataStore Data { get; }

    public SettingsWorkspace Workspace { get; }

    public BackupStore Backups { get; }

    public PresetStore Presets { get; }

    public AppSettings Settings { get; private set; }

    /// <summary>Perché non è stato possibile salvare lo stato iniziale, oppure null.</summary>
    public Exception? InitialBackupError { get; private set; }

    public ReadOnlyReason ReadOnlyReason =>
        !Workspace.Current.System.CanHostRemoteDesktop ? ReadOnlyReason.UnsupportedEdition
        : !Workspace.Current.System.IsAdministrator ? ReadOnlyReason.NotAdministrator
        : ReadOnlyReason.None;

    /// <summary>Ci sono modifiche applicate dopo l'ultimo avvio del PC.</summary>
    public bool IsRestartNeeded => Settings.RestartNeededSince > Workspace.Current.System.LastBoot;

    public void SaveSettings(AppSettings settings)
    {
        Settings = settings;
        _settingsStore.Save(settings);
    }

    /// <summary>Mette in sospeso il ritorno allo stato di un backup, valori assenti compresi.</summary>
    public void SelectBackup(Backup backup)
    {
        Workspace.Discard();
        Workspace.SetDesired(backup.Entries
            .Where(entry => Workspace.ManagedValues.Contains(entry.Id))
            .Select(entry => KeyValuePair.Create(entry.Id, entry.State)));

        if (backup.Switches is { } switches)
        {
            Workspace.SetSwitch(RemoteDesktopSwitch.Enabled, switches.IsEnabled);
            Workspace.SetSwitch(RemoteDesktopSwitch.NetworkLevelAuthentication, switches.IsNlaRequired);
        }

        _restoring = backup;
    }

    /// <summary>Aggiunge all'archivio un backup o una combinazione scelti dall'utente, con i soli valori del catalogo.</summary>
    /// <exception cref="StateFileException">Il file non è utilizzabile.</exception>
    public StateFileContent Import(string json)
    {
        var content = StateFile.Import(string.Empty, json, Workspace.Catalog);
        if (content.Preset is { } preset)
        {
            // Se il nome manca o è già usato se ne trova uno libero: l'importazione non sovrascrive nulla.
            var baseName = preset.Name.Trim() is { Length: > 0 } text ? text[..Math.Min(text.Length, PresetStore.MaxNameLength - 5)] : "Import";
            var name = baseName;
            for (var copy = 2; !Presets.IsNameAvailable(name); copy++)
            {
                name = $"{baseName} ({copy})";
            }

            return content with { Preset = Presets.Save(name, preset.Values) };
        }

        return content with { Backup = Backups.AddImported(content.Backup!) };
    }

    /// <summary>Crea un backup, scrive le modifiche in sospeso, le rilegge e restituisce l'esito riga per riga.</summary>
    /// <exception cref="InvalidOperationException">L'app è in sola lettura.</exception>
    /// <exception cref="IOException">Il backup non è riuscito: in quel caso non viene scritto nulla.</exception>
    public async Task<ApplyReport> ApplyAsync()
    {
        if (ReadOnlyReason != ReadOnlyReason.None)
        {
            throw new InvalidOperationException("L'app è in sola lettura.");
        }

        // Il sistema può essere cambiato da quando è stato letto: backup e modifiche partono da com'è adesso.
        Workspace.Reload();
        var changes = Workspace.GetChanges();
        var restoring = _restoring;

        var report = await Task.Run(() =>
        {
            Backups.EnsureInitial(Workspace.Current);
            Backups.AddAutomatic(Workspace.Current);
            var initial = Backups.Initial;
            return new ApplyEngine(_backend, Workspace.ManagedValues, key =>
                initial?.SaysKeyWasMissing(key) == true || restoring?.SaysKeyWasMissing(key) == true).Apply(changes);
        });

        InitialBackupError = null;
        if (report.IsSuccess)
        {
            if (changes.Any(NeedsRestart))
            {
                SaveSettings(Settings with { RestartNeededSince = _time.GetLocalNow() });
            }

            // Anche i valori decisi da altri escono dalle modifiche in sospeso: riproporli non servirebbe.
            Workspace.Discard();
        }

        Workspace.Reload();
        return report;
    }

    public void Restart() => _backend.Restart.Restart();

    private bool NeedsRestart(SettingChange change) =>
        change is ValueChange { IsAlignmentOnly: false } value && (Workspace.Catalog.Find(value.Id)?.RestartRequired ?? true);
}
