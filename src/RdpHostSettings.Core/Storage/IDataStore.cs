using System.Text;

namespace RdpHostSettings.Core.Storage;

/// <summary>I file dell'app: backup, preset personali e impostazioni.</summary>
public interface IDataStore
{
    /// <summary>La cartella da mostrare nella pagina Informazioni, oppure null se i dati sono in memoria.</summary>
    string? Location { get; }

    /// <summary>I percorsi relativi dei file JSON in una sottocartella.</summary>
    IReadOnlyList<string> List(string folder);

    string? Read(string path);

    void Write(string path, string content);

    void Delete(string path);
}

public sealed class FileDataStore(string root) : IDataStore
{
    public string Location => root;

    public IReadOnlyList<string> List(string folder)
    {
        var path = Path.Combine(root, folder);
        return Directory.Exists(path)
            ? [.. Directory.EnumerateFiles(path, "*.json").Select(file => Path.Combine(folder, Path.GetFileName(file))).Order(StringComparer.OrdinalIgnoreCase)]
            : [];
    }

    public string? Read(string path)
    {
        var file = Path.Combine(root, path);
        return File.Exists(file) ? File.ReadAllText(file) : null;
    }

    public void Write(string path, string content)
    {
        var file = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);

        // Un backup deve essere davvero sul disco prima che l'app tocchi il sistema, e mai scritto a metà.
        var temporary = file + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write))
        {
            stream.Write(Encoding.UTF8.GetBytes(content));
            stream.Flush(flushToDisk: true);
        }

        File.Move(temporary, file, overwrite: true);
    }

    public void Delete(string path) => File.Delete(Path.Combine(root, path));
}

/// <summary>Per la simulazione e i test: i dati spariscono alla chiusura.</summary>
public sealed class MemoryDataStore : IDataStore
{
    private readonly SortedDictionary<string, string> _files = new(StringComparer.OrdinalIgnoreCase);

    public string? Location => null;

    public IReadOnlyList<string> List(string folder) =>
        [.. _files.Keys.Where(path => path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))];

    public string? Read(string path) => _files.GetValueOrDefault(path);

    public void Write(string path, string content) => _files[path] = content;

    public void Delete(string path) => _files.Remove(path);
}
