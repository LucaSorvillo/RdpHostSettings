using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RdpHostSettings.Core.Catalog;
using RdpHostSettings.Core.Policies;
using RdpHostSettings.Core.Settings;
using RdpHostSettings.Core.Storage;

namespace RdpHostSettings.ViewModels;

/// <summary>Una scheda. Quella senza preset è Custom.</summary>
public sealed partial class PresetCard(Preset? preset, string name, string description) : ObservableObject
{
    public Preset? Preset => preset;

    public string Name => name;

    public string Description => description;

    /// <summary>Corrisponde allo stato attuale del PC.</summary>
    [ObservableProperty]
    public partial bool IsActive { get; set; }
}

public sealed partial class SavedPresetItem(Preset preset, PresetsViewModel owner)
{
    public Preset Preset => preset;

    public string Name => preset.Name;

    public bool CanEdit => owner.CanEdit;

    public IRelayCommand Use => owner.UseCommand;

    public IRelayCommand Rename => owner.RenameCommand;

    public IRelayCommand Export => owner.ExportCommand;

    public IRelayCommand Delete => owner.DeleteCommand;
}

public sealed partial class PresetsViewModel : PageViewModel
{
    private readonly IReadOnlyList<PolicyDefinition> _policies;
    private bool _isCustomChosen;
    private bool _isRefreshing;

    public PresetsViewModel(AppHost host, IShell shell)
        : base(host, shell)
    {
        Cards =
        [
            .. Workspace.Catalog.Presets.Select(preset => new PresetCard(preset, preset.Name, preset.Description.For(Text.Language))),
            new PresetCard(null, PresetStore.CustomName, Text["Presets_CustomDescription"]),
        ];
        _policies = [.. Host.Policies.Policies.Where(policy => policy.Values.Any(id => Workspace.Catalog.Find(id) is not null))];
        SelectedCard = Cards[^1];
        PreviewText = AlignMessage = CurrentCombination = string.Empty;
        Refresh();
    }

    public IReadOnlyList<PresetCard> Cards { get; }

    public ObservableCollection<ChangeRow> Preview { get; } = [];

    public ObservableCollection<SavedPresetItem> Saved { get; } = [];

    [ObservableProperty]
    public partial PresetCard SelectedCard { get; private set; }

    [ObservableProperty]
    public partial string PreviewText { get; private set; }

    [ObservableProperty]
    public partial bool IsCustomSelected { get; private set; }

    [ObservableProperty]
    public partial string CurrentCombination { get; private set; }

    [ObservableProperty]
    public partial bool CanAlign { get; private set; }

    [ObservableProperty]
    public partial string AlignMessage { get; private set; }

    /// <summary>Con Default: ci sono altri criteri RDP configurati, che il preset non tocca.</summary>
    [ObservableProperty]
    public partial bool HasOtherPolicies { get; private set; }

