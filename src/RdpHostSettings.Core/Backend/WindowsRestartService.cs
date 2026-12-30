using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace RdpHostSettings.Core.Backend;

/// <summary>
/// Riavvia il PC senza forzare nulla: un'app con lavoro non salvato può fermare il riavvio e, se ci sono altri utenti
/// collegati, Windows lo rifiuta.
/// </summary>
public sealed partial class WindowsRestartService : IRestartService
{
    // Da WinReg.h e reason.h: riavvio pianificato per una riconfigurazione del sistema.
    private const uint ShutdownRestart = 0x4;
    private const uint Reason = 0x80000000 | 0x00020000 | 0x00000004;

    private const uint AdjustPrivileges = 0x20;
    private const uint PrivilegeEnabled = 0x2;

    public void Restart()
    {
        EnableShutdownPrivilege();
        if (InitiateShutdown(null, null, 0, ShutdownRestart, Reason) is not 0 and var error)
        {
            throw new Win32Exception((int)error);
        }
    }

    private static void EnableShutdownPrivilege()
    {
        if (!OpenProcessToken(GetCurrentProcess(), AdjustPrivileges, out var token))
        {
            throw new Win32Exception();
        }

        using (token)
        {
            var state = new TokenPrivileges { Count = 1, Attributes = PrivilegeEnabled };
            if (!LookupPrivilegeValue(null, "SeShutdownPrivilege", out state.Id))
            {
                throw new Win32Exception();
            }

            // La funzione riesce anche se il privilegio non c'è: lo dice solo il codice di errore.
            AdjustTokenPrivileges(token, false, state, 0, 0, 0);
            if (Marshal.GetLastPInvokeError() is not 0 and var error)
            {
                throw new Win32Exception(error);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TokenPrivileges
    {
        public uint Count;
        public long Id;
        public uint Attributes;
    }

    [LibraryImport("advapi32.dll", EntryPoint = "InitiateShutdownW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint InitiateShutdown(string? machine, string? message, uint gracePeriod, uint flags, uint reason);

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(nint process, uint access, out SafeAccessTokenHandle token);

    [LibraryImport("advapi32.dll", EntryPoint = "LookupPrivilegeValueW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool LookupPrivilegeValue(string? system, string name, out long id);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AdjustTokenPrivileges(
        SafeAccessTokenHandle token, [MarshalAs(UnmanagedType.Bool)] bool disableAll, in TokenPrivileges state, uint length, nint previous, nint returned);
}
