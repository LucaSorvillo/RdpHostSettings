using System.Collections;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RdpHostSettings.Controls;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;

namespace RdpHostSettings.ViewModels;

/// <summary>Una riga dentro un criterio aperto.</summary>
public abstract partial class PolicyRow(string title) : ObservableObject
{
    public string Title => title;
}

/// <summary>Un testo di Windows, con il pulsante per copiarlo se serve.</summary>
public sealed partial class InfoRow(string title, string text, string? copyText = null) : PolicyRow(title)
{
    [ObservableProperty]
    public partial string Text { get; set; } = text;

    [ObservableProperty]
    public partial string? CopyText { get; set; } = copyText;
}

/// <summary>Un'opzione da scegliere quando il criterio è attivato.</summary>
public abstract partial class OptionRow(string title, PolicyElement element, Action<string, RegistryData?> commit) : PolicyRow(title)
{
    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    protected bool IsRefreshing { get; private set; }

    /// <param name="data">Il dato attuale o in sospeso.</param>
    /// <param name="current">Il dato presente nel PC, che resta sempre tra le scelte.</param>
    public void Refresh(RegistryData? data, RegistryData? current, bool isEnabled)
    {
        IsRefreshing = true;
        IsEnabled = isEnabled;
        Show(data ?? PolicyRules.DefaultOption(element), current);
        IsRefreshing = false;
    }

    protected abstract void Show(RegistryData? data, RegistryData? current);

    protected void Commit(RegistryData? data)
    {
        if (!IsRefreshing)
        {
            commit(element.Id, data);
        }
    }
}

public sealed record OptionItem(string Text, RegistryData Data)
{
    public override string ToString() => Text;
}

public sealed partial class ChoiceRow : OptionRow, IChoiceSource
{
    private readonly ChoiceElement _element;
    private readonly Func<RegistryData, string> _nameOf;

    public ChoiceRow(string title, ChoiceElement element, Func<RegistryData, string> nameOf, Action<string, RegistryData?> commit)
        : base(title, element, commit)
    {
        _element = element;
        _nameOf = nameOf;
        Items = [.. element.Items.Select(item => new OptionItem(item.DisplayName, item.Data))];
    }

    public ObservableCollection<OptionItem> Items { get; }

    public IEnumerable Choices => Items;

    [ObservableProperty]
    public partial object? Choice { get; set; }

    protected override void Show(RegistryData? data, RegistryData? current)
    {
        // I valori che Windows non prevede si aggiungono in fondo così come sono.
        foreach (var extra in new[] { current, data }.OfType<RegistryData>().Where(extra => Items.All(item => !item.Data.Equals(extra))))
        {
            Items.Add(new OptionItem(_nameOf(extra), extra));
        }

        foreach (var unused in Items.Skip(_element.Items.Count).Where(item => !item.Data.Equals(data) && !item.Data.Equals(current)).ToList())
        {
            Items.Remove(unused);
        }

        Choice = Items.FirstOrDefault(item => item.Data.Equals(data));
    }

    partial void OnChoiceChanged(object? value)
    {
        if (value is OptionItem item)
        {
            Commit(item.Data);
        }
    }
}

public sealed partial class NumberRow(string title, NumberElement element, Action<string, RegistryData?> commit)
    : OptionRow(title, element, commit), INumberSource
{
    // Un valore fuori dai limiti di Windows va mostrato così com'è, non corretto.
    public double Minimum => Math.Min(element.Min, Number);

    public double Maximum => Math.Max(element.Max, Number);

    public double Step => element.Step;

    [ObservableProperty]
    public partial double Number { get; set; }

    protected override void Show(RegistryData? data, RegistryData? current) => Number = data?.Number ?? element.Default;

    partial void OnNumberChanged(double value) => Commit(RegistryData.DWord((uint)value));
}

public sealed partial class TextRow(string title, TextElement element, Action<string, RegistryData?> commit) : OptionRow(title, element, commit)
{
    public int MaxLength => element.MaxLength;

    public bool IsRequired => element.IsRequired;

    [ObservableProperty]
    public partial string Text { get; set; } = string.Empty;

    protected override void Show(RegistryData? data, RegistryData? current) => Text = data?.Value as string ?? string.Empty;

    partial void OnTextChanged(string value) => Commit(RegistryData.Text(value, element.IsExpandable));
}
