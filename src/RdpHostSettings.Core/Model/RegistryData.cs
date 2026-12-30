using System.Globalization;
using Microsoft.Win32;

namespace RdpHostSettings.Core.Model;

/// <summary>Il contenuto di un valore di registro: tipo e dato, confrontabili.</summary>
public sealed class RegistryData : IEquatable<RegistryData>
{
    private RegistryData(RegistryValueKind kind, object value)
    {
        Kind = kind;
        Value = value;
    }

    public RegistryValueKind Kind { get; }

    /// <summary>uint, ulong, string, string[] oppure byte[], secondo <see cref="Kind"/>.</summary>
    public object Value { get; }

    public static RegistryData DWord(uint value) => new(RegistryValueKind.DWord, value);

    public static RegistryData QWord(ulong value) => new(RegistryValueKind.QWord, value);

    public static RegistryData Text(string value, bool expandable = false) =>
        new(expandable ? RegistryValueKind.ExpandString : RegistryValueKind.String, value);

    public static RegistryData MultiText(IEnumerable<string> lines) => new(RegistryValueKind.MultiString, lines.ToArray());

    public static RegistryData Binary(byte[] bytes) => new(RegistryValueKind.Binary, bytes);

    /// <summary>Converte ciò che restituisce <see cref="RegistryKey.GetValue(string)"/>, dove i DWORD sono int con segno.</summary>
    public static RegistryData FromRegistry(object value, RegistryValueKind kind) => (kind, value) switch
    {
        (RegistryValueKind.DWord, int number) => DWord(unchecked((uint)number)),
        (RegistryValueKind.QWord, long number) => QWord(unchecked((ulong)number)),
        (RegistryValueKind.String, string text) => Text(text),
        (RegistryValueKind.ExpandString, string text) => Text(text, expandable: true),
        (RegistryValueKind.MultiString, string[] lines) => MultiText(lines),
        (_, byte[] bytes) => Binary(bytes),
        _ => Text(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty),
    };

    public object ToRegistry() => Kind switch
    {
        RegistryValueKind.DWord => unchecked((int)(uint)Value),
        RegistryValueKind.QWord => unchecked((long)(ulong)Value),
        _ => Value,
    };

    public uint? Number => Kind == RegistryValueKind.DWord ? (uint)Value : null;

    /// <summary>Il nome del tipo come lo scrive regedit.</summary>
    public string TypeName => Kind switch
    {
        RegistryValueKind.DWord => "REG_DWORD",
        RegistryValueKind.QWord => "REG_QWORD",
        RegistryValueKind.String => "REG_SZ",
        RegistryValueKind.ExpandString => "REG_EXPAND_SZ",
        RegistryValueKind.MultiString => "REG_MULTI_SZ",
        _ => "REG_BINARY",
    };

    public bool Equals(RegistryData? other)
    {
        if (other is null || other.Kind != Kind)
        {
            return false;
        }

        return Value switch
        {
            string[] lines => lines.AsSpan().SequenceEqual((string[])other.Value),
            byte[] bytes => bytes.AsSpan().SequenceEqual((byte[])other.Value),
            _ => Value.Equals(other.Value),
        };
    }

    public override bool Equals(object? obj) => Equals(obj as RegistryData);

    public override int GetHashCode() => HashCode.Combine(Kind, Value switch
    {
        string[] lines => lines.Length,
        byte[] bytes => bytes.Length,
        _ => Value.GetHashCode(),
    });

    /// <summary>Il dato come lo mostra regedit, per esempio <c>0x0000003c (60)</c>.</summary>
    public override string ToString() => Value switch
    {
        uint number => string.Create(CultureInfo.InvariantCulture, $"0x{number:x8} ({number})"),
        ulong number => string.Create(CultureInfo.InvariantCulture, $"0x{number:x16} ({number})"),
        string { Length: 0 } => "\"\"",
        string[] lines => string.Join(' ', lines),
        byte[] bytes => string.Join(' ', bytes.Select(b => b.ToString("x2", CultureInfo.InvariantCulture))),
        _ => (string)Value,
    };
}
