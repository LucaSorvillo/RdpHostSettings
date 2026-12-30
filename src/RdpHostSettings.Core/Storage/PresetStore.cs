using RdpHostSettings.Core.Catalog;
using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Core.Storage;

/// <summary>Le combinazioni salvate dall'utente.</summary>
public sealed class PresetStore(IDataStore data, SettingsCatalog catalog)
{
    /// <summary>Il nome che l'app dà a una combinazione che non corrisponde a nessun preset.</summary>
    public const string CustomName = "Custom";

    public const int MaxNameLength = 60;

    private const string Folder = "presets";

    public IReadOnlyList<Preset> List()
    {
        var presets = new List<Preset>();
        foreach (var path in data.List(Folder))
        {
            try
            {
                // Anche qui passano solo i valori del catalogo: il file sta in una cartella modificabile.
                if (StateFile.Import(path, data.Read(path) ?? string.Empty, catalog).Preset is { } preset)
                {
                    presets.Add(preset);
                }
            }
            catch (StateFileException)
            {
                // Un file rovinato non deve impedire di usare gli altri.
            }
        }

        return [.. presets.OrderBy(preset => preset.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Un nome va bene se non è vuoto e non è già di un altro preset.</summary>
    public bool IsNameAvailable(string name, Preset? except = null)
    {
        var text = name.Trim();
        return text.Length is > 0 and <= MaxNameLength
            && !catalog.Presets.Select(preset => preset.Name).Append(CustomName)
                .Concat(List().Where(preset => preset.Id != except?.Id).Select(preset => preset.Name))
                .Contains(text, StringComparer.CurrentCultureIgnoreCase);
    }

    public Preset Save(string name, IReadOnlyDictionary<ValueId, PresetValue> values)
    {
        var path = Path.Combine(Folder, Guid.NewGuid().ToString("N") + ".json");
        return Write(new Preset(path, name.Trim(), IsBuiltIn: false, LocalizedText.Empty, values));
    }

    public Preset Rename(Preset preset, string name) => Write(preset with { Name = name.Trim() });

    public void Delete(Preset preset) => data.Delete(preset.Id);

    public static string Export(Preset preset) => StateFile.Write(preset);

    private Preset Write(Preset preset)
    {
        if (preset.IsBuiltIn || !IsNameAvailable(preset.Name, preset))
        {
            throw new InvalidOperationException("Nome non disponibile.");
        }

        data.Write(preset.Id, StateFile.Write(preset));
        return preset;
    }
}
