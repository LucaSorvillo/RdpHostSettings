using System.Globalization;
using RdpHostSettings.Core.Catalog;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;

namespace RdpHostSettings.Core.Settings;

/// <summary>Un risultato della ricerca: un criterio oppure un valore che sta solo nel registro.</summary>
public sealed record SearchResult(string Title, string Detail, PolicyDefinition? Policy, ValueId? Value);

/// <summary>Cerca per nome del criterio o del valore di registro. Accenti e maiuscole non contano.</summary>
public sealed class SettingsSearch(SettingsCatalog catalog, PolicyCatalog policies)
{
    private readonly IReadOnlyList<SearchResult> _items =
    [
        .. policies.Policies.Select(policy => new SearchResult(
            policy.DisplayName, string.Join(", ", policy.Values.Select(id => id.Name)), policy, null)),
        .. catalog.Settings.Where(setting => setting.Kind == SettingKind.Registry).Select(setting => new SearchResult(
            setting.Id.Name, RegistryPath.Display(setting.Id.Key), null, setting.Id)),
    ];

    public IReadOnlyList<SearchResult> Find(string query, int limit = 12)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return words.Length == 0
            ? []
            : [.. _items
                .Where(item => words.All(word => Contains(item.Title, word) || Contains(item.Detail, word)))
                .OrderByDescending(item => words.All(word => Contains(item.Title, word)))
                .Take(limit)];
    }

    private static bool Contains(string text, string word) => CultureInfo.InvariantCulture.CompareInfo.IndexOf(
        text, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
}
