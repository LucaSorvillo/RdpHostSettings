using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Settings;

namespace RdpHostSettings.ViewModels;

/// <param name="IsWarning">Da evidenziare: il valore ha qualcosa di insolito.</param>
public sealed record LabelItem(string Text, bool IsWarning)
{
    public static LabelItem Create(ValueLabel label, ValueDescriber values) => new(
        values.LabelName(label),
        label is ValueLabel.NotDefinedByWindows or ValueLabel.RegistryOnly or ValueLabel.ControlledElsewhere);
}

/// <summary>Una riga "prima → dopo" dell'anteprima o dell'esito.</summary>
public sealed record ChangeRow
{
    public required string Title { get; init; }

    public required string Detail { get; init; }

    public required ValueText Before { get; init; }

    public required ValueText After { get; init; }

    public string? Note { get; init; }

    public IReadOnlyList<LabelItem> Labels { get; init; } = [];

    /// <summary>Il preset non tocca questo valore: la riga non ha un "dopo".</summary>
    public bool IsUnmodified { get; init; }

    public ApplyOutcome? Outcome { get; init; }

    public string? OutcomeText { get; init; }

    /// <summary>La riga come la legge l'Assistente vocale.</summary>
    public required string Spoken { get; init; }

    public bool HasOutcome => Outcome is not null;

    public string OutcomeGlyph => Outcome switch
    {
        ApplyOutcome.Applied => "\uE73E",
        ApplyOutcome.Overridden => "\uE7BA",
        ApplyOutcome.Failed => "\uEA39",
        ApplyOutcome.RolledBack => "\uE7A7",
        _ => "\uE738",
    };

    public static ChangeRow Create(ChangeDescription change, AppHost host) => new()
    {
        Title = change.Title,
        Detail = change.Detail,
        Before = change.Before,
        After = change.After,
        Note = change.Note,
        Labels = [.. change.Labels.Select(label => LabelItem.Create(label, host.Values))],
        Spoken = host.Text.Format("Change_Spoken", change.Title, change.Before.Main, change.After.Main),
    };

    public static ChangeRow CreateUnmodified(ValueId id, ValueState state, AppHost host)
    {
        var row = Create(host.Changes.DescribeUnmodified(id, state), host);
        return row with { IsUnmodified = true, Spoken = $"{row.Title}: {row.Before.Main}. {row.After.Main}" };
    }

    public static ChangeRow Create(ApplyRow row, AppHost host)
    {
        var outcome = row.Outcome == ApplyOutcome.Overridden && row.Change is ValueChange
            ? host.Text.Format("Outcome_Overridden", row.Actual?.ToString() ?? host.Text["Value_Absent"])
            : host.Text["Outcome_" + (row.Outcome == ApplyOutcome.Overridden ? ApplyOutcome.Failed : row.Outcome)];
        var change = Create(host.Changes.Describe(row.Change), host);
        return change with { Outcome = row.Outcome, OutcomeText = outcome, Labels = [], Note = null, Spoken = $"{change.Spoken}. {outcome}" };
    }
}
