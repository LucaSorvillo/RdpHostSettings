using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RdpHostSettings.Core.Policies;

namespace RdpHostSettings.ViewModels;

/// <summary>Il titolo di un nodo dell'albero di gpedit.</summary>
public sealed record PolicyGroupHeader(string Title, string Count);

public sealed partial class PoliciesViewModel : PageViewModel
{
    private readonly IReadOnlyList<PolicyViewModel> _policies;
    private readonly HashSet<PolicyViewModel> _recommended;

    public PoliciesViewModel(AppHost host, IShell shell)
        : base(host, shell)
    {
        // Come in gpedit: i nodi in ordine alfabetico, i criteri di ogni nodo nell'ordine del file ADMX.
        _policies =
        [
            .. Host.Policies.Policies
                .OrderBy(policy => string.Join('\\', policy.Category.PathFromHost), StringComparer.CurrentCultureIgnoreCase)
                .Select(policy => new PolicyViewModel(policy, Host, CanEdit)),
        ];
        _recommended =
        [
            .. _policies.Where(item => Workspace.Catalog.RecommendedPolicies.Contains(item.Policy.Name, StringComparer.OrdinalIgnoreCase)
                || item.Policy.Values.Any(id => Workspace.Catalog.Find(id) is not null)),
        ];
        HostNode = Host.Policies.Policies.FirstOrDefault()?.Category is { } category
            ? category.Path[category.Path.Count - category.PathFromHost.Count - 1]
            : string.Empty;
        ShowItems();
    }

    /// <summary>Il nome del nodo "Host sessione Desktop remoto" nella lingua di Windows.</summary>
    public string HostNode { get; }

    public string ShowAllDescription => Text.Format("Policies_ShowAllDescription", HostNode);

    public bool IsMissing => _policies.Count == 0;

    public string MissingMessage => Text.Format("Policies_MissingMessage", Host.PolicyError?.Message);

    /// <summary>Titoli (<see cref="PolicyGroupHeader"/>) e criteri (<see cref="PolicyViewModel"/>) in un solo elenco.</summary>
    public ObservableCollection<object> Items { get; } = [];

    [ObservableProperty]
    public partial bool ShowAll { get; set; }

    /// <summary>Apre un criterio trovato con la ricerca e restituisce la sua posizione nell'elenco.</summary>
    public int Reveal(PolicyDefinition policy)
    {
        var item = _policies.First(candidate => candidate.Policy == policy);
        if (!_recommended.Contains(item))
        {
            ShowAll = true;
        }

        item.IsExpanded = true;
        return Items.IndexOf(item);
    }

    protected override void Refresh()
    {
        foreach (var policy in _policies)
        {
            policy.Refresh();
        }
    }

    partial void OnShowAllChanged(bool value) => ShowItems();

    private void ShowItems()
    {
        Items.Clear();
        foreach (var group in _policies.Where(policy => ShowAll || _recommended.Contains(policy)).GroupBy(policy => policy.Policy.Category.Id))
        {
            var path = group.First().Policy.Category.PathFromHost;
            Items.Add(new PolicyGroupHeader(path.Count == 0 ? HostNode : string.Join(" \u203A ", path), Text.Count("Policies_Count", group.Count())));
            foreach (var policy in group)
            {
                Items.Add(policy);
            }
        }
    }
}
