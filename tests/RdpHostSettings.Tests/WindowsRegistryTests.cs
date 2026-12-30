using Microsoft.Win32;
using RdpHostSettings.Core.Backend;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;
using RdpHostSettings.Core.Settings;
using RdpHostSettings.Core.Simulation;
using RdpHostSettings.Core.Storage;

namespace RdpHostSettings.Tests;

/// <summary>Le scritture vere, fatte solo sotto la chiave temporanea di <see cref="TestRegistry"/>. Un test alla volta.</summary>
[Collection("Registro")]
public class WindowsRegistryTests
{
    private static readonly ValueId Sample = new(@"SOFTWARE\Prova\Sotto", "Valore");

    public static TheoryData<string> Scenarios => [.. Scenario.BuiltInNames];

    [Fact]
    public void Every_type_is_read_back_as_written()
    {
        using var pc = new TestRegistry();
        RegistryData[] samples =
        [
            TestPc.D(0), TestPc.D(60), TestPc.D(uint.MaxValue), RegistryData.QWord(ulong.MaxValue),
            RegistryData.Text(string.Empty), RegistryData.Text("perché no"), RegistryData.Text(@"%SystemRoot%\prova", expandable: true),
            RegistryData.MultiText(["uno", "due"]), RegistryData.Binary([1, 2, 255]),
        ];

        Assert.All(samples, data =>
        {
            pc.Machine.Write(Sample, data);
            Assert.Equal(data, pc.Machine.Read(Sample));
        });
    }

    [Fact]
    public void Deleting_leaves_the_value_absent_and_not_zero()
    {
        using var pc = new TestRegistry();
        Assert.Null(pc.Machine.Read(Sample));
        pc.Machine.Delete(Sample); // la chiave non c'è: non è un errore
        Assert.False(pc.Machine.KeyExists(Sample.Key));

        pc.Machine.Write(Sample, TestPc.D(0));
        pc.Machine.Delete(Sample);
        Assert.Null(pc.Machine.Read(Sample));
        Assert.True(pc.Machine.KeyExists(Sample.Key));
    }

    [Fact]
    public void Only_empty_keys_are_deleted()
    {
        using var pc = new TestRegistry();
        Assert.False(pc.Machine.DeleteKeyIfEmpty(Sample.Key));

        pc.Machine.Write(Sample, TestPc.D(1));
        Assert.False(pc.Machine.DeleteKeyIfEmpty(Sample.Key)); // contiene un valore
        Assert.False(pc.Machine.DeleteKeyIfEmpty(@"SOFTWARE\Prova")); // contiene una chiave
        Assert.Equal(TestPc.D(1), pc.Machine.Read(Sample));

        pc.Machine.Delete(Sample);
        Assert.True(pc.Machine.DeleteKeyIfEmpty(Sample.Key));
        Assert.False(pc.Machine.KeyExists(Sample.Key));
        Assert.True(pc.Machine.KeyExists(@"SOFTWARE\Prova"));
    }

    [Fact]
    public void The_policy_section_has_the_three_states_of_gpedit()
    {
        using var pc = new TestRegistry();
        var id = TestPc.Ts("ImageQuality");
        bool Write(PolicyEntry? entry) => PolicySection.Write(pc.Section, new Dictionary<ValueId, PolicyEntry?> { [id] = entry });
        List<(string, string, string)> Content() => [.. TestRegistry.Values(pc.Section, string.Empty).Select(value => (value.Key, value.Name, value.Data.TypeName + value.Data))];

        Assert.False(Write(new PolicyEntry(TestPc.D(3))));
        Assert.Equal([(TestPc.TerminalServices, "ImageQuality", "REG_DWORD0x00000003 (3)")], Content());

        // Disattivata: il valore lascia il posto al marcatore, e viceversa.
        Assert.False(Write(PolicyEntry.Delete));
        Assert.Equal([(TestPc.TerminalServices, "**del.ImageQuality", "REG_SZ ")], Content());
        Assert.False(Write(new PolicyEntry(TestPc.D(1))));
        Assert.Equal([(TestPc.TerminalServices, "ImageQuality", "REG_DWORD0x00000001 (1)")], Content());

        // Non configurata: non resta nemmeno la chiave, e la sezione è vuota.
        Assert.True(Write(null));
        Assert.Empty(pc.Section.GetSubKeyNames());
        Assert.True(Write(null));
    }

    [Fact]
    public void Clearing_a_policy_leaves_the_others_alone()
    {
        using var pc = new TestRegistry();
        var other = new ValueId(@"SOFTWARE\Policies\Altro", "Valore");
        PolicySection.Write(pc.Section, new Dictionary<ValueId, PolicyEntry?>
        {
            [other] = new PolicyEntry(TestPc.D(7)),
            [TestPc.Ts("ImageQuality")] = new PolicyEntry(TestPc.D(1)),
            [TestPc.Ts("MaxMonitors")] = PolicyEntry.Delete,
        });

        Assert.False(PolicySection.Write(pc.Section, new Dictionary<ValueId, PolicyEntry?> { [TestPc.Ts("ImageQuality")] = null, [TestPc.Ts("MaxMonitors")] = null }));
        Assert.Equal((other.Key, "Valore"), TestRegistry.Values(pc.Section, string.Empty).Select(value => (value.Key, value.Name)).Single());
    }

