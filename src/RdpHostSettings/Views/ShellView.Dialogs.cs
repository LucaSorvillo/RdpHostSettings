using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.Storage.Pickers;
using RdpHostSettings.Controls;
using RdpHostSettings.Core.Localization;
using RdpHostSettings.Core.Settings;
using RdpHostSettings.Core.Storage;
using RdpHostSettings.ViewModels;

namespace RdpHostSettings.Views;

/// <summary>Le finestre di dialogo e la scelta dei file.</summary>
public sealed partial class ShellView : IShell
{
    private const double ChangesDialogWidth = 920;

    // Le righe dei testi delle licenze arrivano a 80 caratteri: qui ci stanno senza andare a capo due volte.
    private const double TextDialogWidth = 720;

    private Control? _opener;
    private FocusState _openerFocus;
    private bool _isBusy;

    /// <summary>C'è un lavoro da non interrompere: né la finestra di dialogo né l'app si possono chiudere.</summary>
    public bool IsWorking { get; private set; }

    private Localizer Text => _host.Text;

    public void ApplyTheme() => _window.ApplyTheme();

    // Non subito: la richiesta arriva da un controllo della pagina che sta per essere sostituita.
    public void ReloadTexts() => DispatcherQueue.TryEnqueue(() =>
    {
        _host.LoadTexts();
        _window.ShowShell(nameof(PageKey.About));
    });

    public async Task ShowMessageAsync(string title, string message)
    {
        var dialog = CreateDialog(title, CreateText(message));
        dialog.CloseButtonText = Text["Common_Close"];
        await ShowAsync(dialog);
    }

    public async Task ShowTextAsync(string title, string text)
    {
        var block = CreateText(text);
        block.IsTextSelectionEnabled = true;
        var dialog = CreateScrollingDialog(title, block, TextDialogWidth);
        dialog.CloseButtonText = Text["Common_Close"];
        await ShowAsync(dialog);
    }

    public async Task<bool> ConfirmAsync(string title, string message, string accept)
    {
        var dialog = CreateDialog(title, CreateText(message));
        dialog.PrimaryButtonText = accept;
        dialog.CloseButtonText = Text["Common_Cancel"];
        dialog.DefaultButton = ContentDialogButton.Close;
        return await ShowAsync(dialog) == ContentDialogResult.Primary;
    }

    public async Task<string?> AskNameAsync(string title, string initial, string accept, Func<string, bool> isAvailable)
    {
        var box = new TextBox { Header = Text["Presets_Name"], Text = initial, MaxLength = PresetStore.MaxNameLength, MinWidth = 320 };
        var warning = CreateText(string.Empty);
        var dialog = CreateDialog(title, new StackPanel { Spacing = 8, Children = { box, warning } });
        dialog.PrimaryButtonText = accept;
        dialog.CloseButtonText = Text["Common_Cancel"];
        dialog.DefaultButton = ContentDialogButton.Primary;

        void Check()
        {
            dialog.IsPrimaryButtonEnabled = isAvailable(box.Text);
            warning.Text = dialog.IsPrimaryButtonEnabled || box.Text.Trim().Length == 0 ? string.Empty : Text["Presets_NameTaken"];
        }

        box.TextChanged += (_, _) => Check();
        box.Loaded += (_, _) => box.SelectAll();
        Check();
        return await ShowAsync(dialog) == ContentDialogResult.Primary ? box.Text : null;
    }

    public async Task<bool> ReviewAsync(string title, IReadOnlyList<ChangeRow> rows, bool canApply)
    {
        var dialog = CreateChangesDialog(title, null, rows);
        dialog.PrimaryButtonText = Text["Pending_Apply"];
        dialog.IsPrimaryButtonEnabled = canApply;
        dialog.CloseButtonText = Text["Common_Close"];
        dialog.DefaultButton = ContentDialogButton.Primary;
        return await ShowAsync(dialog) == ContentDialogResult.Primary;
    }

    public async Task ShowReportAsync(ApplyReport report, IReadOnlyList<ChangeRow> rows)
    {
        var name = report.RollbackError is not null ? "RollbackFailed"
            : !report.IsSuccess ? "Failed"
            : report.Rows.Any(row => row.Outcome == ApplyOutcome.Overridden) ? "Overridden"
            : "Success";
        var message = Text[$"Apply_{name}Message"];
        if (report.Error is { } error)
        {
            message += "\n" + Text.Format("Common_Error", error.Message);
        }

        var bar = new InfoBar
        {
            Severity = name switch
            {
                "Success" => InfoBarSeverity.Success,
                "Overridden" => InfoBarSeverity.Warning,
                _ => InfoBarSeverity.Error,
            },
            Message = message,
            IsOpen = true,
            IsClosable = false,
        };
        var dialog = CreateChangesDialog(Text[report.IsSuccess ? "Apply_" + name : "Apply_Failed"], bar, rows);
        dialog.CloseButtonText = Text["Common_Close"];
        dialog.DefaultButton = ContentDialogButton.Close;
        await ShowAsync(dialog);
    }

