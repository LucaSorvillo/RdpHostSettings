using System.Xml.Linq;
using RdpHostSettings.Core.Storage;

namespace RdpHostSettings.Tests;

public sealed class PackagingTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    /// <summary>App e installer non condividono codice, quindi questi nomi vanno tenuti uguali a mano.</summary>
    [Fact]
    public void The_installer_uses_the_names_the_app_expects()
    {
        var script = File.ReadAllText(Fixture("RdpHostSettings.iss"));

        Assert.Contains($@"#define DataFolder ""{{commonappdata}}\{DataFolder.InstalledName}""", script);
        Assert.Contains($@"Source: ""{DataFolder.InstalledMarker}""; DestDir: ""{{app}}""", script);
    }

    /// <summary>L'errore si vedrebbe solo avviando il portable, che build.ps1 rinomina.</summary>
    [Fact]
    public void The_app_starts_whatever_its_exe_is_called()
    {
        var project = XDocument.Load(Fixture("RdpHostSettings.csproj"));

        Assert.Equal("resources.pri", project.Descendants("ProjectPriFileName").Single().Value);
    }
}
