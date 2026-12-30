namespace RdpHostSettings.Core.Model;

/// <summary>Un testo dell'app nelle due lingue dell'interfaccia.</summary>
public sealed record LocalizedText(string It, string En)
{
    public static LocalizedText Empty { get; } = new(string.Empty, string.Empty);

    public string For(string language) => language.StartsWith("it", StringComparison.OrdinalIgnoreCase) ? It : En;
}
