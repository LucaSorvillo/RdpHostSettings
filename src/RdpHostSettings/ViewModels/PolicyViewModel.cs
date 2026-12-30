using System.Collections;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RdpHostSettings.Controls;
using RdpHostSettings.Core.Localization;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;
using RdpHostSettings.Core.Settings;

namespace RdpHostSettings.ViewModels;

public sealed record StateItem(PolicyState State, string Text)
{
    public override string ToString() => Text;
}

/// <summary>Un criterio della pagina Criteri di gruppo.</summary>
public sealed partial class PolicyViewModel : ObservableObject, IChoiceSource
{
    private readonly AppHost _host;
    private bool _isRefreshing;

    public PolicyViewModel(PolicyDefinition policy, AppHost host, bool canEdit)
    {
        Policy = policy;
        _host = host;
        CanEdit = canEdit && policy.CanEdit;
        States = [.. new[] { PolicyState.NotConfigured, PolicyState.Enabled, PolicyState.Disabled }.Select(state => new StateItem(state, host.Values.StateName(state)))];
        Refresh();
    }

    public PolicyDefinition Policy { get; }

    public string Name => Policy.DisplayName;

    public string ValueNames => string.Join(", ", Policy.Values.Select(id => id.Name));

    public bool CanEdit { get; }

    /// <summary>Il nome dell'elenco degli stati per l'Assistente vocale e per le prove automatiche.</summary>
    public string StateName => $"{Text["Policies_State"]}: {Name}";

    public string StateId => Policy.Name + "_State";

    public ObservableCollection<StateItem> States { get; }

    public IEnumerable Choices => States;

    /// <summary>Lo stato del criterio, attuale o in sospeso: uno <see cref="StateItem"/>.</summary>
    [ObservableProperty]
    public partial object? Choice { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<LabelItem> Labels { get; private set; } = [];

    /// <summary>Nome dei valori ed etichette, per l'Assistente vocale.</summary>
    [ObservableProperty]
    public partial string HelpText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    /// <summary>Il contenuto si prepara alla prima apertura: i criteri sono molti.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PolicyRow>? Rows { get; private set; }

    private SettingsWorkspace Workspace => _host.Session.Workspace;

    private Localizer Text => _host.Text;

    public void Refresh()
    {
        _isRefreshing = true;
        var status = Workspace.GetPolicy(Policy);
        var current = Workspace.GetPolicy(Policy, desired: false);

        // "Non riconosciuta" compare solo se serve: è uno stato che si legge, non che si sceglie.
        var shown = States.FirstOrDefault(item => item.State == PolicyState.Unknown);
        var unknown = status.State == PolicyState.Unknown ? new StateItem(PolicyState.Unknown, UnknownStateText()) : null;
        if (shown != unknown)
        {
            if (shown is not null)
            {
                States.Remove(shown);
            }

            if (unknown is not null)
            {
                States.Add(unknown);
            }
        }

        Choice = States.First(item => item.State == status.State);
        RefreshLabels();
        foreach (var row in Rows ?? [])
        {
            Refresh(row, status, current);
        }

        _isRefreshing = false;
    }

    partial void OnChoiceChanged(object? value)
    {
        if (!_isRefreshing && value is StateItem { State: not PolicyState.Unknown } item)
        {
            Workspace.SetPolicy(Policy, item.State, item.State == PolicyState.Enabled ? OptionsToPropose() : null);
        }
    }

    partial void OnIsExpandedChanged(bool value)
    {
        if (value && Rows is null)
        {
            Rows = CreateRows();
            Refresh();
        }
    }

    private string UnknownStateText() => Policy.Toggle is { } id && Workspace.GetDesired(id).Effective is { } data
        ? _host.Values.Unexpected(data)
        : _host.Values.StateName(PolicyState.Unknown);

    /// <summary>Le opzioni attive nel PC, se il criterio era già attivato, altrimenti quelle che propone Windows.</summary>
    private Dictionary<string, RegistryData?> OptionsToPropose()
    {
        var options = PolicyRules.DefaultOptions(Policy);
        var current = Workspace.GetPolicy(Policy, desired: false);
        if (current.State == PolicyState.Enabled)
        {
            foreach (var (id, data) in current.Options.Where(option => option.Value is not null))
            {
                options[id] = data;
            }
        }

        return options;
    }

