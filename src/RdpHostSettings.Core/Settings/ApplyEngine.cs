using RdpHostSettings.Core.Backend;
using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Core.Settings;

public enum ApplyOutcome
{
    Applied,

    /// <summary>Scritto, ma il valore attivo è un altro: lo decide un dominio, MDM o un altro programma.</summary>
    Overridden,

    /// <summary>La scrittura che non è riuscita.</summary>
    Failed,

    /// <summary>Scritto e poi riportato com'era, perché una scrittura successiva non è riuscita.</summary>
    RolledBack,

    NotAttempted,
}

/// <param name="Actual">Il valore attivo riletto dopo la scrittura.</param>
public sealed record ApplyRow(SettingChange Change, ApplyOutcome Outcome, RegistryData? Actual = null);

/// <param name="Error">Che cosa non ha funzionato, oppure null.</param>
/// <param name="RollbackError">Anche l'annullamento non è riuscito: serve ripristinare un backup.</param>
public sealed record ApplyReport(IReadOnlyList<ApplyRow> Rows, Exception? Error, Exception? RollbackError)
{
    public bool IsSuccess => Error is null;
}

/// <summary>
/// Scrive le modifiche sul sistema. Se una scrittura non riesce, annulla quelle già fatte in ordine inverso.
/// </summary>
/// <param name="managed">I soli valori che si possono scrivere.</param>
/// <param name="mayDeleteKey">Dice se una chiave rimasta vuota si può eliminare, cioè se secondo il backup prima non esisteva.</param>
public sealed class ApplyEngine(ISystemBackend backend, IReadOnlySet<ValueId> managed, Func<string, bool> mayDeleteKey)
{
    public ApplyReport Apply(IReadOnlyList<SettingChange> changes)
    {
        foreach (var change in changes.OfType<ValueChange>())
        {
            if (!managed.Contains(change.Id))
            {
                throw new InvalidOperationException($"{change.Id} non è tra i valori gestiti dall'app.");
            }
        }

        var operation = new Operation(backend, mayDeleteKey);
        try
        {
            // Prima i valori che stanno solo nel registro, poi i criteri con un solo salvataggio. Gli interruttori per
            // ultimi: se si spegne Desktop remoto, il resto è già al suo posto.
            operation.WriteRegistryValues([.. changes.OfType<ValueChange>().Where(change => !UsesLocalPolicy(change))]);
            operation.WritePolicies([.. changes.OfType<ValueChange>().Where(UsesLocalPolicy)]);
            operation.WriteSwitches([.. changes.OfType<SwitchChange>()]);
        }
        catch (Exception error)
        {
            var rollbackError = operation.RollBack();
            return new ApplyReport([.. changes.Select(change => new ApplyRow(change, operation.OutcomeOf(change)))], error, rollbackError);
        }

        return new ApplyReport([.. changes.Select(Verify)], null, null);
    }

    private static bool UsesLocalPolicy(ValueChange change) => change.Before.Local is not null || change.After.Local is not null;

    private ApplyRow Verify(SettingChange change)
    {
        if (change is ValueChange value)
        {
            var actual = backend.Registry.Read(value.Id);
            return new ApplyRow(change, Equals(actual, value.After.Effective) ? ApplyOutcome.Applied : ApplyOutcome.Overridden, actual);
        }

        var status = backend.RemoteDesktop.Read();
        var wanted = (SwitchChange)change;
        var isOn = wanted.Switch == RemoteDesktopSwitch.Enabled ? status.IsEnabled : status.IsNlaRequired;
        return new ApplyRow(change, isOn == wanted.After ? ApplyOutcome.Applied : ApplyOutcome.Overridden);
    }

    /// <summary>Le scritture di un solo Applica, con quello che serve per annullarle.</summary>
    private sealed class Operation(ISystemBackend backend, Func<string, bool> mayDeleteKey)
    {
        private readonly Stack<Action> _undo = [];
        private readonly HashSet<SettingChange> _done = [];
        private IReadOnlyList<SettingChange> _current = [];

