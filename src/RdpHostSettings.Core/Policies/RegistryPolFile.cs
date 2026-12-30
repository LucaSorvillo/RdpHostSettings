using System.Text;
using Microsoft.Win32;
using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Core.Policies;

/// <summary>
/// Legge Registry.pol (formato MS-GPREG), dove Windows conserva i Criteri di gruppo locali.
/// L'app non lo scrive mai a mano: per quello usa IGroupPolicyObject.
/// </summary>
public static class RegistryPolFile
{
    public const string DeletePrefix = "**del.";

    private const uint Signature = 0x67655250; // "PReg"
    private const uint Version = 1;

    public static Dictionary<ValueId, PolicyEntry> Read(byte[] content)
    {
        var entries = new Dictionary<ValueId, PolicyEntry>();
        if (content.Length == 0)
        {
            return entries;
        }

        using var reader = new BinaryReader(new MemoryStream(content), Encoding.Unicode);
        if (content.Length < 8 || reader.ReadUInt32() != Signature || reader.ReadUInt32() != Version)
        {
            throw new InvalidDataException("Registry.pol non ha il formato atteso.");
        }

        try
        {
            while (reader.BaseStream.Position < reader.BaseStream.Length)
            {
                Expect(reader, '[');
                var key = ReadText(reader);
                Expect(reader, ';');
                var name = ReadText(reader);
                Expect(reader, ';');
                var kind = (RegistryValueKind)reader.ReadInt32();
                Expect(reader, ';');
                var size = reader.ReadInt32();
                Expect(reader, ';');
                var data = reader.ReadBytes(size);
                Expect(reader, ']');

                if (name.StartsWith(DeletePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    entries[new ValueId(key, name[DeletePrefix.Length..])] = PolicyEntry.Delete;
                }
                else if (name.Length > 0 && !name.StartsWith("**", StringComparison.Ordinal))
                {
                    entries[new ValueId(key, name)] = new PolicyEntry(Decode(kind, data));
                }
            }
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Registry.pol è troncato.", error);
        }

        return entries;
    }

    private static void Expect(BinaryReader reader, char expected)
    {
        if (reader.ReadUInt16() != expected)
        {
            throw new InvalidDataException($"Registry.pol: atteso '{expected}'.");
        }
    }

    private static string ReadText(BinaryReader reader)
    {
        var text = new StringBuilder();
        for (var unit = reader.ReadUInt16(); unit != 0; unit = reader.ReadUInt16())
        {
            text.Append((char)unit);
        }

        return text.ToString();
    }

    private static RegistryData Decode(RegistryValueKind kind, byte[] data) => kind switch
    {
        RegistryValueKind.DWord when data.Length == 4 => RegistryData.DWord(BitConverter.ToUInt32(data)),
        RegistryValueKind.QWord when data.Length == 8 => RegistryData.QWord(BitConverter.ToUInt64(data)),
        RegistryValueKind.String => RegistryData.Text(Text(data)),
        RegistryValueKind.ExpandString => RegistryData.Text(Text(data), expandable: true),
        RegistryValueKind.MultiString => RegistryData.MultiText(Text(data).Split('\0', StringSplitOptions.RemoveEmptyEntries)),
        _ => RegistryData.Binary(data),
    };

    private static string Text(byte[] data) => Encoding.Unicode.GetString(data).TrimEnd('\0');
}
