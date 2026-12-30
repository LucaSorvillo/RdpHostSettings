using Microsoft.Win32;
using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Core.Backend;

/// <summary>Il registro di Windows, vista a 64 bit.</summary>
public sealed class WindowsRegistryStore : IRegistryStore
{
    private readonly RegistryHive _hive;
    private readonly string _prefix;

    public WindowsRegistryStore()
        : this(RegistryHive.LocalMachine, string.Empty)
    {
    }

    /// <summary>Per i test: gli stessi percorsi, ma sotto una chiave temporanea.</summary>
    internal WindowsRegistryStore(RegistryHive hive, string root)
    {
        _hive = hive;
        _prefix = root.Length == 0 ? string.Empty : root + "\\";
    }

    public bool KeyExists(string key)
    {
        using var opened = Open(key, writable: false);
        return opened is not null;
    }

    public RegistryData? Read(ValueId id)
    {
        using var key = Open(id.Key, writable: false);
        return key?.GetValue(id.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is { } value
            ? RegistryData.FromRegistry(value, key.GetValueKind(id.Name))
            : null;
    }

    public void Write(ValueId id, RegistryData data)
    {
        using var root = OpenRoot();
        using var key = root.CreateSubKey(_prefix + id.Key, writable: true);
        key.SetValue(id.Name, data.ToRegistry(), data.Kind);
    }

    public void Delete(ValueId id)
    {
        using var key = Open(id.Key, writable: true);
        key?.DeleteValue(id.Name, throwOnMissingValue: false);
    }

    public bool DeleteKeyIfEmpty(string key)
    {
        using (var opened = Open(key, writable: false))
        {
            if (opened is null || opened.ValueCount + opened.SubKeyCount > 0)
            {
                return false;
            }
        }

        using var root = OpenRoot();
        root.DeleteSubKey(_prefix + key, throwOnMissingSubKey: false);
        return true;
    }

    private RegistryKey OpenRoot() => RegistryKey.OpenBaseKey(_hive, RegistryView.Registry64);

    private RegistryKey? Open(string key, bool writable)
    {
        using var root = OpenRoot();
        return root.OpenSubKey(_prefix + key, writable);
    }
}
