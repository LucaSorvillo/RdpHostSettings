using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using RdpHostSettings.Core.Storage;
using RdpHostSettings.Views;
using Windows.Graphics;

namespace RdpHostSettings;

public sealed partial class MainWindow : Window
{
    private const int DefaultWidth = 1180;
    private const int DefaultHeight = 820;
    private const int MinimumWidth = 500;
    private const int MinimumHeight = 480;

    private ShellView? _shell;

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        SetSize();

        // Uscire a metà di Applica lascerebbe nel PC solo una parte delle modifiche.
        AppWindow.Closing += (_, e) => e.Cancel = _shell is { IsWorking: true };
        ShowShell(AppHost.Current.StartPage);
    }

    /// <summary>Crea l'interfaccia, anche di nuovo quando cambia la lingua. Le modifiche in sospeso restano.</summary>
    public void ShowShell(string? page)
    {
        _shell?.Close();
        _shell = new ShellView(this, page);
        Root.Children.Clear();
        Root.Children.Add(_shell);
        SetTitleBar(_shell.WindowTitleBar);
        ApplyTheme();
    }

    public void ApplyTheme()
    {
        var theme = AppHost.Current.Theme;
        Root.RequestedTheme = theme switch
        {
            AppTheme.Light => ElementTheme.Light,
            AppTheme.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        AppWindow.TitleBar.PreferredTheme = theme switch
        {
            AppTheme.Light => TitleBarTheme.Light,
            AppTheme.Dark => TitleBarTheme.Dark,
            _ => TitleBarTheme.UseDefaultAppMode,
        };
    }

    /// <summary>Le misure sono in unità logiche: vanno adattate alla scala dello schermo e allo spazio disponibile.</summary>
    private void SetSize()
    {
        var scale = NativeMethods.GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        var width = Math.Min((int)(DefaultWidth * scale), area.Width);
        var height = Math.Min((int)(DefaultHeight * scale), area.Height);
        AppWindow.MoveAndResize(new RectInt32(area.X + ((area.Width - width) / 2), area.Y + ((area.Height - height) / 2), width, height));

        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        presenter.PreferredMinimumWidth = Math.Min((int)(MinimumWidth * scale), area.Width);
        presenter.PreferredMinimumHeight = Math.Min((int)(MinimumHeight * scale), area.Height);
    }
}