        public void WriteRegistryValues(IReadOnlyList<ValueChange> changes)
        {
            foreach (var change in changes)
            {
                _current = [change];
                _undo.Push(RestoreRegistry(change.Id));
                Set(change.Id, change.After.Effective);
                CleanUpKey(change);
                _done.Add(change);
            }
        }

        public void WritePolicies(IReadOnlyList<ValueChange> changes)
        {
            if (changes.Count == 0)
            {
                return;
            }

            // I valori attivi si annullano per ultimi, quando i Criteri di gruppo locali sono già tornati com'erano.
            foreach (var change in changes)
            {
                _undo.Push(RestoreRegistry(change.Id));
            }

            _current = changes;
            var before = backend.LocalPolicy.Read();
            _undo.Push(() => backend.LocalPolicy.Apply(changes.ToDictionary(change => change.Id, change => before.GetValueOrDefault(change.Id))));
            backend.LocalPolicy.Apply(changes.ToDictionary(change => change.Id, change => change.After.Local));
            _done.UnionWith(changes);

            foreach (var change in changes)
            {
                _current = [change];
                CompletePolicy(change);
            }
        }

        /// <summary>
        /// Di solito basta l'aggiornamento dei criteri. Restano da sistemare a mano i valori lasciati da uno script, che
        /// Windows non toglie, e quelli di un backup in cui il registro era diverso dai criteri locali.
        /// </summary>
        private void CompletePolicy(ValueChange change)
        {
            // Se il valore attivo non viene dai criteri locali lo impone qualcun altro, per esempio un dominio: resta com'è.
            var actual = backend.Registry.Read(change.Id);
            var isForeign = change.After.Local is { } entry
                ? !Equals(actual, entry.Data)
                : actual is not null && !Equals(actual, change.Before.Local?.Data);
            if (!isForeign || change.After is { Local: null, Effective: not null })
            {
                Set(change.Id, change.After.Effective);
            }

            if (change.After.Local is null)
            {
                CleanUpKey(change);
            }
        }

        public void WriteSwitches(IReadOnlyList<SwitchChange> changes)
        {
            foreach (var change in changes)
            {
                _current = [change];
                _undo.Push(() => Set(change.Switch, change.Before));
                Set(change.Switch, change.After);
                _done.Add(change);
            }
        }

        public ApplyOutcome OutcomeOf(SettingChange change) =>
            _current.Contains(change) ? ApplyOutcome.Failed
            : _done.Contains(change) ? ApplyOutcome.RolledBack
            : ApplyOutcome.NotAttempted;

        public Exception? RollBack()
        {
            var errors = new List<Exception>();
            while (_undo.TryPop(out var action))
            {
                try
                {
                    action();
                }
                catch (Exception error)
                {
                    errors.Add(error);
                }
            }

            return errors.Count == 0 ? null : new AggregateException(errors);
        }

        /// <summary>L'azione che riporta un valore, e la sua chiave, a com'è adesso.</summary>
        private Action RestoreRegistry(ValueId id)
        {
            var keyExisted = backend.Registry.KeyExists(id.Key);
            var data = backend.Registry.Read(id);
            return () =>
            {
                Set(id, data);
                if (!keyExisted)
                {
                    backend.Registry.DeleteKeyIfEmpty(id.Key);
                }
            };
        }

        private void Set(ValueId id, RegistryData? data)
        {
            if (Equals(backend.Registry.Read(id), data))
            {
                return;
            }

            if (data is null)
            {
                backend.Registry.Delete(id);
            }
            else
            {
                backend.Registry.Write(id, data);
            }
        }

        private void Set(RemoteDesktopSwitch name, bool value)
        {
            if (name == RemoteDesktopSwitch.Enabled)
            {
                backend.RemoteDesktop.SetEnabled(value);
            }
            else
            {
                backend.RemoteDesktop.SetNlaRequired(value);
            }
        }

        private void CleanUpKey(ValueChange change)
        {
            if (change.After.Effective is null && mayDeleteKey(change.Id.Key))
            {
                backend.Registry.DeleteKeyIfEmpty(change.Id.Key);
            }
        }
    }
}
