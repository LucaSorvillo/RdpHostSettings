using System.Collections;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RdpHostSettings.Controls;
using RdpHostSettings.Core.Catalog;
using RdpHostSettings.Core.Model;

namespace RdpHostSettings.ViewModels;

/// <summary>Una scelta per un valore: un dato preciso, assente, oppure un numero a piacere.</summary>
public sealed record RegistryChoice(string Text, RegistryData? Data, bool IsOther = false)
{
    public override string ToString() => Text;
}

public sealed partial class RegistryValueViewModel : ObservableObject, INumberSource, IChoiceSource
{
    private readonly AppHost _host;
    private readonly CatalogSetting _setting;
    private readonly int _fixedChoices;
    private bool _isRefreshing;
    private bool _isEditing;

    public RegistryValueViewModel(CatalogSetting setting, AppHost host, bool canEdit)
    {
        _host = host;
        _setting = setting;
        CanEdit = canEdit;

        // I numeri dei preset e quelli di Windows, ognuno con i preset che lo usano.
        var catalog = host.Session.Workspace.Catalog;
        var numbers = catalog.Presets.Select(preset => preset.Values[setting.Id]).Where(value => value.IsModified).Select(value => value.Data)
            .Concat(setting.Allowed.Values.Select(RegistryData.DWord))
            .Append(null)
            .Distinct()
            .OrderBy(data => data?.Number ?? -1L);
        Items = [.. numbers.Select(data => new RegistryChoice(Describe(data), data))];
        if (setting.Allowed.IsRange)
        {
            Items.Add(new RegistryChoice(host.Text["Registry_Other"], null, IsOther: true));
        }

        _fixedChoices = Items.Count;
        Refresh();
    }

    public ValueId Id => _setting.Id;

    public string Name => _setting.Id.Name;

    public string Note => _setting.Note.For(_host.Text.Language);

    public bool CanEdit { get; }

    public ObservableCollection<RegistryChoice> Items { get; }

    public IEnumerable Choices => Items;

    /// <summary>La scelta attuale o in sospeso: una <see cref="RegistryChoice"/>.</summary>
    [ObservableProperty]
    public partial object? Choice { get; set; }

    [ObservableProperty]
    public partial bool IsOther { get; private set; }

    [ObservableProperty]
    public partial double Number { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<LabelItem> Labels { get; private set; } = [];

    [ObservableProperty]
    public partial string CopyText { get; private set; } = string.Empty;

    public double Minimum => _setting.Allowed.Min;

    public double Maximum => _setting.Allowed.Max;

    public double Step => 1;

    private Core.Settings.SettingsWorkspace Workspace => _host.Session.Workspace;

    public void Refresh()
    {
        _isRefreshing = true;
        var data = Workspace.GetDesired(Id).Effective;
        var current = Workspace.Current.Get(Id).Effective;

        ShowUnusualData(current, data);

        // "Altro valore" resta scelto mentre si scrive il numero, anche se nel frattempo coincide con una delle scelte.
        var exact = Items.FirstOrDefault(choice => !choice.IsOther && Equals(choice.Data, data));
        IsOther = exact is null || (IsOther && (_isEditing || Workspace.IsPending(Id)));
        Choice = IsOther ? Items.First(choice => choice.IsOther) : exact;
        Number = data?.Number ?? _setting.Default?.Number ?? _setting.Allowed.Min;

        var labels = _host.Values.Labels(Id, Workspace.GetDesired(Id)).Select(label => LabelItem.Create(label, _host.Values));
        Labels = [.. Workspace.IsPending(Id) ? labels.Prepend(new LabelItem(_host.Text["Label_Pending"], false)) : labels];
        CopyText = RegistryClipboard.Format(Id, current, _host.Text);
        _isRefreshing = false;
    }

    partial void OnChoiceChanged(object? value)
    {
        if (!_isRefreshing && value is RegistryChoice choice)
        {
            IsOther = choice.IsOther;
            Set(choice.IsOther ? RegistryData.DWord((uint)Number) : choice.Data);
        }
    }

    partial void OnNumberChanged(double value)
    {
        if (!_isRefreshing && IsOther)
        {
            Set(RegistryData.DWord((uint)value));
        }
    }

    private void Set(RegistryData? data)
    {
        _isEditing = true;
        Workspace.SetRegistryValue(Id, data);
        _isEditing = false;
    }

    /// <summary>I dati che l'app non proporrebbe (altro tipo o numero fuori dai limiti) si mostrano in fondo così come sono.</summary>
    private void ShowUnusualData(params RegistryData?[] found)
    {
        var unusual = found.OfType<RegistryData>()
            .Where(data => !(data.Number is { } number && _setting.Allowed.Contains(number)))
            .Where(data => Items.Take(_fixedChoices).All(choice => !Equals(choice.Data, data)))
            .Distinct()
            .Select(data => new RegistryChoice($"{data} ({data.TypeName})", data))
            .ToList();
        if (Items.Skip(_fixedChoices).SequenceEqual(unusual))
        {
            return;
        }

        // La scelta attuale può essere tra quelle tolte: azzerarla costringe l'elenco a rileggerla.
        Choice = null;
        while (Items.Count > _fixedChoices)
        {
            Items.RemoveAt(_fixedChoices);
        }

        unusual.ForEach(Items.Add);
    }

    /// <summary>Il dato e i preset che lo usano. Se lo usano tutti quelli BetterRDP basta il nome comune.</summary>
    private string Describe(RegistryData? data)
    {
        var catalog = Workspace.Catalog;
        var presets = catalog.Presets.Where(preset => preset.Values[Id] is { IsModified: true } value && Equals(value.Data, data)).ToList();
        var betterRdp = presets.Where(preset => preset.Id != SettingsCatalog.DefaultPresetId).ToList();
        var names = betterRdp.Count == catalog.Presets.Count - 1
            ? presets.Except(betterRdp).Select(preset => preset.Name).Append(catalog.Source.Name)
            : presets.Select(preset => preset.Name);

        var name = data?.ToString() ?? _host.Text["Value_Absent"];
        return presets.Count == 0 ? name : $"{name}  \u00B7  {string.Join(", ", names)}";
    }
}

public sealed partial class RegistryGroupViewModel(string key, string description, IReadOnlyList<RegistryValueViewModel> values)
{
    public string Key => key;

    public string Description => description;

    public IReadOnlyList<RegistryValueViewModel> Values => values;
}

public sealed partial class RegistryViewModel : PageViewModel
{
    public RegistryViewModel(AppHost host, IShell shell)
        : base(host, shell)
    {
        Groups =
        [
            .. Workspace.Catalog.Groups.Where(group => group.Kind == SettingKind.Registry).Select(group => new RegistryGroupViewModel(
                RegistryPath.Display(group.Key),
                group.Description.For(Text.Language),
                [.. group.Settings.Select(setting => new RegistryValueViewModel(setting, Host, CanEdit))])),
        ];
    }

    public IReadOnlyList<RegistryGroupViewModel> Groups { get; }

    protected override void Refresh()
    {
        foreach (var value in Groups.SelectMany(group => group.Values))
        {
            value.Refresh();
        }
    }
}
