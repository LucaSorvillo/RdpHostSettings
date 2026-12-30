using System.Runtime.InteropServices;

namespace RdpHostSettings.Core.Backend;

/// <summary>L'oggetto di Windows che apre e salva i Criteri di gruppo, lo stesso che usa gpedit.</summary>
[ComImport]
[Guid("EA502722-A23D-11D1-A7D3-0000F87571E3")]
internal class GroupPolicyObject;

/// <summary>
/// IGroupPolicyObject come è dichiarata in GPEdit.h. Conta l'ordine dei metodi: per questo ci sono anche quelli che
/// l'app non usa, fino all'ultimo che le serve.
/// </summary>
[ComImport]
[Guid("EA502723-A23D-11D1-A7D3-0000F87571E3")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IGroupPolicyObject
{
    void New([MarshalAs(UnmanagedType.LPWStr)] string domainName, [MarshalAs(UnmanagedType.LPWStr)] string displayName, uint flags);

    void OpenDSGPO([MarshalAs(UnmanagedType.LPWStr)] string path, uint flags);

    void OpenLocalMachineGPO(uint flags);

    void OpenRemoteMachineGPO([MarshalAs(UnmanagedType.LPWStr)] string computerName, uint flags);

    void Save([MarshalAs(UnmanagedType.Bool)] bool machine, [MarshalAs(UnmanagedType.Bool)] bool add, in Guid extension, in Guid snapIn);

    void Delete();

    void GetName(nint name, int maxLength);

    void GetDisplayName(nint name, int maxLength);

    void SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name);

    void GetPath(nint path, int maxPath);

    void GetDSPath(uint section, nint path, int maxPath);

    void GetFileSysPath(uint section, nint path, int maxPath);

    /// <param name="key">Da chiudere con RegCloseKey.</param>
    void GetRegistryKey(uint section, out nint key);
}
