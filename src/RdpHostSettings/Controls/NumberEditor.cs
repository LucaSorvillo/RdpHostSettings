using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace RdpHostSettings.Controls;

/// <summary>Un numero con i suoi limiti, da modificare in un <see cref="NumberEditor"/>.</summary>
public interface INumberSource : INotifyPropertyChanged
{
    double Minimum { get; }

    double Maximum { get; }

    double Step { get; }

    double Number { get; set; }
}

/// <summary>
/// Un NumberBox che riceve limiti e numero insieme. Con binding separati, un numero assegnato prima del suo limite
/// verrebbe corretto dal controllo e la correzione diventerebbe una modifica mai chiesta.
/// </summary>
public sealed partial class NumberEditor : NumberBox
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(INumberSource), typeof(NumberEditor), new PropertyMetadata(null, OnSourceChanged));

    private bool _isUpdating;

    public NumberEditor()
    {
        SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact;
        ValueChanged += OnValueChanged;
    }

    public INumberSource? Source
    {
        get => (INumberSource?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    private static void OnSourceChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var editor = (NumberEditor)sender;
        if (e.OldValue is INumberSource old)
        {
            old.PropertyChanged -= editor.OnSourcePropertyChanged;
        }

        if (e.NewValue is INumberSource source)
        {
            source.PropertyChanged += editor.OnSourcePropertyChanged;
            editor.Update(source);
        }
    }

    private void OnSourcePropertyChanged(object? sender, PropertyChangedEventArgs e) => Update((INumberSource)sender!);

    private void Update(INumberSource source)
    {
        _isUpdating = true;
        Minimum = double.MinValue;
        Maximum = double.MaxValue;
        Value = source.Number;
        Minimum = source.Minimum;
        Maximum = source.Maximum;
        SmallChange = source.Step;
        LargeChange = source.Step * 10;
        _isUpdating = false;
    }

    private void OnValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_isUpdating || Source is not { } source)
        {
            return;
        }

        if (double.IsNaN(args.NewValue))
        {
            Update(source); // casella svuotata: torna il numero di prima
        }
        else
        {
            source.Number = Math.Round(args.NewValue);
        }
    }
}
