namespace RdpHostSettings.Core.Model;

/// <summary>Una voce dei Criteri di gruppo: un valore da scrivere oppure, senza dato, un valore da eliminare (**del. in Registry.pol).</summary>
public sealed record PolicyEntry(RegistryData? Data)
{
    public static PolicyEntry Delete { get; } = new((RegistryData?)null);

    public bool IsDelete => Data is null;
}

/// <summary>
/// Le due facce di un valore: quello attivo in HKLM e quello scritto nei Criteri di gruppo locali.
/// Se la seconda manca mentre la prima c'è, il valore è "Solo registro".
/// </summary>
public sealed record ValueState(RegistryData? Effective, PolicyEntry? Local)
{
    public static ValueState Absent { get; } = new(null, null);

    /// <summary>Lo stato che si ottiene scrivendo la voce nei Criteri di gruppo locali.</summary>
    public static ValueState FromPolicy(PolicyEntry entry) => new(entry.Data, entry);

    public static ValueState RegistryOnly(RegistryData? data) => new(data, null);
}
