using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace RdpHostSettings.Controls;

/// <summary>L'elenco delle differenze "prima → dopo", usato nell'anteprima, nella revisione e nell'esito.</summary>
public sealed partial class ChangeList : UserControl
{
    public static readonly DependencyProperty RowsProperty =
        DependencyProperty.Register(nameof(Rows), typeof(object), typeof(ChangeList), new PropertyMetadata(null));

    public ChangeList() => InitializeComponent();

    /// <summary>Un elenco di <see cref="ViewModels.ChangeRow"/>.</summary>
    public object? Rows
    {
        get => GetValue(RowsProperty);
        set => SetValue(RowsProperty, value);
    }
}