    private void Commit(string elementId, RegistryData? data)
    {
        if (_isRefreshing)
        {
            return;
        }

        var options = Workspace.GetPolicy(Policy).Options.ToDictionary();
        options[elementId] = data;
        Workspace.SetPolicy(Policy, PolicyState.Enabled, options);
    }

    private List<PolicyRow> CreateRows()
    {
        var rows = new List<PolicyRow>();
        rows.AddRange(Policy.Elements.Select(CreateOption));
        rows.AddRange(Policy.Hints.Select(hint => new InfoRow(Text["Policies_Hint"], hint)));
        if (!Policy.CanEdit)
        {
            rows.Add(new InfoRow(Text["Policies_State"], Text["Policies_NotEditable"]));
        }

        var path = string.Join('\\', _host.GpeditPath.Concat(Policy.Category.Path).Append(Policy.DisplayName));
        rows.Add(new InfoRow(Text["Policies_Explanation"], Policy.Explanation));
        rows.Add(new InfoRow(Text["Policies_Supported"], Policy.SupportedOn.Length > 0 ? Policy.SupportedOn : Text["Policies_SupportedUnknown"]));
        rows.Add(new InfoRow(Text["Policies_Path"], path, path));
        rows.Add(new InfoRow(Text["Policies_Registry"], string.Empty, string.Empty));
        return rows;
    }

    private PolicyRow CreateOption(PolicyElement element)
    {
        var title = element.Label.Length > 0 ? element.Label : Text["Policies_Option"];
        return element switch
        {
            ChoiceElement choice => new ChoiceRow(title, choice, _host.Values.Unexpected, Commit),
            NumberElement number => new NumberRow(title, number, Commit),
            TextElement text => new TextRow(title, text, Commit),
            _ => throw new NotSupportedException(element.GetType().Name),
        };
    }

    private void Refresh(PolicyRow row, PolicyStatus status, PolicyStatus current)
    {
        if (row is OptionRow option)
        {
            var id = Policy.Elements[((IReadOnlyList<PolicyRow>)Rows!).ToList().IndexOf(row)].Id;
            option.Refresh(status.Options[id], current.Options[id], CanEdit && status.State == PolicyState.Enabled);
        }
        else if (row is InfoRow { CopyText: not null } info && info.Title == Text["Policies_Registry"])
        {
            info.Text = RegistryText(current);
            info.CopyText = string.Join('\n', Policy.Values.Select(id => RegistryClipboard.Format(id, Workspace.Current.Get(id).Effective, Text)));
        }
    }

    /// <summary>Chiave, nome e dato attivo di ogni valore, come in regedit.</summary>
    private string RegistryText(PolicyStatus current)
    {
        var lines = Policy.Values.Select(id => $"{id} = {Workspace.Current.Get(id).Effective?.ToString() ?? Text["Value_Absent"]}").ToList();
        if (current.Origin == PolicyOrigin.Overridden)
        {
            lines.AddRange(Policy.Values
                .Where(id => Workspace.Current.Get(id) is { Local: { } local } state && !Equals(local.Data, state.Effective))
                .Select(id => Text.Format("Policies_ActiveValue", _host.Values.Describe(id, Workspace.Current.Get(id)).Main)));
        }

        return string.Join('\n', lines);
    }

    private void RefreshLabels()
    {
        var labels = Policy.Values
            .SelectMany(id => _host.Values.Labels(id, Workspace.GetDesired(id)))
            .Distinct()
            .Select(label => LabelItem.Create(label, _host.Values));
        if (Policy.Values.Any(Workspace.IsPending))
        {
            labels = labels.Prepend(new LabelItem(Text["Label_Pending"], false));
        }

        var items = labels.ToList();
        if (!items.SequenceEqual(Labels))
        {
            Labels = items;
        }

        HelpText = string.Join(", ", items.Select(item => item.Text).Prepend(ValueNames));
    }
}
