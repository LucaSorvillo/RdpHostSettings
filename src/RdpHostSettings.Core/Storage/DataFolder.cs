using System.Security.AccessControl;
using System.Security.Principal;

namespace RdpHostSettings.Core.Storage;

/// <summary>Dove l'app tiene backup, combinazioni salvate e impostazioni.</summary>
public static class DataFolder
{
    /// <summary>Il file che l'installer mette accanto all'exe. Senza, l'app è la versione portable.</summary>
    public const string InstalledMarker = "installed.txt";

    public const string InstalledName = "RdpHostSettings";
    public const string PortableName = "RdpHostSettings-data";

    /// <summary>
    /// Proprietario Administrators, nessun permesso ereditato: SYSTEM e Administrators possono tutto, gli altri solo leggere.
    /// </summary>
    internal const string ProtectedAccess = "O:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;0x1200a9;;;BU)";

    /// <exception cref="UntrustedFolderException">La cartella della versione installata non è affidabile.</exception>
    public static IDataStore Open(string appFolder)
    {
        if (!File.Exists(Path.Combine(appFolder, InstalledMarker)))
        {
            return new FileDataStore(Path.Combine(appFolder, PortableName));
        }

        var folder = new DirectoryInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), InstalledName));
        if (!folder.Exists)
        {
            folder.Create(CreateProtectedAccess());
        }

        // Chiunque può creare cartelle in ProgramData: se questa non è di un amministratore, i backup potrebbero essere falsi.
        if (!IsTrusted(folder))
        {
            throw new UntrustedFolderException(folder.FullName);
        }

        return new FileDataStore(folder.FullName);
    }

    internal static DirectorySecurity CreateProtectedAccess()
    {
        var security = new DirectorySecurity();
        security.SetSecurityDescriptorSddlForm(ProtectedAccess);
        return security;
    }

    /// <summary>Una cartella vera, non un collegamento, creata da un amministratore o da Windows.</summary>
    internal static bool IsTrusted(DirectoryInfo folder)
    {
        var owner = folder.GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
        return folder.LinkTarget is null && owner is not null &&
            (owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) || owner.IsWellKnown(WellKnownSidType.LocalSystemSid));
    }
}

/// <summary>La cartella dei dati è di qualcuno che non è un amministratore: i file che contiene non sono affidabili.</summary>
public sealed class UntrustedFolderException(string folder) : Exception(folder)
{
    public string Folder { get; } = folder;
}
