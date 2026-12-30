using System.Diagnostics;
using System.Reflection;
using CommunityToolkit.Mvvm.Input;
using RdpHostSettings.Core.Localization;
using RdpHostSettings.Core.Storage;

namespace RdpHostSettings.ViewModels;

public sealed record Library(string Name, string License);

public sealed partial class AboutViewModel(AppHost host, IShell shell) : PageViewModel(host, shell)
{
    private static readonly string?[] LanguageValues = [null, Localizer.Italian, Localizer.English];

    public string Version => Text.Format("About_Version", Assembly.GetExecutingAssembly().GetName().Version?.ToString(3));

    // I nomi delle lingue si scrivono nella lingua stessa, così si ritrovano sempre.
    public IReadOnlyList<string> Languages => [Text["About_FollowWindows"], "Italiano", "English"];

    public IReadOnlyList<string> Themes => [Text["About_FollowWindows"], Text["About_ThemeLight"], Text["About_ThemeDark"]];

    public int LanguageIndex
    {
        get => Math.Max(0, Array.IndexOf(LanguageValues, Session.Settings.Language));
        set
        {
            if (value >= 0 && value != LanguageIndex && Save(Session.Settings with { Language = LanguageValues[value] }))
            {
                Shell.ReloadTexts();
            }
        }
    }

    public int ThemeIndex
    {
        get => (int)Session.Settings.Theme;
        set
        {
            if (value >= 0 && value != ThemeIndex && Save(Session.Settings with { Theme = (AppTheme)value }))
            {
                Shell.ApplyTheme();
            }
        }
    }

    public string DataFolder => Session.Data.Location ?? Text["About_DataInMemory"];

    public bool HasDataFolder => Session.Data.Location is not null;

    public string BetterRdpDescription
    {
        get
        {
            var source = Workspace.Catalog.Source;
            return Text.Format("About_BetterRdpDescription", source.Author, source.Commit, source.License) + "\n" + source.Url;
        }
    }

    public string BetterRdpUrl => Workspace.Catalog.Source.Url;

    public IReadOnlyList<Library> Libraries { get; } =
    [
        new(".NET 10", "MIT, Microsoft"),
        new("Windows App SDK e WinUI 3", "Microsoft Software License Terms; WinUI: MIT"),
        new("CommunityToolkit.WinUI.Controls.SettingsControls", "MIT, .NET Foundation"),
        new("CommunityToolkit.Mvvm", "MIT, .NET Foundation"),
    ];

    protected override void Refresh() => OnPropertyChanged(string.Empty);

    /// <summary>Esplora file si apre dalla sessione dell'utente, senza i permessi di amministratore dell'app.</summary>
    [RelayCommand]
    private void OpenFolder()
    {
        if (Session.Data.Location is { } folder)
        {
            Directory.CreateDirectory(folder);

            // Percorso completo: un explorer.exe messo accanto all'app non deve partire al suo posto.
            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            Process.Start(new ProcessStartInfo(explorer) { ArgumentList = { folder } })?.Dispose();
        }
    }

    [RelayCommand]
    private async Task ShowLicensesAsync()
    {
        using var stream = typeof(AboutViewModel).Assembly.GetManifestResourceStream("THIRD-PARTY-NOTICES.txt")!;
        using var reader = new StreamReader(stream);
        await Shell.ShowTextAsync(Text["About_Licenses"], reader.ReadToEnd());
    }

    private bool Save(AppSettings settings)
    {
        try
        {
            Session.SaveSettings(settings);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _ = Shell.ShowMessageAsync(Text["About_Title"], Text.Format("Common_Error", error.Message));
            return false;
        }
    }
}
