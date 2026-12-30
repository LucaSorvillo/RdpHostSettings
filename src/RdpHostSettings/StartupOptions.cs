using RdpHostSettings.Core.Simulation;
using RdpHostSettings.Core.Storage;

namespace RdpHostSettings;

/// <summary>Le opzioni da riga di comando. Servono alla simulazione e a preparare le immagini della documentazione.</summary>
public sealed record StartupOptions
{
    /// <summary>Lo scenario o il file JSON da simulare, oppure null per lavorare sul PC vero.</summary>
    public string? Scenario { get; init; }

    /// <summary>Con la simulazione, la lingua di Windows da fingere.</summary>
    public string? WindowsLanguage { get; init; }

    /// <summary>Valgono solo per questo avvio e non cambiano le preferenze salvate.</summary>
    public string? Language { get; init; }

    public AppTheme? Theme { get; init; }

    public string? Page { get; init; }

    /// <summary>Legge opzioni del tipo <c>--nome</c> e <c>--nome=valore</c>.</summary>
    public static StartupOptions Parse(IEnumerable<string> arguments)
    {
        var options = new StartupOptions();
        foreach (var argument in arguments)
        {
            var parts = argument.Split('=', 2);
            var value = parts.Length == 2 ? parts[1] : null;
            options = parts[0].ToLowerInvariant() switch
            {
                "--simulate" => options with { Scenario = value ?? Core.Simulation.Scenario.DefaultName },
                "--windows-language" => options with { WindowsLanguage = value },
                "--language" => options with { Language = value },
                "--theme" => options with { Theme = Enum.TryParse<AppTheme>(value, ignoreCase: true, out var theme) ? theme : null },
                "--page" => options with { Page = value },
                _ => options,
            };
        }

        return options;
    }
}
