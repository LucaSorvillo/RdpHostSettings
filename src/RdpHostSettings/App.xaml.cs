using Microsoft.UI.Xaml;

namespace RdpHostSettings;

public partial class App : Application
{
    private const string Name = "RDP Host Settings";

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
            AppHost.Start(StartupOptions.Parse(Environment.GetCommandLineArgs().Skip(1)));
            _window = new MainWindow();
            _window.Activate();
        }
        catch (Exception error)
        {
            ShowFatalError(error);
            Exit();
        }
    }

    /// <summary>Senza questo l'app si chiuderebbe senza dire nulla.</summary>
    private static void ShowFatalError(Exception error)
    {
        var message = error is StartupException ? error.Message : $"{error.Message}\n\n{error.GetType().Name}";
        NativeMethods.MessageBox(0, message, Name, NativeMethods.IconError);
    }
}
