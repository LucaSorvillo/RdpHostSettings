using Microsoft.Win32;
using RdpHostSettings.Core.Backend;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;
using RdpHostSettings.Core.Simulation;

namespace RdpHostSettings.Tests;

/// <summary>
/// Il registro vero, ma sotto una chiave temporanea in HKCU che fa le veci di HKLM: è l'unico punto del PC in cui i test
/// scrivono, e alla fine sparisce. Anche la sezione dei Criteri di gruppo è una chiave temporanea.
/// </summary>
internal sealed class TestRegistry : ISystemBackend, ILocalPolicyStore, IDisposable
{
    public const string Root = @"Software\RdpHostSettings.Tests";

    private readonly string _path = $@"{Root}\{Guid.NewGuid():N}";
    private readonly SimulatedBackend _simulated;

    public TestRegistry(string scenario = Scenario.DefaultName)
    {
        var data = Scenario.Load(scenario);
        _simulated = new SimulatedBackend(data);
        Machine = new WindowsRegistryStore(RegistryHive.CurrentUser, _path + @"\HKLM");
        Section = Registry.CurrentUser.CreateSubKey(_path + @"\GPO", writable: true);
        foreach (var key in data.Keys)
        {
            Registry.CurrentUser.CreateSubKey($@"{_path}\HKLM\{key}").Dispose();
        }

        foreach (var (id, value) in data.Values)
        {
            Machine.Write(id, value);
        }

        PolicySection.Write(Section, data.LocalPolicy.ToDictionary(entry => entry.Key, entry => (PolicyEntry?)entry.Value));
    }

    public WindowsRegistryStore Machine { get; }

    /// <summary>La sezione computer dei Criteri di gruppo locali, come la presenta IGroupPolicyObject.</summary>
    public RegistryKey Section { get; }

    /// <summary>Per provare gli errori: la scrittura di questo valore non riesce.</summary>
    public ValueId? FailsOn { get; set; }

    IRegistryStore ISystemBackend.Registry => new Failing(this);

    ILocalPolicyStore ISystemBackend.LocalPolicy => this;

    IRemoteDesktopService ISystemBackend.RemoteDesktop => _simulated;

    ISystemInfoReader ISystemBackend.Info => _simulated;

    IRestartService ISystemBackend.Restart => _simulated;

    public IReadOnlyDictionary<ValueId, PolicyEntry> Read()
    {
        var entries = new Dictionary<ValueId, PolicyEntry>();
        foreach (var (key, name, data) in Values(Section, string.Empty))
        {
            var isMarker = name.StartsWith(RegistryPolFile.DeletePrefix, StringComparison.OrdinalIgnoreCase);
            entries[new ValueId(key, isMarker ? name[RegistryPolFile.DeletePrefix.Length..] : name)] = isMarker ? PolicyEntry.Delete : new PolicyEntry(data);
        }

        return entries;
    }

    /// <summary>Come fa Windows: toglie i valori scritti dai criteri di prima e scrive quelli di adesso.</summary>
    public void Apply(IReadOnlyDictionary<ValueId, PolicyEntry?> changes)
    {
        var before = Read();
        PolicySection.Write(Section, changes);
        foreach (var id in before.Keys)
        {
            Machine.Delete(id);
        }

        foreach (var (id, entry) in Read())
        {
            if (entry.Data is { } data)
            {
                Machine.Write(id, data);
            }
            else
            {
                Machine.Delete(id);
            }
        }
    }

    /// <summary>Tutte le chiavi e tutti i valori, per confrontare prima e dopo.</summary>
    public string Dump()
    {
        using var root = Registry.CurrentUser.OpenSubKey(_path)!;
        return string.Join('\n', Keys(root, string.Empty).Concat(Values(root, string.Empty).Select(value => $"{value.Key} | {value.Name} = {value.Data.TypeName} {value.Data}"))
            .Order(StringComparer.OrdinalIgnoreCase));
    }

    public void Dispose()
    {
        Section.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_path, throwOnMissingSubKey: false);
        using (var root = Registry.CurrentUser.OpenSubKey(Root))
        {
            if (root is null || root.SubKeyCount + root.ValueCount > 0)
            {
                return;
            }
        }

        Registry.CurrentUser.DeleteSubKey(Root, throwOnMissingSubKey: false);
    }

    internal static IEnumerable<(string Key, string Name, RegistryData Data)> Values(RegistryKey key, string path)
    {
        foreach (var name in key.GetValueNames())
        {
            yield return (path, name, RegistryData.FromRegistry(key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames)!, key.GetValueKind(name)));
        }

        foreach (var child in key.GetSubKeyNames())
        {
            using var opened = key.OpenSubKey(child)!;
            foreach (var value in Values(opened, path.Length == 0 ? child : $@"{path}\{child}"))
            {
                yield return value;
            }
        }
    }

    private static IEnumerable<string> Keys(RegistryKey key, string path)
    {
        yield return path;
        foreach (var child in key.GetSubKeyNames())
        {
            using var opened = key.OpenSubKey(child)!;
            foreach (var name in Keys(opened, path.Length == 0 ? child : $@"{path}\{child}"))
            {
                yield return name;
            }
        }
    }

    private sealed class Failing(TestRegistry owner) : IRegistryStore
    {
        public bool KeyExists(string key) => owner.Machine.KeyExists(key);

        public RegistryData? Read(ValueId id) => owner.Machine.Read(id);

        public void Write(ValueId id, RegistryData data)
        {
            if (owner.FailsOn == id)
            {
                throw new UnauthorizedAccessException("Accesso negato di prova.");
            }

            owner.Machine.Write(id, data);
        }

        public void Delete(ValueId id) => owner.Machine.Delete(id);

        public bool DeleteKeyIfEmpty(string key) => owner.Machine.DeleteKeyIfEmpty(key);
    }
}
