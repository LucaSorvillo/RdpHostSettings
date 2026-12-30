using System.Globalization;
using System.Xml.Linq;
using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Core.Policies;

/// <summary>Costruisce l'elenco dei criteri dai file ADMX e ADML di Windows. Nessun nome è scritto nell'app.</summary>
public static class PolicyCatalogReader
{
    public const string HostCategory = "TS_TERMINAL_SERVER";

    private const string WindowsPrefix = "windows";

    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows), "PolicyDefinitions");

    /// <param name="folder">La cartella con TerminalServer.admx, Windows.admx e le sottocartelle delle lingue.</param>
    /// <param name="language">La lingua dell'interfaccia di Windows, per esempio "it-IT".</param>
    public static PolicyCatalog Read(string folder, string language)
    {
        var terminalServer = AdmxFile.Load(folder, "TerminalServer", language);
        var windows = AdmxFile.Load(folder, "Windows", language);

        // Il prefisso con cui TerminalServer.admx cita Windows.admx è dichiarato nel file stesso.
        var windowsPrefix = terminalServer.PrefixOf("Microsoft.Policies.Windows") ?? WindowsPrefix;
        var ownPrefix = terminalServer.TargetPrefix;

        (AdmxFile File, string Name) Follow(string reference)
        {
            var parts = reference.Split(':', 2);
            return parts.Length == 2 && parts[0] == windowsPrefix ? (windows, parts[1])
                : (terminalServer, parts.Length == 2 && parts[0] == ownPrefix ? parts[1] : reference);
        }

        var categories = new Dictionary<string, PolicyCategory?>(StringComparer.Ordinal);

        PolicyCategory? Category(string name)
        {
            if (categories.TryGetValue(name, out var known))
            {
                return known;
            }

            // Si sale fino alla radice raccogliendo i nomi; la categoria interessa solo se passa dal nodo dell'host.
            var path = new List<string>();
            var fromHost = new List<string>();
            var isUnderHost = false;
            var (file, current) = (terminalServer, name);
            while (file.Categories.TryGetValue(current, out var element))
            {
                var text = file.Resources.Text((string?)element.Attribute("displayName"));
                path.Insert(0, text);
                if (current == HostCategory && file == terminalServer)
                {
                    isUnderHost = true;
                }
                else if (!isUnderHost)
                {
                    fromHost.Insert(0, text);
                }

                if ((string?)element.Child("parentCategory")?.Attribute("ref") is not { } parent)
                {
                    break;
                }

                (file, current) = Follow(parent);
            }

            return categories[name] = isUnderHost
                ? new PolicyCategory(name, path[^1], path) { PathFromHost = fromHost }
                : null;
        }

        string Supported(XElement policy)
        {
            if ((string?)policy.Child("supportedOn")?.Attribute("ref") is not { } reference)
            {
                return string.Empty;
            }

            var (file, name) = Follow(reference);
            return file.Supported.TryGetValue(name, out var text) ? file.Resources.Text(text) : string.Empty;
        }

        var policies = new List<PolicyDefinition>();
        foreach (var policy in terminalServer.Policies)
        {
            var reference = (string?)policy.Child("parentCategory")?.Attribute("ref") ?? string.Empty;
            var isForComputer = (string?)policy.Attribute("class") is "Machine" or "Both";
            if (isForComputer && Category(Follow(reference).Name) is { } category)
            {
                policies.Add(ReadPolicy(policy, category, Supported(policy), terminalServer.Resources));
            }
        }

        return new PolicyCatalog(policies, terminalServer.Resources.Language);
    }

    private static PolicyDefinition ReadPolicy(XElement policy, PolicyCategory category, string supportedOn, AdmlResources resources)
    {
        var key = (string)policy.Attribute("key")!;
        var toggle = (string?)policy.Attribute("valueName") is { Length: > 0 } name ? new ValueId(key, name) : (ValueId?)null;
        var canEdit = true;

        PolicyEntry Value(XElement? container, PolicyEntry fallback)
        {
            if (container is null)
            {
                return fallback;
            }

            if (ReadEntry(container) is { } entry)
            {
                return entry;
            }

            canEdit = false;
            return fallback;
        }

        List<PolicyListItem> List(string listName)
        {
            var items = new List<PolicyListItem>();
            if (policy.Child(listName) is { } list)
            {
                var defaultKey = (string?)list.Attribute("defaultKey") ?? key;
                foreach (var item in list.Children("item"))
                {
                    var id = new ValueId((string?)item.Attribute("key") ?? defaultKey, (string)item.Attribute("valueName")!);
                    items.Add(new PolicyListItem(id, Value(item.Child("value"), PolicyEntry.Delete)));
                }
            }

            return items;
        }

        var presentation = resources.Presentation((string?)policy.Attribute("presentation"));
        var elements = new List<PolicyElement>();
        foreach (var element in policy.Child("elements")?.Elements() ?? [])
        {
            if (ReadElement(element, key, presentation, resources) is { } read)
            {
                elements.Add(read);
            }
            else
            {
                canEdit = false;
            }
        }

        var enabledList = List("enabledList");
        var disabledList = List("disabledList");

        // Senza enabledValue e disabledValue valgono le regole di Windows: 1 per attivare, valore eliminato per disattivare.
        var enabledValue = Value(policy.Child("enabledValue"), new PolicyEntry(RegistryData.DWord(1)));
        var disabledValue = Value(policy.Child("disabledValue"), PolicyEntry.Delete);

        return new PolicyDefinition
        {
            Name = (string)policy.Attribute("name")!,
            DisplayName = resources.Text((string?)policy.Attribute("displayName")),
            Explanation = resources.Text((string?)policy.Attribute("explainText")),
            SupportedOn = supportedOn,
            Category = category,
            Toggle = toggle,
            EnabledValue = enabledValue,
            DisabledValue = disabledValue,
            EnabledList = enabledList,
            DisabledList = disabledList,
            Elements = elements,
            Hints = [.. presentation?.Children("text").Select(text => AdmlResources.Clean(text.Value)) ?? []],
            CanEdit = canEdit,
            Values =
            [
                .. new[] { toggle }.OfType<ValueId>()
                    .Concat(elements.Select(element => element.ValueId))
                    .Concat(enabledList.Select(item => item.ValueId))
                    .Concat(disabledList.Select(item => item.ValueId))
                    .Distinct(),
            ],
        };
    }

    private static PolicyElement? ReadElement(XElement element, string policyKey, XElement? presentation, AdmlResources resources)
    {
        var id = (string)element.Attribute("id")!;
        var valueId = new ValueId((string?)element.Attribute("key") ?? policyKey, (string?)element.Attribute("valueName") ?? string.Empty);
        var isRequired = Flag(element, "required");
        var control = presentation?.Elements().FirstOrDefault(item => (string?)item.Attribute("refId") == id);
        var label = AdmlResources.Clean(control?.Child("label")?.Value ?? control?.Value ?? string.Empty).TrimEnd(':');

        switch (element.Name.LocalName)
        {
            case "enum":
                var items = new List<ChoiceItem>();
                foreach (var item in element.Children("item"))
                {
                    // Elenchi di valori collegati e opzioni che eliminano il valore non servono per Desktop remoto.
                    if (item.Child("valueList") is not null || ReadEntry(item.Child("value"))?.Data is not { } data)
                    {
                        return null;
                    }

                    items.Add(new ChoiceItem(resources.Text((string?)item.Attribute("displayName")), data));
                }

                if (items.Count == 0)
                {
                    return null;
                }

                var defaultIndex = (int)Math.Min(Number(control, "defaultItem", 0), (uint)items.Count - 1);
                var defaultItem = items[defaultIndex];
                if (!Flag(control, "noSort"))
                {
                    items = [.. items.OrderBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
                }

                return new ChoiceElement(id, valueId, label, isRequired, items, defaultItem);

            case "decimal" when !Flag(element, "storeAsText"):
                var min = Number(element, "minValue", 0);
                var max = Number(element, "maxValue", 9999);
                var initial = Math.Clamp(Number(control, "defaultValue", min), min, max);
                return new NumberElement(id, valueId, label, isRequired, min, max, initial, Number(control, "spinStep", 1));

            case "text":
                var text = control?.Child("defaultValue")?.Value ?? string.Empty;
                return new TextElement(id, valueId, label, isRequired, (int)Number(element, "maxLength", 1023), Flag(element, "expandable"), text);

            default:
                return null;
        }
    }

    private static PolicyEntry? ReadEntry(XElement? container) => container?.Elements().FirstOrDefault() switch
    {
        { Name.LocalName: "decimal" } value => new PolicyEntry(RegistryData.DWord(Number(value, "value", 0))),
        { Name.LocalName: "string" } value => new PolicyEntry(RegistryData.Text(value.Value)),
        { Name.LocalName: "delete" } => PolicyEntry.Delete,
        _ => null,
    };

    private static bool Flag(XElement? element, string name) => (string?)element?.Attribute(name) is "true" or "1";

    private static uint Number(XElement? element, string name, uint fallback) =>
        uint.TryParse((string?)element?.Attribute(name), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : fallback;

    /// <summary>Un file ADMX con i suoi testi. I nomi XML si confrontano senza spazio dei nomi, che cambia tra le versioni.</summary>
    private sealed class AdmxFile
    {
        private readonly XElement _root;

        private AdmxFile(XElement root, AdmlResources resources)
        {
            _root = root;
            Resources = resources;
            Categories = Named(root.Child("categories")?.Children("category")).ToDictionary(pair => pair.Name, pair => pair.Element);
            Supported = Named(root.Child("supportedOn")?.Child("definitions")?.Children("definition"))
                .ToDictionary(pair => pair.Name, pair => (string?)pair.Element.Attribute("displayName") ?? string.Empty);
            Policies = [.. root.Child("policies")?.Children("policy") ?? []];
        }

        public AdmlResources Resources { get; }

        public Dictionary<string, XElement> Categories { get; }

        public Dictionary<string, string> Supported { get; }

        public IReadOnlyList<XElement> Policies { get; }

        public string? TargetPrefix => (string?)_root.Child("policyNamespaces")?.Child("target")?.Attribute("prefix");

        public string? PrefixOf(string policyNamespace) => (string?)_root.Child("policyNamespaces")?.Children("using")
            .FirstOrDefault(item => (string?)item.Attribute("namespace") == policyNamespace)?.Attribute("prefix");

        public static AdmxFile Load(string folder, string name, string language) => new(
            XDocument.Load(Path.Combine(folder, name + ".admx")).Root!,
            AdmlResources.Load(folder, name + ".adml", language));

        private static IEnumerable<(string Name, XElement Element)> Named(IEnumerable<XElement>? elements) =>
            (elements ?? []).Select(element => ((string)element.Attribute("name")!, element));
    }
}

internal static class XmlExtensions
{
    public static XElement? Child(this XElement element, string name) =>
        element.Elements().FirstOrDefault(child => child.Name.LocalName == name);

    public static IEnumerable<XElement> Children(this XElement element, string name) =>
        element.Elements().Where(child => child.Name.LocalName == name);
}
