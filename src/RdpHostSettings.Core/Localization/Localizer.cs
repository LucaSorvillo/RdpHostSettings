using System.Globalization;
using System.Text.Json;

namespace RdpHostSettings.Core.Localization;

/// <summary>I testi dell'app in italiano o in inglese. I testi dei criteri non passano da qui: sono quelli di Windows.</summary>
public sealed class Localizer
{
    public const string Italian = "it";
    public const string English = "en";

    private readonly Dictionary<string, string> _strings;

    public Localizer(string language)
    {
        Language = language == Italian ? Italian : English;
        _strings = LoadStrings(Language);
    }

    public string Language { get; }

    /// <summary>Un testo che manca si vede con la sua chiave: i test controllano che non succeda.</summary>
    public string this[string key] => _strings.GetValueOrDefault(key, key);

    public string Format(string key, params object?[] arguments) => string.Format(CultureInfo.CurrentCulture, this[key], arguments);

    /// <summary>Sceglie tra <c>key_One</c> e <c>key_Many</c>.</summary>
    public string Count(string key, int count) => Format(count == 1 ? key + "_One" : key + "_Many", count);

    /// <summary>La lingua scelta dall'utente oppure quella di Windows; per le lingue senza traduzione, l'inglese.</summary>
    public static string Resolve(string? chosen, string windowsLanguage) => chosen is Italian or English
        ? chosen
        : windowsLanguage.StartsWith(Italian, StringComparison.OrdinalIgnoreCase) ? Italian : English;

    internal static Dictionary<string, string> LoadStrings(string language) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(EmbeddedFiles.ReadText($"strings.{language}.json"))!;
}
