using Microsoft.Win32;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;

namespace RdpHostSettings.Core.Backend;

/// <summary>
/// La sezione computer dei Criteri di gruppo locali aperta per la modifica: Windows la presenta come una chiave di
/// registro e, al salvataggio, ne fa il file Registry.pol.
/// </summary>
internal static class PolicySection
{
    /// <summary>Il dato che gpedit mette accanto al marcatore di eliminazione.</summary>
    private const string DeleteData = " ";

    /// <returns>Vero se nella sezione non resta nulla.</returns>
    public static bool Write(RegistryKey section, IReadOnlyDictionary<ValueId, PolicyEntry?> changes)
    {
        foreach (var (id, entry) in changes)
        {
            Write(section, id, entry);
        }

        return section.SubKeyCount + section.ValueCount == 0;
    }

    private static void Write(RegistryKey section, ValueId id, PolicyEntry? entry)
    {
        var marker = RegistryPolFile.DeletePrefix + id.Name;
        if (entry is null)
        {
            using (var key = section.OpenSubKey(id.Key, writable: true))
            {
                key?.DeleteValue(id.Name, throwOnMissingValue: false);
                key?.DeleteValue(marker, throwOnMissingValue: false);
            }

            DeleteEmptyKeys(section, id.Key);
            return;
        }

        using var target = section.CreateSubKey(id.Key, writable: true);
        if (entry.Data is { } data)
        {
            target.DeleteValue(marker, throwOnMissingValue: false);
            target.SetValue(id.Name, data.ToRegistry(), data.Kind);
        }
        else
        {
            target.DeleteValue(id.Name, throwOnMissingValue: false);
            target.SetValue(marker, DeleteData, RegistryValueKind.String);
        }
    }

    /// <summary>Una chiave vuota finirebbe in Registry.pol e Windows la creerebbe in HKLM.</summary>
    private static void DeleteEmptyKeys(RegistryKey section, string path)
    {
        while (path.Length > 0)
        {
            using (var key = section.OpenSubKey(path))
            {
                if (key is not null && key.SubKeyCount + key.ValueCount > 0)
                {
                    return;
                }
            }

            section.DeleteSubKey(path, throwOnMissingSubKey: false);
            path = path[..Math.Max(path.LastIndexOf('\\'), 0)];
        }
    }
}
