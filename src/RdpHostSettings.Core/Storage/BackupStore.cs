using System.Globalization;
using RdpHostSettings.Core.Settings;

namespace RdpHostSettings.Core.Storage;

/// <summary>I backup dell'app: lo stato iniziale, gli ultimi automatici e quelli importati.</summary>
public sealed class BackupStore(IDataStore data, TimeProvider time)
{
    public const int MaxAutomatic = 20;

    private const string Folder = "backup";

    private static readonly string InitialPath = Path.Combine(Folder, "initial.json");

    /// <summary>I file che non si riescono a leggere. L'app non li tocca.</summary>
    public IReadOnlyList<string> Unreadable { get; private set; } = [];

    public Backup? Initial => List().FirstOrDefault(backup => backup.Kind == BackupKind.Initial);

    /// <summary>Lo stato iniziale per primo, poi gli altri dal più recente.</summary>
    public IReadOnlyList<Backup> List()
    {
        var backups = new List<Backup>();
        var unreadable = new List<string>();
        foreach (var path in data.List(Folder))
        {
            try
            {
                if (StateFile.Read(path, data.Read(path) ?? string.Empty).Backup is { } backup)
                {
                    backups.Add(backup);
                    continue;
                }
            }
            catch (StateFileException)
            {
                // Finisce tra i file illeggibili, qui sotto.
            }

            unreadable.Add(path);
        }

        Unreadable = unreadable;
        return [.. backups.OrderByDescending(backup => backup.Kind == BackupKind.Initial).ThenByDescending(backup => backup.CreatedAt)];
    }

    /// <summary>Crea lo stato iniziale solo se non c'è: non si sovrascrive mai, nemmeno se il file è illeggibile.</summary>
    public void EnsureInitial(SystemSnapshot snapshot)
    {
        if (data.Read(InitialPath) is null)
        {
            data.Write(InitialPath, StateFile.Write(Backup.Capture(InitialPath, BackupKind.Initial, snapshot, time.GetLocalNow())));
        }
    }

    public Backup AddAutomatic(SystemSnapshot snapshot)
    {
        var now = time.GetLocalNow();
        var backup = Backup.Capture(NewPath("auto", now), BackupKind.Automatic, snapshot, now);
        data.Write(backup.Id, StateFile.Write(backup));

        foreach (var old in List().Where(item => item.Kind == BackupKind.Automatic).Skip(MaxAutomatic))
        {
            data.Delete(old.Id);
        }

        return backup;
    }

    public Backup AddImported(Backup backup)
    {
        var imported = backup with { Id = NewPath("import", time.GetLocalNow()), Kind = BackupKind.Imported };
        data.Write(imported.Id, StateFile.Write(imported));
        return imported;
    }

    public void Delete(Backup backup)
    {
        if (backup.Kind == BackupKind.Initial)
        {
            throw new InvalidOperationException("Lo stato iniziale non si elimina.");
        }

        data.Delete(backup.Id);
    }

    public static string Export(Backup backup) => StateFile.Write(backup);

    private string NewPath(string prefix, DateTimeOffset now)
    {
        var name = $"{prefix}-{now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture)}";
        var path = Path.Combine(Folder, name + ".json");
        for (var copy = 2; data.Read(path) is not null; copy++)
        {
            path = Path.Combine(Folder, $"{name}-{copy}.json");
        }

        return path;
    }
}
