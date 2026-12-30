using System.ComponentModel;
using System.Management;
using System.ServiceProcess;
using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Core.Backend;

/// <summary>Desktop remoto e NLA: lo stato si legge dal registro, le modifiche passano da WMI, che aggiorna anche il firewall.</summary>
public sealed class WindowsRemoteDesktopService(IRegistryStore registry) : IRemoteDesktopService
{
    private const string PolicyKey = @"SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services";
    private const string ServerKey = @"SYSTEM\CurrentControlSet\Control\Terminal Server";
    private const string ConnectionKey = ServerKey + @"\WinStations\RDP-Tcp";
    private const string WmiNamespace = @"root\cimv2\TerminalServices";
    private const int DefaultPort = 3389;

    public RemoteDesktopStatus Read()
    {
        var isDenied = ReadSwitch(ServerKey, "fDenyTSConnections", missing: true, out var isDeniedByPolicy);
        var isNlaRequired = ReadSwitch(ConnectionKey, "UserAuthentication", missing: false, out var isNlaByPolicy);
        var port = registry.Read(new ValueId(ConnectionKey, "PortNumber"))?.Number;
        return new RemoteDesktopStatus(!isDenied, isNlaRequired, (int)(port ?? DefaultPort), ReadServiceState(), isDeniedByPolicy, isNlaByPolicy);
    }

    public void SetEnabled(bool isEnabled) =>
        Invoke("SELECT * FROM Win32_TerminalServiceSetting", "SetAllowTSConnections", isEnabled ? 1u : 0u, 1u);

    public void SetNlaRequired(bool isRequired) =>
        Invoke("SELECT * FROM Win32_TSGeneralSetting WHERE TerminalName = 'RDP-Tcp'", "SetUserAuthenticationRequired", isRequired ? 1u : 0u);

    /// <summary>Un criterio con lo stesso nome, se c'è, vince sull'impostazione.</summary>
    private bool ReadSwitch(string key, string name, bool missing, out bool isByPolicy)
    {
        var policy = registry.Read(new ValueId(PolicyKey, name))?.Number;
        isByPolicy = policy is not null;
        return (policy ?? registry.Read(new ValueId(key, name))?.Number) is { } value ? value != 0 : missing;
    }

    private static ServiceState ReadServiceState()
    {
        using var service = new ServiceController("TermService");
        try
        {
            return service.Status switch
            {
                ServiceControllerStatus.Running => ServiceState.Running,
                ServiceControllerStatus.Stopped => ServiceState.Stopped,
                ServiceControllerStatus.StartPending or ServiceControllerStatus.ContinuePending => ServiceState.Starting,
                ServiceControllerStatus.StopPending => ServiceState.Stopping,
                ServiceControllerStatus.Paused or ServiceControllerStatus.PausePending => ServiceState.Paused,
                _ => ServiceState.Unknown,
            };
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception)
        {
            return ServiceState.Unknown;
        }
    }

    /// <summary>L'unica istanza che corrisponde alla ricerca.</summary>
    internal static ManagementObject Find(string query)
    {
        var scope = new ManagementScope(WmiNamespace, new ConnectionOptions { Authentication = AuthenticationLevel.PacketPrivacy });
        using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(query));
        using var found = searcher.Get();
        return found.Cast<ManagementObject>().Single();
    }

    private static void Invoke(string query, string method, params object[] arguments)
    {
        using var target = Find(query);
        if ((uint)target.InvokeMethod(method, arguments) is not 0 and var code)
        {
            throw new Win32Exception(unchecked((int)code), $"{method}: 0x{code:x8}. {new Win32Exception(unchecked((int)code)).Message}");
        }
    }
}
