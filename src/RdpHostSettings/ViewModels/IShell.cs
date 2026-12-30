using RdpHostSettings.Core.Settings;

namespace RdpHostSettings.ViewModels;

/// <summary>Quello che i view model chiedono alla finestra: finestre di dialogo, file e cambio pagina.</summary>
public interface IShell
{
    void Navigate(PageKey page);

    Task ShowMessageAsync(string title, string message);

    /// <summary>Mostra un testo lungo, da scorrere e copiare.</summary>
    Task ShowTextAsync(string title, string text);

    Task<bool> ConfirmAsync(string title, string message, string accept);

    Task<string?> AskNameAsync(string title, string initial, string accept, Func<string, bool> isAvailable);

    /// <summary>Mostra le modifiche in sospeso. Vero se l'utente sceglie Applica.</summary>
    Task<bool> ReviewAsync(string title, IReadOnlyList<ChangeRow> rows, bool canApply);

    Task ShowReportAsync(ApplyReport report, IReadOnlyList<ChangeRow> rows);

    Task<T> RunWithProgressAsync<T>(string title, string detail, Func<Task<T>> work);

    /// <summary>Il percorso di un file JSON da leggere, oppure null se l'utente rinuncia.</summary>
    Task<string?> PickFileToOpenAsync();

    Task<string?> PickFileToSaveAsync(string suggestedName);

    /// <summary>Applica il tema scelto.</summary>
    void ApplyTheme();

    /// <summary>Ricrea l'interfaccia nella lingua scelta.</summary>
    void ReloadTexts();
}

public enum PageKey
{
    General,
    Presets,
    Policies,
    Registry,
    Backup,
    About,
}
