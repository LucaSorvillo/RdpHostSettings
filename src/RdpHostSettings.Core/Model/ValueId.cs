namespace RdpHostSettings.Core.Model;

/// <summary>Un valore di registro sotto HKLM. Come nel registro, maiuscole e minuscole non contano.</summary>
public readonly struct ValueId : IEquatable<ValueId>
{
    public ValueId(string key, string name)
    {
        Key = RegistryPath.Normalize(key);
        Name = name;
    }

    public string Key { get; }

    public string Name { get; }

    public bool Equals(ValueId other) =>
        string.Equals(Key, other.Key, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Name, other.Name, StringComparison.OrdinalIgnoreCase);

    public override bool Equals(object? obj) => obj is ValueId other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(
        StringComparer.OrdinalIgnoreCase.GetHashCode(Key ?? string.Empty),
        StringComparer.OrdinalIgnoreCase.GetHashCode(Name ?? string.Empty));

    public static bool operator ==(ValueId left, ValueId right) => left.Equals(right);

    public static bool operator !=(ValueId left, ValueId right) => !left.Equals(right);

    public override string ToString() => RegistryPath.Display(Key) + "\\" + Name;
}