    /// <summary>Il percorso completo: i due preset BetterRDP, Default e il ripristino dello stato iniziale.</summary>
    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task Presets_and_restore_work_on_the_registry(string scenario)
    {
        using var pc = new TestRegistry(scenario);
        var session = new HostSession(pc, new MemoryDataStore(), TestPc.Catalog, TestPc.Policies);
        var initial = pc.Dump();
        var responsiveness = new ValueId(TestPc.SystemProfile, "SystemResponsiveness");

        foreach (var presetId in new[] { "betterrdp-standard", "betterrdp-gaming", "default" })
        {
            var before = pc.Machine.Read(responsiveness);
            session.Workspace.SelectPreset(TestPc.Catalog.GetPreset(presetId));
            var report = await session.ApplyAsync();

            Assert.True(report.IsSuccess, report.Error?.ToString());
            Assert.All(report.Rows, row => Assert.Equal(ApplyOutcome.Applied, row.Outcome));
            Assert.All(TestPc.Catalog.GetPreset(presetId).Values, value =>
                Assert.Equal(value.Value.IsModified ? value.Value.Data : before, pc.Machine.Read(value.Key)));
            Assert.Equal(presetId, session.Workspace.DetectPreset()?.Id);
        }

        // Dopo Default i 21 valori sono quelli di Windows pulito, valori assenti compresi.
        var clean = Scenario.Load("windows-pulito");
        Assert.All(TestPc.Catalog.Settings, setting => Assert.Equal(clean.Values.GetValueOrDefault(setting.Id), pc.Machine.Read(setting.Id)));
        Assert.DoesNotContain(pc.Read().Keys, id => TestPc.Catalog.Find(id) is not null);

        session.SelectBackup(session.Backups.Initial!);
        if (session.Workspace.HasChanges)
        {
            Assert.True((await session.ApplyAsync()).IsSuccess);
        }

        Assert.Equal(initial, pc.Dump());
    }

    [Theory]
    [InlineData(TestPc.TermDD, "FlowControlDisable")]
    [InlineData(TestPc.Lanman, "DisableLargeMtu")]
    public async Task A_failed_write_puts_the_registry_back(string key, string name)
    {
        using var pc = new TestRegistry("valori-misti") { FailsOn = new ValueId(key, name) };
        var session = new HostSession(pc, new MemoryDataStore(), TestPc.Catalog, TestPc.Policies);
        var initial = pc.Dump();

        session.Workspace.SelectPreset(TestPc.Catalog.GetPreset("betterrdp-standard"));
        var report = await session.ApplyAsync();

        Assert.IsType<UnauthorizedAccessException>(report.Error);
        Assert.Null(report.RollbackError);
        Assert.Equal(initial, pc.Dump());
        Assert.True(session.Workspace.HasChanges); // restano in sospeso, per riprovare
    }

    [Fact]
    public void A_policy_wins_over_the_Remote_Desktop_settings()
    {
        const string server = @"SYSTEM\CurrentControlSet\Control\Terminal Server";
        using var pc = new TestRegistry();
        var service = new WindowsRemoteDesktopService(pc.Machine);
        void Write(string key, string name, uint value) => pc.Machine.Write(new ValueId(key, name), TestPc.D(value));

        // Se i valori mancano Desktop remoto è spento e la porta è quella solita.
        Assert.Equal((false, false, 3389, false, false), Read());

        Write(server, "fDenyTSConnections", 0);
        Write(TestPc.RdpTcp, "UserAuthentication", 1);
        Write(TestPc.RdpTcp, "PortNumber", 3390);
        Assert.Equal((true, true, 3390, false, false), Read());

        Write(TestPc.TerminalServices, "fDenyTSConnections", 1);
        Write(TestPc.TerminalServices, "UserAuthentication", 0);
        Assert.Equal((false, false, 3390, true, true), Read());

        (bool, bool, int, bool, bool) Read()
        {
            var status = service.Read();
            return (status.IsEnabled, status.IsNlaRequired, status.Port, status.IsEnabledByPolicy, status.IsNlaByPolicy);
        }
    }

    [Fact]
    public void The_edition_is_read_from_the_registry()
    {
        using var pc = new TestRegistry();
        void Write(string name, string value) => pc.Machine.Write(new ValueId(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", name), RegistryData.Text(value));
        Write("ProductName", "Windows 10 Home");
        Write("EditionID", "Core");
        Write("DisplayVersion", "26H2");

        var system = new WindowsInfoReader(pc.Machine).Read();
        Assert.Equal(system.Build >= 22000 ? "Windows 11 Home" : "Windows 10 Home", system.ProductName);
        Assert.Equal(("Core", "26H2"), (system.EditionId, system.Version));
        Assert.False(system.CanHostRemoteDesktop);
    }

    [Fact]
    public void The_temporary_key_disappears()
    {
        new TestRegistry("betterrdp-gaming").Dispose();
        using var root = Registry.CurrentUser.OpenSubKey(TestRegistry.Root);
        Assert.Null(root);
    }
}
