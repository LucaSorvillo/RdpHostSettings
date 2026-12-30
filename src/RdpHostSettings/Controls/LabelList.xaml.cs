using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RdpHostSettings.ViewModels;

namespace RdpHostSettings.Controls;

/// <summary>Le etichette di un valore, una accanto all'altra. Se non ce ne sono non occupa spazio.</summary>
public sealed partial class LabelList : UserControl
{
    public static readonly DependencyProperty LabelsProperty = DependencyProperty.Register(
        nameof(Labels), typeof(object), typeof(LabelList), new PropertyMetadata(null, OnLabelsChanged));

    public LabelList()
    {
        InitializeComponent();
        Visibility = Visibility.Collapsed;
    }

    /// <summary>Un elenco di <see cref="LabelItem"/>.</summary>
    public object? Labels
    {
        get => GetValue(LabelsProperty);
        set => SetValue(LabelsProperty, value);
    }

    private static void OnLabelsChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) =>
        ((LabelList)sender).Visibility = Ui.VisibleIfAny((e.NewValue as IReadOnlyList<LabelItem>)?.Count ?? 0);
}

public sealed partial class LabelTemplateSelector : DataTemplateSelector
{
    public DataTemplate? Normal { get; set; }

    public DataTemplate? Warning { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) =>
        item is LabelItem { IsWarning: true } ? Warning : Normal;
}
