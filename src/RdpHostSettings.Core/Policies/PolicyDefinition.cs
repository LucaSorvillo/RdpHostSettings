using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Core.Policies;

/// <summary>Un nodo dell'albero di gpedit.</summary>
public sealed record PolicyCategory(string Id, string DisplayName, IReadOnlyList<string> Path)
{
    /// <summary>I nomi dal nodo Host sessione Desktop remoto (escluso) fino a questa categoria.</summary>
    public required IReadOnlyList<string> PathFromHost { get; init; }
}

/// <summary>Un'opzione di un criterio attivato.</summary>
public abstract record PolicyElement(string Id, ValueId ValueId, string Label, bool IsRequired);

public sealed record ChoiceItem(string DisplayName, RegistryData Data);

public sealed record ChoiceElement(string Id, ValueId ValueId, string Label, bool IsRequired, IReadOnlyList<ChoiceItem> Items, ChoiceItem DefaultItem)
    : PolicyElement(Id, ValueId, Label, IsRequired)
{
    public ChoiceItem? Find(RegistryData? data) => Items.FirstOrDefault(item => item.Data.Equals(data));
}

public sealed record NumberElement(string Id, ValueId ValueId, string Label, bool IsRequired, uint Min, uint Max, uint Default, uint Step)
    : PolicyElement(Id, ValueId, Label, IsRequired);

public sealed record TextElement(string Id, ValueId ValueId, string Label, bool IsRequired, int MaxLength, bool IsExpandable, string Default)
    : PolicyElement(Id, ValueId, Label, IsRequired);

public sealed record PolicyListItem(ValueId ValueId, PolicyEntry Entry);

/// <summary>Un criterio di gruppo del computer, come lo descrivono i file ADMX e ADML.</summary>
public sealed class PolicyDefinition
{
    public required string Name { get; init; }

    public required string DisplayName { get; init; }

    public required string Explanation { get; init; }

    public required string SupportedOn { get; init; }

    public required PolicyCategory Category { get; init; }

    /// <summary>Il valore che da solo dice se il criterio è attivato o disattivato. Molti criteri non lo hanno.</summary>
    public required ValueId? Toggle { get; init; }

    public required PolicyEntry EnabledValue { get; init; }

    public required PolicyEntry DisabledValue { get; init; }

    public required IReadOnlyList<PolicyListItem> EnabledList { get; init; }

    public required IReadOnlyList<PolicyListItem> DisabledList { get; init; }

    public required IReadOnlyList<PolicyElement> Elements { get; init; }

    /// <summary>Testi fissi che gpedit mostra tra le opzioni.</summary>
    public required IReadOnlyList<string> Hints { get; init; }

    /// <summary>Falso se il criterio usa una struttura che l'app non sa scrivere: in quel caso si può solo leggere.</summary>
    public required bool CanEdit { get; init; }

    /// <summary>Tutti i valori di registro che il criterio può scrivere, senza doppioni.</summary>
    public required IReadOnlyList<ValueId> Values { get; init; }
}