    public async Task<T> RunWithProgressAsync<T>(string title, string detail, Func<Task<T>> work)
    {
        var content = new StackPanel { Spacing = 16, Children = { new ProgressBar { IsIndeterminate = true }, CreateText(detail) } };
        var dialog = CreateDialog(title, content);
        dialog.Closing += (_, e) => e.Cancel = IsWorking;
        IsWorking = true;
        var closed = ShowAsync(dialog);
        try
        {
            // Una durata minima: una finestra che appare e sparisce subito sembra un errore.
            var result = work();
            await Task.WhenAll(result, Task.Delay(600));
            return await result;
        }
        finally
        {
            IsWorking = false;
            dialog.Hide();
            await closed;
        }
    }

    public async Task<string?> PickFileToOpenAsync()
    {
        var picker = new FileOpenPicker(_window.AppWindow.Id) { FileTypeFilter = { ".json" } };
        return (await KeepFocusAsync(picker.PickSingleFileAsync().AsTask))?.Path;
    }

    public async Task<string?> PickFileToSaveAsync(string suggestedName)
    {
        var name = string.Join("_", suggestedName.Split(Path.GetInvalidFileNameChars()));
        var picker = new FileSavePicker(_window.AppWindow.Id) { SuggestedFileName = name, DefaultFileExtension = ".json" };
        picker.FileTypeChoices.Add("JSON", [".json"]);
        return (await KeepFocusAsync(picker.PickSaveFileAsync().AsTask))?.Path;
    }

    private Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        // Una finestra che ne segue un'altra si aprirebbe senza focus, e i tasti non la scorrerebbero.
        dialog.Opened += (_, _) =>
        {
            if (FocusManager.GetFocusedElement(XamlRoot) is null)
            {
                (FocusManager.FindFirstFocusableElement(dialog) as Control)?.Focus(FocusState.Programmatic);
            }
        };
        return KeepFocusAsync(dialog.ShowAsync().AsTask);
    }

    /// <summary>
    /// Alla fine rimette il focus dov'era. WinUI da sola non può: il pulsante da cui si è partiti resta disattivato finché
    /// il suo comando non finisce. In una serie di finestre conta il pulsante che ha aperto la prima.
    /// </summary>
    private async Task<T> KeepFocusAsync<T>(Func<Task<T>> show)
    {
        if (_opener is null && FocusManager.GetFocusedElement(XamlRoot) is Control opener)
        {
            _opener = opener;
            _openerFocus = opener.FocusState;
        }

        _isBusy = true;
        try
        {
            return await show();
        }
        finally
        {
            _isBusy = false;
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, RestoreFocus);
        }
    }

    private void RestoreFocus()
    {
        if (_isBusy || _opener is null)
        {
            return;
        }

        if (!_opener.Focus(_openerFocus))
        {
            FocusPage();
        }

        _opener = null;
    }

    private static TextBlock CreateText(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Style = (Style)Application.Current.Resources["BodyTextBlockStyle"],
    };

    // Le finestre di dialogo non ereditano il tema scelto nell'app.
    private ContentDialog CreateDialog(string title, object content) => new()
    {
        XamlRoot = XamlRoot,
        Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
        RequestedTheme = ActualTheme,
        Title = title,
        Content = content,
    };

    private ContentDialog CreateChangesDialog(string title, UIElement? top, IReadOnlyList<ChangeRow> rows)
    {
        var panel = new StackPanel { Spacing = 12 };
        if (top is not null)
        {
            panel.Children.Add(top);
        }

        panel.Children.Add(new ChangeList { Rows = rows });
        return CreateScrollingDialog(title, panel, ChangesDialogWidth);
    }

    private ContentDialog CreateScrollingDialog(string title, UIElement content, double maxWidth)
    {
        var width = Math.Min(maxWidth, XamlRoot.Size.Width - 48);
        var scroller = new ScrollViewer
        {
            Content = content,
            Width = width - 48,

            // Il riquadro del focus resta fuori dal testo, che è allineato al titolo.
            Margin = new Thickness(-8, 0, -8, 0),
            Padding = new Thickness(8, 0, 22, 0),

            // Si raggiunge con Tab: il contenuto non ha controlli e altrimenti dalla tastiera non si potrebbe scorrere.
            IsTabStop = true,
            UseSystemFocusVisuals = true,
        };
        AutomationProperties.SetName(scroller, title);

        var dialog = CreateDialog(title, scroller);
        dialog.Resources["ContentDialogMaxWidth"] = width;
        return dialog;
    }
}
