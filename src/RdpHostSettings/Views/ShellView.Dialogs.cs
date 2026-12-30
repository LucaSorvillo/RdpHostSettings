using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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
    private const double WideDialogWidth = 920;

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
        await dialog.ShowAsync();
    }

    public async Task<bool> ConfirmAsync(string title, string message, string accept)
    {
        var dialog = CreateDialog(title, CreateText(message));
        dialog.PrimaryButtonText = accept;
        dialog.CloseButtonText = Text["Common_Cancel"];
        dialog.DefaultButton = ContentDialogButton.Close;
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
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
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? box.Text : null;
    }

    public async Task<bool> ReviewAsync(string title, IReadOnlyList<ChangeRow> rows, bool canApply)
    {
        var dialog = CreateWideDialog(title, null, rows);
        dialog.PrimaryButtonText = Text["Pending_Apply"];
        dialog.IsPrimaryButtonEnabled = canApply;
        dialog.CloseButtonText = Text["Common_Close"];
        dialog.DefaultButton = ContentDialogButton.Primary;
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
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
        var dialog = CreateWideDialog(Text[report.IsSuccess ? "Apply_" + name : "Apply_Failed"], bar, rows);
        dialog.CloseButtonText = Text["Common_Close"];
        dialog.DefaultButton = ContentDialogButton.Close;
        await dialog.ShowAsync();
    }

    public async Task<T> RunWithProgressAsync<T>(string title, string detail, Func<Task<T>> work)
    {
        var isDone = false;
        var content = new StackPanel { Spacing = 16, Children = { new ProgressBar { IsIndeterminate = true }, CreateText(detail) } };
        var dialog = CreateDialog(title, content);
        dialog.Closing += (_, e) => e.Cancel = !isDone;
        var closed = dialog.ShowAsync();
        try
        {
            // Una durata minima: una finestra che appare e sparisce subito sembra un errore.
            var result = work();
            await Task.WhenAll(result, Task.Delay(600));
            return await result;
        }
        finally
        {
            isDone = true;
            dialog.Hide();
            await closed;
        }
    }

    public async Task<string?> PickFileToOpenAsync()
    {
        var picker = new FileOpenPicker(_window.AppWindow.Id) { FileTypeFilter = { ".json" } };
        return (await picker.PickSingleFileAsync())?.Path;
    }

    public async Task<string?> PickFileToSaveAsync(string suggestedName)
    {
        var name = string.Join("_", suggestedName.Split(Path.GetInvalidFileNameChars()));
        var picker = new FileSavePicker(_window.AppWindow.Id) { SuggestedFileName = name, DefaultFileExtension = ".json" };
        picker.FileTypeChoices.Add("JSON", [".json"]);
        return (await picker.PickSaveFileAsync())?.Path;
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

    private ContentDialog CreateWideDialog(string title, UIElement? top, IReadOnlyList<ChangeRow> rows)
    {
        var width = Math.Min(WideDialogWidth, XamlRoot.Size.Width - 48);
        var panel = new StackPanel { Spacing = 12 };
        if (top is not null)
        {
            panel.Children.Add(top);
        }

        panel.Children.Add(new ChangeList { Rows = rows });
        var dialog = CreateDialog(title, new ScrollViewer { Content = panel, Width = width - 64, Padding = new Thickness(0, 0, 14, 0) });
        dialog.Resources["ContentDialogMaxWidth"] = width;
        return dialog;
    }
}
