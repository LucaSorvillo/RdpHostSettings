using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace RdpHostSettings.Controls;

/// <summary>Copia un testo e lo conferma con un segno di spunta, letto anche dall'Assistente vocale.</summary>
public sealed partial class CopyButton : Button
{
    private const string CopyGlyph = "\uE8C8";
    private const string DoneGlyph = "\uE73E";

    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(CopyButton), new PropertyMetadata(null));

    private readonly FontIcon _icon = new() { Glyph = CopyGlyph, FontSize = 14 };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1.5) };

    public CopyButton()
    {
        Style = (Style)Application.Current.Resources["IconButtonStyle"];
        Content = _icon;
        ToolTipService.SetToolTip(this, AppHost.Current.Text["Common_Copy"]);
        Click += (_, _) => Copy();
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            _icon.Glyph = CopyGlyph;
        };
    }

    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    private void Copy()
    {
        var content = new DataPackage();
        content.SetText(Text ?? string.Empty);
        Clipboard.SetContent(content);
        Clipboard.Flush();

        _icon.Glyph = DoneGlyph;
        _timer.Start();
        FrameworkElementAutomationPeer.CreatePeerForElement(this).RaiseNotificationEvent(
            AutomationNotificationKind.ActionCompleted,
            AutomationNotificationProcessing.ImportantMostRecent,
            AppHost.Current.Text["Common_Copied"],
            "Copy");
    }
}
