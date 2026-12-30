using RdpHostSettings.Core.Backend;
using RdpHostSettings.Core.Catalog;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;
using RdpHostSettings.Core.Settings;
using RdpHostSettings.Core.Storage;

namespace RdpHostSettings.Tests;

/// <summary>Test facoltativi: leggono (e basta) lo stato del PC su cui girano, con lo stesso codice dell'app.</summary>
public class RealSystemTests
{
    [RealFilesFact]
    public void The_state_of_the_PC_can_be_read()
    {
        var policies = PolicyCatalogReader.Read(PolicyCatalogReader.DefaultFolder, "en-US");
        var workspace = new SettingsWorkspace(TestPc.Catalog, policies, new WindowsBackend());
        var system = workspace.Current.System;

        Assert.Equal(Environment.OSVersion.Version.Build, system.Build);
        Assert.StartsWith("Windows", system.ProductName);
        Assert.NotEmpty(system.EditionId);
        Assert.InRange(system.LastBoot, DateTimeOffset.Now.AddYears(-5), DateTimeOffset.Now);
        Assert.InRange(workspace.Current.RemoteDesktop.Port, 1, 65535);
        Assert.NotEqual(ServiceState.Unknown, workspace.Current.RemoteDesktop.ServiceState);
        Assert.False(workspace.HasChanges);
    }

    /// <summary>L'app legge Desktop remoto e NLA dal registro ma li cambia con WMI: devono dire la stessa cosa.</summary>
    [RealFilesFact]
    public void WMI_agrees_with_the_registry()
    {
        var status = new WindowsBackend().RemoteDesktop.Read();
        using var server = WindowsRemoteDesktopService.Find("SELECT * FROM Win32_TerminalServiceSetting");
        using var connection = WindowsRemoteDesktopService.Find("SELECT * FROM Win32_TSGeneralSetting WHERE TerminalName = 'RDP-Tcp'");

        Assert.Equal(status.IsEnabled, (uint)server["AllowTSConnections"] == 1);
        Assert.Equal(status.IsNlaRequired, (uint)connection["UserAuthenticationRequired"] == 1);

        // I metodi che l'app chiama esistono, con questi parametri. Qui non vengono chiamati.
        Assert.NotNull(server.GetMethodParameters("SetAllowTSConnections").Properties["AllowTSConnections"]);
        Assert.NotNull(server.GetMethodParameters("SetAllowTSConnections").Properties["ModifyFirewallException"]);
        Assert.NotNull(connection.GetMethodParameters("SetUserAuthenticationRequired").Properties["UserAuthenticationRequired"]);
    }

    /// <summary>
    /// L'app legge i criteri locali da Registry.pol ma li scrive con IGroupPolicyObject. Qui l'interfaccia si apre in sola
    /// lettura e non si salva nulla: se vede gli stessi criteri, la sua dichiarazione è giusta.
    /// </summary>
    [RealFilesFact]
    public void The_policy_object_of_gpedit_sees_the_same_policies()
    {
        var file = new LocalGroupPolicyStore(new WindowsRegistryStore()).Read();
        var seen = new Dictionary<ValueId, PolicyEntry>();
        LocalGroupPolicyStore.InspectReadOnly(section =>
        {
            foreach (var (key, name, data) in TestRegistry.Values(section, string.Empty))
            {
                var isMarker = name.StartsWith(RegistryPolFile.DeletePrefix, StringComparison.OrdinalIgnoreCase);
                seen[new ValueId(key, isMarker ? name[RegistryPolFile.DeletePrefix.Length..] : name)] = isMarker ? PolicyEntry.Delete : new PolicyEntry(data);
            }
        });

        Assert.Equal(file.OrderBy(entry => entry.Key.ToString()), seen.OrderBy(entry => entry.Key.ToString()));
    }

    [Fact]
    public void The_portable_version_keeps_its_data_next_to_the_app()
    {
        var folder = Directory.CreateTempSubdirectory("RdpHostSettings.Tests");
        try
        {
            var data = DataFolder.Open(folder.FullName);
            Assert.Equal(Path.Combine(folder.FullName, DataFolder.PortableName), data.Location);
            Assert.False(Directory.Exists(data.Location)); // nasce con il primo file
            data.Write(Path.Combine("backups", "prova.json"), "{}");
            Assert.Equal([Path.Combine("backups", "prova.json")], data.List("backups"));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void The_data_of_the_installed_version_can_be_changed_only_by_administrators()
    {
        var access = DataFolder.CreateProtectedAccess();
        Assert.True(access.AreAccessRulesProtected);
        Assert.Equal(DataFolder.ProtectedAccess, access.GetSecurityDescriptorSddlForm(System.Security.AccessControl.AccessControlSections.All));

        // La cartella Windows è di TrustedInstaller, quella temporanea dell'utente: nessuna delle due è dell'app.
        Assert.False(DataFolder.IsTrusted(new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.Windows))));
        Assert.True(DataFolder.IsTrusted(new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData))));
    }
}
