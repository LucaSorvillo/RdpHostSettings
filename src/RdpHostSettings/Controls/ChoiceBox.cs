using System.Collections;
using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace RdpHostSettings.Controls;

/// <summary>Un elenco di scelte e quella attuale, da mostrare in un <see cref="ChoiceBox"/>.</summary>
public interface IChoiceSource : INotifyPropertyChanged
{
    IEnumerable Choices { get; }

    object? Choice { get; set; }
}

/// <summary>
/// Un ComboBox che riceve elenco e scelta insieme. Negli elenchi lunghi gli elementi vengono riusati: con binding separati,
/// il cambio di elenco azzererebbe la scelta e l'azzeramento tornerebbe indietro come se l'avesse fatto l'utente.
/// </summary>
public sealed partial class ChoiceBox : ComboBox
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(IChoiceSource), typeof(ChoiceBox), new PropertyMetadata(null, OnSourceChanged));

    private bool _isUpdating;

    public ChoiceBox()
    {
        // Gli stili di WinUI per ComboBox non valgono da soli per un tipo derivato.
        Style = (Style)Application.Current.Resources["DefaultComboBoxStyle"];
        SelectionChanged += OnSelectionChanged;
    }

    public IChoiceSource? Source
    {
        get => (IChoiceSource?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    private static void OnSourceChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var box = (ChoiceBox)sender;
        if (e.OldValue is IChoiceSource old)
        {
            old.PropertyChanged -= box.OnSourcePropertyChanged;
        }

        if (e.NewValue is IChoiceSource source)
        {
            source.PropertyChanged += box.OnSourcePropertyChanged;
            box._isUpdating = true;
            box.ItemsSource = source.Choices;
            box.SelectedItem = source.Choice;
            box._isUpdating = false;
        }
    }

    private void OnSourcePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IChoiceSource.Choice))
        {
            _isUpdating = true;
            SelectedItem = ((IChoiceSource)sender!).Choice;
            _isUpdating = false;
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isUpdating && SelectedItem is { } item && Source is { } source)
        {
            source.Choice = item;
        }
    }
}
