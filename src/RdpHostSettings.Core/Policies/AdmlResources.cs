using System.Globalization;
using System.Xml.Linq;

namespace RdpHostSettings.Core.Policies;

/// <summary>
/// I testi di un file ADML nella lingua scelta. Le stringhe che mancano si prendono da en-US, come fa gpedit.
/// </summary>
internal sealed class AdmlResources
{
    public const string FallbackLanguage = "en-US";

    private readonly Dictionary<string, string> _strings = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, XElement> _presentations = new(StringComparer.OrdinalIgnoreCase);

    private AdmlResources(string language) => Language = language;

    public string Language { get; }

    public static AdmlResources Load(string folder, string fileName, string language)
    {
        var chosen = PickLanguage(folder, fileName, language);
        var resources = new AdmlResources(chosen);

        // Prima en-US come base, poi la lingua scelta sopra.
        foreach (var name in new[] { FallbackLanguage, chosen }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var path = Path.Combine(folder, name, fileName);
            if (File.Exists(path))
            {
                resources.Add(XDocument.Load(path));
            }
        }

        return resources;
    }

    /// <summary>Risolve un riferimento come <c>$(string.TS_CONNECTIONS)</c>.</summary>
    public string Text(string? reference)
    {
        var id = Id(reference, "$(string.");
        return id is not null && _strings.TryGetValue(id, out var text) ? text : reference ?? string.Empty;
    }

    public XElement? Presentation(string? reference) =>
        Id(reference, "$(presentation.") is { } id ? _presentations.GetValueOrDefault(id) : null;

    private static string PickLanguage(string folder, string fileName, string language)
    {
        bool Exists(string name) => File.Exists(Path.Combine(folder, name, fileName));

        // "it-CH" va bene con "it-IT": per Windows è la stessa lingua dell'interfaccia.
        for (var culture = CultureInfo.GetCultureInfo(language); culture.Name.Length > 0; culture = culture.Parent)
        {
            if (Exists(culture.Name))
            {
                return culture.Name;
            }
        }

        var neutral = language.Split('-')[0] + "-";
        var folders = Directory.Exists(folder)
            ? Directory.GetDirectories(folder).Select(path => Path.GetFileName(path)!).Where(Exists).Order().ToList()
            : [];

        return folders.FirstOrDefault(name => name.StartsWith(neutral, StringComparison.OrdinalIgnoreCase))
            ?? (Exists(FallbackLanguage) ? FallbackLanguage : folders.FirstOrDefault())
            ?? FallbackLanguage;
    }

    private static string? Id(string? reference, string prefix) =>
        reference is not null && reference.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && reference.EndsWith(')')
            ? reference[prefix.Length..^1]
            : null;

    private void Add(XDocument document)
    {
        foreach (var element in document.Descendants())
        {
            var id = (string?)element.Attribute("id");
            if (id is null)
            {
                continue;
            }

            if (element.Name.LocalName == "string")
            {
                _strings[id] = Clean(element.Value);
            }
            else if (element.Name.LocalName == "presentation")
            {
                _presentations[id] = element;
            }
        }
    }

    /// <summary>Toglie i rientri dell'XML e lascia al massimo una riga vuota tra i paragrafi.</summary>
    internal static string Clean(string text)
    {
        var lines = new List<string>();
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n').Select(line => line.Trim()))
        {
            if (line.Length > 0 || (lines.Count > 0 && lines[^1].Length > 0))
            {
                lines.Add(line);
            }
        }

        return string.Join('\n', lines).Trim();
    }
}
