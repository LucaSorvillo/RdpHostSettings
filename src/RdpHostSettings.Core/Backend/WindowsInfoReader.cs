using System.Runtime.InteropServices;
using System.Security.Principal;
using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Core.Backend;

public sealed partial class WindowsInfoReader(IRegistryStore registry) : ISystemInfoReader
{
    private const string CurrentVersion = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
    private const int FirstWindows11Build = 22000;
    private const int RemoteSessionMetric = 0x1000; // SM_REMOTESESSION

    public SystemInfo Read()
    {
        var build = Environment.OSVersion.Version.Build;
        var name = Text("ProductName") ?? "Windows";
        using var user = WindowsIdentity.GetCurrent();
        return new SystemInfo(
            // Anche in Windows 11 il registro dice ancora "Windows 10".
            build >= FirstWindows11Build ? name.Replace("Windows 10", "Windows 11", StringComparison.Ordinal) : name,
            Text("EditionID") ?? string.Empty,
            Text("DisplayVersion") ?? string.Empty,
            build,
            GetSystemMetrics(RemoteSessionMetric) != 0,
            new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator),
            DateTimeOffset.Now - TimeSpan.FromMilliseconds(Environment.TickCount64));
    }

    private string? Text(string name) => registry.Read(new ValueId(CurrentVersion, name))?.Value as string;

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);
}
