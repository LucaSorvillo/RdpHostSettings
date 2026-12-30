namespace RdpHostSettings.Core.Backend;

/// <summary>Il PC vero. Costruirlo e leggerlo non cambia nulla.</summary>
public sealed class WindowsBackend : ISystemBackend
{
    public WindowsBackend()
    {
        Registry = new WindowsRegistryStore();
        LocalPolicy = new LocalGroupPolicyStore(Registry);
        RemoteDesktop = new WindowsRemoteDesktopService(Registry);
        Info = new WindowsInfoReader(Registry);
    }

    public IRegistryStore Registry { get; }

    public ILocalPolicyStore LocalPolicy { get; }

    public IRemoteDesktopService RemoteDesktop { get; }

    public ISystemInfoReader Info { get; }

    public IRestartService Restart { get; } = new WindowsRestartService();
}
