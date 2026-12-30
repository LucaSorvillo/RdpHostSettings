namespace RdpHostSettings.Core.Model;

/// <summary>Percorsi di chiavi sotto HKEY_LOCAL_MACHINE, sempre senza il nome dell'hive e senza barre superflue.</summary>
public static class RegistryPath
{
    private static readonly string[] HivePrefixes = [@"HKEY_LOCAL_MACHINE\", @"HKLM\"];

    /// <summary>Alcuni criteri di Windows scrivono la chiave con una barra finale: qui i percorsi equivalenti diventano uguali.</summary>
    public static string Normalize(string path)
    {
        var text = path.Trim();
        foreach (var prefix in HivePrefixes)
        {
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                text = text[prefix.Length..];
                break;
            }
        }

        return string.Join('\\', text.Split('\\', StringSplitOptions.RemoveEmptyEntries));
    }

    public static string Display(string key) => @"HKLM\" + key;
}
