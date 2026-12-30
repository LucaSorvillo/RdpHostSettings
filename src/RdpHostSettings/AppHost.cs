using System.Globalization;
using RdpHostSettings.Core.Backend;
using RdpHostSettings.Core.Catalog;
using RdpHostSettings.Core.Localization;
using RdpHostSettings.Core.Policies;
using RdpHostSettings.Core.Settings;
using RdpHostSettings.Core.Simulation;
using RdpHostSettings.Core.Storage;

namespace RdpHostSettings;

/// <summary>Mette insieme i pezzi dell'app per tutta la sua durata: PC vero o simulato, criteri, testi.</summary>
public sealed class AppHost
{
    private readonly StartupOptions _options;
    private readonly string _windowsLanguage;

    private AppHost(StartupOptions options)
    {
        _options = options;

        // Va letta prima che l'app imposti la propria lingua.
        _windowsLanguage = CultureInfo.CurrentUICulture.Name;

        var (backend, data) = CreateBackend(options);
        if (IsSimulation && options.WindowsLanguage is { } language)
        {
            _windowsLanguage = language;
        }

        try
        {
            Policies = PolicyCatalogReader.Read(PolicyCatalogReader.DefaultFolder, _windowsLanguage);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            Policies = PolicyCatalog.Empty;
            PolicyError = error;
        }

        Session = new HostSession(backend, data, SettingsCatalog.Load(), Policies);
        Search = new SettingsSearch(Session.Workspace.Catalog, Policies);
        GpeditPath = GpeditRoot.Read(Policies.Language);
        LoadTexts();
    }

    public static AppHost Current { get; private set; } = null!;

    public HostSession Session { get; }

    public PolicyCatalog Policies { get; }

    /// <summary>Perché non è stato possibile leggere i file ADMX, oppure null.</summary>
    public Exception? PolicyError { get; }

    public SettingsSearch Search { get; }

    /// <summary>I nodi di gpedit sopra quelli dell'ADMX.</summary>
    public IReadOnlyList<string> GpeditPath { get; }

    public Scenario? Scenario { get; private set; }

    public bool IsSimulation => Scenario is not null;

    public string? StartPage => _options.Page;

    public AppTheme Theme => _options.Theme ?? Session.Settings.Theme;

    public Localizer Text { get; private set; } = null!;

    public ValueDescriber Values { get; private set; } = null!;

    public ChangeDescriber Changes { get; private set; } = null!;

    public static void Start(StartupOptions options) => Current = new AppHost(options);

    /// <summary>Carica i testi nella lingua scelta. Le pagine già aperte vanno ricreate.</summary>
    public void LoadTexts()
    {
        Text = new Localizer(Localizer.Resolve(_options.Language ?? Session.Settings.Language, _windowsLanguage));
        Values = new ValueDescriber(Session.Workspace.Catalog, Policies, Text);
        Changes = new ChangeDescriber(Policies, Values, Text);

        // La lingua dei testi che WinUI e le finestre di scelta dei file mettono da soli.
        var language = CultureInfo.CreateSpecificCulture(Text.Language).Name;
        Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = language;
        NativeMethods.SetProcessPreferredUILanguages(NativeMethods.LanguageName, language + "\0", out _);
    }

    private (ISystemBackend Backend, IDataStore Data) CreateBackend(StartupOptions options)
    {
        if (options.Scenario is { } name)
        {
            Scenario = Scenario.Load(name);
            return (new SimulatedBackend(Scenario), new MemoryDataStore());
        }

        try
        {
            return (new WindowsBackend(), DataFolder.Open(Path.GetDirectoryName(Environment.ProcessPath)!));
        }
        catch (UntrustedFolderException error)
        {
            var text = new Localizer(Localizer.Resolve(options.Language, _windowsLanguage));
            throw new StartupException(text.Format("Data_Untrusted", error.Folder), error);
        }
    }
}

/// <summary>L'app non può partire, e il messaggio spiega già all'utente il perché.</summary>
public sealed class StartupException(string message, Exception inner) : Exception(message, inner);
