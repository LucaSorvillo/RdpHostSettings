using Microsoft.UI.Xaml;

namespace RdpHostSettings;

public partial class App : Application
{
    private const string Name = "RDP Host Settings";

    // L'installer cerca questo nome, in tutte le sessioni, per non aggiornare o rimuovere l'app mentre è aperta.
    private const string RunningMutex = @"Global\RdpHostSettings";

    private Mutex? _running;
    private MainWindow? _window;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => ShowFatalError(e.Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            _running = CreateRunningMutex();
            AppHost.Start(StartupOptions.Parse(Environment.GetCommandLineArgs().Skip(1)));
            _window = new MainWindow();

            // Si esce prima che WinUI smonti l'interfaccia: se .NET libera i suoi oggetti quando WinUI ha già finito,
            // il processo va in errore. Alla chiusura non resta niente da salvare.
            _window.Closed += (_, _) => Environment.Exit(0);
            _window.Activate();
        }
        catch (Exception error)
        {
            ShowFatalError(error);
            Environment.Exit(1);
        }
    }

    private static Mutex? CreateRunningMutex()
    {
        try
        {
            return new Mutex(initiallyOwned: false, RunningMutex);
        }
        catch (UnauthorizedAccessException)
        {
            // Lo tiene già una copia dell'app aperta con altri permessi: all'installer basta quella.
            return null;
        }
    }

    /// <summary>Senza questo l'app si chiuderebbe senza dire nulla.</summary>
    private static void ShowFatalError(Exception error)
    {
        var message = error is StartupException ? error.Message : $"{error.Message}\n\n{error.GetType().Name}";
        NativeMethods.MessageBox(0, message, Name, NativeMethods.IconError);
    }
}
