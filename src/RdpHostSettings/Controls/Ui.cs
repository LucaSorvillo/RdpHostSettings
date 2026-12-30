using Microsoft.UI.Xaml;

namespace RdpHostSettings.Controls;

/// <summary>Piccole conversioni per x:Bind.</summary>
public static class Ui
{
    public static Visibility VisibleIfText(string? text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility VisibleIfAny(int count) => count == 0 ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility VisibleIfNone(int count) => count == 0 ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility CollapsedIf(bool value) => value ? Visibility.Collapsed : Visibility.Visible;
}
