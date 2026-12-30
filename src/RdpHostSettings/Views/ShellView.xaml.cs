using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using RdpHostSettings.Core.Settings;
using RdpHostSettings.ViewModels;

namespace RdpHostSettings.Views;

/// <summary>Barra del titolo con la ricerca, menu, pagina aperta e barra delle modifiche in sospeso.</summary>
public sealed partial class ShellView : UserControl
{
    private readonly MainWindow _window;
    private readonly AppHost _host = AppHost.Current;
    private readonly Dictionary<PageKey, UserControl> _pages = [];
    private readonly List<PageViewModel> _viewModels = [];

    public ShellView(MainWindow window, string? page)
    {
        _window = window;
        ViewModel = Track(new ShellViewModel(_host, this));
        InitializeComponent();

        SizeChanged += (_, e) => ArrangeTitleBar(e.NewSize.Width);

        // Si parte dal menu. Con Pointer il riquadro del focus non si vede finché non si usa la tastiera.
        Loaded += (_, _) => ((Control)Navigation.SelectedItem).Focus(FocusState.Pointer);
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShellViewModel.PendingText))
            {
                FrameworkElementAutomationPeer.FromElement(PendingLabel)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
            else if (e.PropertyName == nameof(ShellViewModel.HasChanges) && !ViewModel.HasChanges && IsFocusIn(PendingBar))
            {
                FocusPage();
            }
        };
        Navigate(Enum.TryParse<PageKey>(page, ignoreCase: true, out var key) ? key : PageKey.General);
    }

    public ShellViewModel ViewModel { get; }

    public UIElement WindowTitleBar => AppTitleBar;

    /// <summary>Da chiamare prima di sostituire l'interfaccia.</summary>
    public void Close()
    {
        foreach (var viewModel in _viewModels)
        {
            viewModel.Detach();
        }
    }

    public void Navigate(PageKey page) => Navigation.SelectedItem = Navigation.MenuItems.Concat(Navigation.FooterMenuItems)
        .OfType<NavigationViewItem>()
        .First(item => (string)item.Tag == page.ToString());

    private bool IsFocusIn(FrameworkElement area) =>
        FocusManager.GetFocusedElement(XamlRoot) is FrameworkElement focused && focused.FindAscendants().Contains(area);

    /// <summary>Se il controllo attivo sparisce, WinUI ricomincia dal primo della finestra. Meglio ricominciare dalla pagina.</summary>
    private void FocusPage() => (FocusManager.FindFirstFocusableElement(PageHost) as Control)?.Focus(FocusState.Programmatic);

    private T Track<T>(T viewModel)
        where T : PageViewModel
    {
        _viewModels.Add(viewModel);
        return viewModel;
    }

    private void OnNavigationSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem { Tag: string tag })
        {
            PageHost.Content = GetPage(Enum.Parse<PageKey>(tag));
        }
    }

    /// <summary>Le pagine si creano la prima volta e poi restano, con la loro posizione di scorrimento.</summary>
    private UserControl GetPage(PageKey key)
    {
        if (!_pages.TryGetValue(key, out var page))
        {
            page = key switch
            {
                PageKey.General => new GeneralPage(Track(new GeneralViewModel(_host, this))),
                PageKey.Presets => new PresetsPage(Track(new PresetsViewModel(_host, this))),
                PageKey.Policies => new PoliciesPage(Track(new PoliciesViewModel(_host, this))),
                PageKey.Registry => new RegistryPage(Track(new RegistryViewModel(_host, this))),
                PageKey.Backup => new BackupPage(Track(new BackupViewModel(_host, this, ViewModel))),
                _ => new AboutPage(Track(new AboutViewModel(_host, this))),
            };
            _pages[key] = page;
        }

        return page;
    }

    /// <summary>
    /// La barra del titolo dà alla ricerca solo lo spazio del testo scritto, quindi la larghezza va decisa qui.
    /// Se la finestra è stretta il nome dell'app lascia il posto alla ricerca.
    /// </summary>
    private void ArrangeTitleBar(double width)
    {
        var isNarrow = width < 720;
        AppTitleBar.Title = isNarrow ? string.Empty : _window.Title;
        SearchBox.Width = isNarrow ? Math.Clamp(width - 330, 140, 300) : Math.Clamp(width * 0.36, 260, 460);
    }

    private void OnPaneToggleRequested(TitleBar sender, object args) => Navigation.IsPaneOpen = !Navigation.IsPaneOpen;

    // Con una finestra di dialogo aperta le scorciatoie non fanno nulla: lo stato non deve cambiare sotto ciò che mostra.
    private void OnFindInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) =>
        args.Handled = _isBusy || SearchBox.Focus(FocusState.Keyboard);

    private void OnReloadInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (!_isBusy)
        {
            ViewModel.ReloadCommand.Execute(null);
        }

        args.Handled = true;
    }

    private void OnSearchTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput)
        {
            return;
        }

        var results = _host.Search.Find(sender.Text);
        sender.ItemsSource = results.Count > 0 || sender.Text.Trim().Length == 0
            ? results
            : [new SearchResult(_host.Text["Search_None"], string.Empty, null, null)];
    }

    private void OnSearchSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        var result = args.ChosenSuggestion as SearchResult ?? _host.Search.Find(args.QueryText, 1).FirstOrDefault();
        if (result is { Policy: null, Value: null } or null)
        {
            return;
        }

        sender.Text = string.Empty;
        sender.ItemsSource = null;
        if (result.Policy is { } policy)
        {
            Navigate(PageKey.Policies);
            _ = ((PoliciesPage)PageHost.Content).RevealAsync(policy);
        }
        else if (result.Value is { } value)
        {
            Navigate(PageKey.Registry);
            ((RegistryPage)PageHost.Content).Reveal(value);
        }
    }
}