    [ObservableProperty]
    public partial string OtherPolicies { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool ResetOthers { get; set; }

    /// <summary>Sceglie una scheda: mette in sospeso i valori del preset. Custom non cambia nulla da sola.</summary>
    public void Choose(PresetCard card)
    {
        _isCustomChosen = card.Preset is null;
        if (card.Preset is null)
        {
            Refresh();
            return;
        }

        if (ResetOthers)
        {
            ResetOthers = false;
        }

        Workspace.SelectPreset(card.Preset);
    }

    protected override void Refresh()
    {
        _isRefreshing = true;
        var saved = Session.Presets.List();
        var active = Workspace.DetectPreset();
        var chosen = Workspace.DetectPreset(desired: true);
        foreach (var card in Cards)
        {
            card.IsActive = card.Preset?.Id == active?.Id;
        }

        SelectedCard = _isCustomChosen ? Cards[^1] : Cards.First(card => card.Preset?.Id == chosen?.Id);
        IsCustomSelected = SelectedCard.Preset is null;
        CurrentCombination = Workspace.DetectPreset(desired: true, saved) is { } same
            ? Text.Format("Presets_CurrentMatches", same.Name)
            : Text["Presets_CurrentIsCustom"];

        Saved.Clear();
        foreach (var preset in saved)
        {
            Saved.Add(new SavedPresetItem(preset, this));
        }

        RefreshPreview();
        RefreshAlignment();

        var others = SelectedCard.Preset?.Id == SettingsCatalog.DefaultPresetId ? Workspace.GetOtherConfiguredPolicies() : [];
        HasOtherPolicies = others.Count > 0;
        OtherPolicies = string.Join('\n', others.Select(policy => policy.DisplayName));
        ResetOthers = others.Count > 0 && others.SelectMany(policy => policy.Values)
            .Where(id => Workspace.Current.Get(id) != Core.Model.ValueState.Absent)
            .All(Workspace.IsPending);
        _isRefreshing = false;
    }

    partial void OnResetOthersChanged(bool value)
    {
        if (!_isRefreshing)
        {
            Workspace.ResetOtherPolicies(value);
        }
    }

    private void RefreshPreview()
    {
        var changes = Workspace.GetChanges().OfType<ValueChange>()
            .Where(change => Workspace.Catalog.Find(change.Id) is not null)
            .ToList();
        Preview.Clear();
        foreach (var change in changes)
        {
            Preview.Add(ChangeRow.Create(Host.Changes.Describe(change), Host));
        }

        // Il preset lascia com'è qualche valore: va detto, altrimenti sembra una dimenticanza.
        foreach (var (id, value) in SelectedCard.Preset?.Values ?? new Dictionary<Core.Model.ValueId, PresetValue>())
        {
            if (!value.IsModified)
            {
                Preview.Add(ChangeRow.CreateUnmodified(id, Workspace.Current.Get(id), Host));
            }
        }

        PreviewText = changes.Count == 0 ? Text["Presets_NoDifferences"] : Text.Count("Presets_Differences", changes.Count);
    }

    private void RefreshAlignment()
    {
        var count = _policies.Count(policy => Workspace.GetPolicy(policy).Origin == PolicyOrigin.RegistryOnly);
        CanAlign = CanEdit && count > 0;
        AlignMessage = Text.Count("Presets_AlignMessage", count);
    }

    [RelayCommand]
    private void Align() => Workspace.Align(_policies);

    [RelayCommand]
    private async Task SaveCurrentAsync()
    {
        var name = await Shell.AskNameAsync(Text["Presets_SaveTitle"], string.Empty, Text["Presets_Save"], text => Session.Presets.IsNameAvailable(text));
        if (name is not null)
        {
            await SaveFileAsync(() => Session.Presets.Save(name, Workspace.CapturePreset()));
        }
    }

    [RelayCommand]
    private void Use(SavedPresetItem item)
    {
        _isCustomChosen = true;
        Workspace.SelectPreset(item.Preset);
    }

    [RelayCommand]
    private async Task RenameAsync(SavedPresetItem item)
    {
        var name = await Shell.AskNameAsync(
            Text["Presets_RenameTitle"], item.Name, Text["Presets_Save"], text => Session.Presets.IsNameAvailable(text, item.Preset));
        if (name is not null)
        {
            await SaveFileAsync(() => Session.Presets.Rename(item.Preset, name));
        }
    }

    [RelayCommand]
    private async Task ExportAsync(SavedPresetItem item)
    {
        if (await Shell.PickFileToSaveAsync(item.Name) is { } path)
        {
            await SaveFileAsync(() => File.WriteAllText(path, PresetStore.Export(item.Preset)));
        }
    }

    [RelayCommand]
    private async Task DeleteAsync(SavedPresetItem item)
    {
        if (await Shell.ConfirmAsync(Text.Format("Presets_DeleteTitle", item.Name), Text["Presets_DeleteMessage"], Text["Presets_DeleteAccept"]))
        {
            await SaveFileAsync(() => Session.Presets.Delete(item.Preset));
        }
    }

    private async Task SaveFileAsync(Action action)
    {
        try
        {
            action();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            await Shell.ShowMessageAsync(Text["Presets_Title"], Text.Format("Common_Error", error.Message));
        }

        Refresh();
    }
}
