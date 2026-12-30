using Microsoft.UI.Xaml.Markup;

namespace RdpHostSettings.Controls;

/// <summary>Un testo dell'app in XAML: <c>{c:Loc Key=General_Title}</c>.</summary>
[MarkupExtensionReturnType(ReturnType = typeof(string))]
public sealed partial class LocExtension : MarkupExtension
{
    public string Key { get; set; } = string.Empty;

    protected override object ProvideValue() => AppHost.Current.Text[Key];
}
