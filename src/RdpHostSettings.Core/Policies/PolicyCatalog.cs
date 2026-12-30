using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Core.Policies;

/// <summary>I criteri del computer sotto il nodo Host sessione Desktop remoto.</summary>
public sealed class PolicyCatalog
{
    private readonly Dictionary<string, PolicyDefinition> _byName;
    private readonly ILookup<ValueId, PolicyDefinition> _byValue;

    public PolicyCatalog(IReadOnlyList<PolicyDefinition> policies, string language)
    {
        Policies = policies;
        Language = language;
        _byName = policies.ToDictionary(policy => policy.Name, StringComparer.OrdinalIgnoreCase);
        _byValue = policies
            .SelectMany(policy => policy.Values.Select(id => (Id: id, Policy: policy)))
            .ToLookup(pair => pair.Id, pair => pair.Policy);
    }

    public static PolicyCatalog Empty { get; } = new([], string.Empty);

    public IReadOnlyList<PolicyDefinition> Policies { get; }

    /// <summary>La lingua del file ADML usato, per esempio "it-IT".</summary>
    public string Language { get; }

    public PolicyDefinition? Find(string name) => _byName.GetValueOrDefault(name);

    /// <summary>I criteri che scrivono un valore: di solito uno, ma fEnableVirtualizedGraphics ne ha due.</summary>
    public IReadOnlyList<PolicyDefinition> FindByValue(ValueId id) => [.. _byValue[id]];

    public bool IsDefined(ValueId id) => _byValue.Contains(id);
}
