using System.Text.Json;
using System.Text.Json.Nodes;
using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Core.Storage;

/// <summary>Un dato di registro in JSON: il tipo con il nome di regedit e il valore leggibile.</summary>
internal static class RegistryDataJson
{
    public static JsonNode ToNode(RegistryData data) => data.Value switch
    {
        uint number => JsonValue.Create(number),
        ulong number => JsonValue.Create(number),
        string[] lines => new JsonArray([.. lines.Select(line => (JsonNode?)JsonValue.Create(line))]),
        byte[] bytes => JsonValue.Create(Convert.ToHexString(bytes)),
        _ => JsonValue.Create((string)data.Value),
    };

    /// <exception cref="FormatException">Il tipo non è gestito o il valore non gli corrisponde.</exception>
    public static RegistryData Read(string? type, JsonNode? value)
    {
        try
        {
            return type switch
            {
                "REG_DWORD" => RegistryData.DWord(Required(value).GetValue<uint>()),
                "REG_QWORD" => RegistryData.QWord(Required(value).GetValue<ulong>()),
                "REG_SZ" => RegistryData.Text(Required(value).GetValue<string>()),
                "REG_EXPAND_SZ" => RegistryData.Text(Required(value).GetValue<string>(), expandable: true),
                "REG_MULTI_SZ" => RegistryData.MultiText(Required(value).AsArray().Select(line => Required(line).GetValue<string>())),
                "REG_BINARY" => RegistryData.Binary(Convert.FromHexString(Required(value).GetValue<string>())),
                _ => throw new FormatException($"Tipo di registro non gestito: {type}."),
            };
        }
        catch (Exception error) when (error is InvalidOperationException or JsonException or OverflowException)
        {
            throw new FormatException($"Il valore non corrisponde al tipo {type}.", error);
        }
    }

    private static JsonNode Required(JsonNode? value) => value ?? throw new FormatException("Manca il valore.");
}
