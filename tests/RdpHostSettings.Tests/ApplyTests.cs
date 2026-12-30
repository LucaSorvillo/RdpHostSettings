using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;
using RdpHostSettings.Core.Settings;
using RdpHostSettings.Core.Simulation;
using RdpHostSettings.Core.Storage;

namespace RdpHostSettings.Tests;

/// <summary>Applicazione, errori a metà e annullamento.</summary>
public class ApplyTests
{
    public static TheoryData<string, string> ScenariosAndPresets
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var scenario in Scenario.BuiltInNames)
            {
                foreach (var preset in TestPc.Catalog.Presets)
                {
                    data.Add(scenario, preset.Id);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ScenariosAndPresets))]
    public async Task After_a_preset_the_values_are_those_of_the_table(string scenario, string presetId)
    {
        var pc = new TestPc(scenario);
        var responsiveness = pc.Backend.Read(new ValueId(TestPc.SystemProfile, "SystemResponsiveness"));
        var isManaged = scenario == "valori-misti"; // qui un dominio impone ImageQuality

        var report = await pc.ApplyPreset(presetId);

        Assert.True(report.IsSuccess);
        foreach (var (id, value) in pc.Preset(presetId).Values)
        {
            var expected = !value.IsModified ? responsiveness
                : isManaged && id.Name == "ImageQuality" ? TestPc.D(3)
                : value.Data;
            Assert.Equal(expected, pc.Backend.Read(id));

            // gpedit mostra lo stesso stato: una voce se il criterio è configurato, nessuna se non lo è.
            if (value.Data is null || TestPc.Policies.IsDefined(id))
            {
                Assert.Equal(value.Data, pc.Backend.LocalEntries.GetValueOrDefault(id)?.Data);
            }
        }

        if (!isManaged)
        {
            Assert.All(report.Rows, row => Assert.Equal(ApplyOutcome.Applied, row.Outcome));
            Assert.Equal(presetId, pc.Workspace.DetectPreset()?.Id);
        }

        Assert.False(pc.Workspace.HasChanges);
    }

    [Theory]
    [InlineData("betterrdp-standard")]
    [InlineData("betterrdp-gaming")]
    public async Task Going_to_a_preset_and_back_to_Default_restores_clean_Windows(string presetId)
    {
        var pc = new TestPc();
        var clean = pc.Dump();

        await pc.ApplyPreset(presetId);
        Assert.True(pc.Backend.KeyExists(TestPc.TermDD));
        await pc.ApplyPreset("default");

        // Anche le chiavi: TermDD non esisteva e non deve restare vuota.
        Assert.Equal(clean, pc.Dump());
    }

    [Fact]
    public async Task Default_removes_what_a_script_wrote_directly_in_the_registry()
    {
        var pc = new TestPc("betterrdp-standard-solo-registro");
        await pc.ApplyPreset("default");

        Assert.Equal("default", pc.Workspace.DetectPreset()?.Id);
        Assert.DoesNotContain(pc.Backend.Values.Keys, id => id.Key == TestPc.TerminalServices || id.Key == TestPc.TermDD);

        // Al primo avvio la chiave c'era: resta, anche se vuota.
        Assert.True(pc.Backend.KeyExists(TestPc.TermDD));
    }

    public static TheoryData<string> CatalogValues => [.. TestPc.Catalog.Settings.Select(setting => setting.Id.Name)];

    [Theory]
    [MemberData(nameof(CatalogValues))]
    public async Task A_failure_anywhere_puts_everything_back(string failing)
    {
        foreach (var scenario in Scenario.BuiltInNames)
        {
            foreach (var preset in TestPc.Catalog.Presets)
            {
                var pc = new TestPc(scenario);
                var before = pc.Dump();
                pc.Workspace.SelectPreset(preset);
                pc.Workspace.ResetOtherPolicies(true);
                pc.Workspace.SetSwitch(RemoteDesktopSwitch.NetworkLevelAuthentication, true);
                var pending = pc.Workspace.GetChanges();

                // Fallisce solo la prima volta: l'annullamento deve poter riscrivere quel valore.
                var failures = 1;
                pc.Backend.FailsOn = id => id.Name == failing && failures-- > 0;
                var report = await pc.Session.ApplyAsync();

                if (report.IsSuccess)
                {
                    Assert.Equal(1, failures); // quel valore non andava scritto direttamente nel registro
                    continue;
                }

                Assert.Null(report.RollbackError);
                Assert.Equal(before, pc.Dump());
                Assert.Equal(failing, Assert.IsType<ValueChange>(Assert.Single(report.Rows, row => row.Outcome == ApplyOutcome.Failed).Change).Id.Name);
                Assert.DoesNotContain(report.Rows, row => row.Outcome == ApplyOutcome.Applied);
                Assert.Equal(pending, pc.Workspace.GetChanges()); // si può riprovare
                Assert.False(pc.Session.IsRestartNeeded);
            }
        }
    }

    [Fact]
    public async Task A_failed_policy_save_is_undone_and_marks_every_policy()
    {
        var pc = new TestPc();
        var before = pc.Dump();
        pc.Workspace.SelectPreset(pc.Preset("betterrdp-standard"));
        pc.Backend.FailsOnPolicySave = true;

        var report = await pc.Session.ApplyAsync();

        Assert.False(report.IsSuccess);
        Assert.NotNull(report.RollbackError); // qui non riesce nemmeno il salvataggio che annulla
        Assert.Equal(before, pc.Dump());
        Assert.All(report.Rows, row => Assert.Equal(
            TestPc.Policies.IsDefined(((ValueChange)row.Change).Id) ? ApplyOutcome.Failed : ApplyOutcome.RolledBack, row.Outcome));
    }

    [Fact]
    public async Task A_failed_switch_undoes_registry_and_policies()
    {
        var pc = new TestPc("betterrdp-gaming");
        var before = pc.Dump();
        pc.Workspace.SelectPreset(pc.Preset("default"));
        pc.Workspace.SetSwitch(RemoteDesktopSwitch.Enabled, false);
        pc.Backend.FailsOnSwitches = true;

        var report = await pc.Session.ApplyAsync();

        Assert.Equal(before, pc.Dump());
        Assert.Equal(ApplyOutcome.Failed, report.Rows[^1].Outcome);
        Assert.All(report.Rows.SkipLast(1), row => Assert.Equal(ApplyOutcome.RolledBack, row.Outcome));
    }

    [Fact]
    public async Task Rows_after_the_failure_are_not_attempted()
    {
        var pc = new TestPc();
        pc.Workspace.SelectPreset(pc.Preset("betterrdp-standard"));
        pc.Backend.FailsOn = id => id.Name == "FlowControlDisable";

        var report = await pc.Session.ApplyAsync();

        Assert.Equal(ApplyOutcome.Failed, Outcome(report, "FlowControlDisable"));
        Assert.Equal(ApplyOutcome.RolledBack, Outcome(report, "GraphicsProfile")); // non è tra i criteri di prova: va solo nel registro
        Assert.Equal(ApplyOutcome.NotAttempted, Outcome(report, "DisableLargeMtu"));
        Assert.Equal(ApplyOutcome.NotAttempted, Outcome(report, "ImageQuality"));
    }

    [Fact]
    public async Task A_value_controlled_elsewhere_is_reported_and_not_insisted_upon()
    {
        var pc = new TestPc("valori-misti");
        pc.Workspace.SetPolicy(TestPc.Policy("TEST_QUALITY"), PolicyState.Enabled, new Dictionary<string, RegistryData?> { ["TEST_QUALITY_LIST"] = TestPc.D(1) });

        var report = await pc.Session.ApplyAsync();

        var row = Assert.Single(report.Rows);
        Assert.Equal((ApplyOutcome.Overridden, TestPc.D(3)), (row.Outcome, row.Actual));
        Assert.False(pc.Workspace.HasChanges);
        Assert.Equal(PolicyOrigin.Overridden, pc.Workspace.GetPolicy(TestPc.Policy("TEST_QUALITY")).Origin);
    }

    [Fact]
    public async Task Policies_missing_from_this_Windows_are_written_only_in_the_registry()
    {
        var pc = new TestPc(policies: PolicyCatalog.Empty);
        await pc.ApplyPreset("betterrdp-gaming");

        Assert.Empty(pc.Backend.LocalEntries);
        Assert.Equal("betterrdp-gaming", pc.Workspace.DetectPreset()?.Id);
        await pc.ApplyPreset("default");
        Assert.Equal("default", pc.Workspace.DetectPreset()?.Id);
    }

    [Fact]
    public void The_engine_refuses_values_outside_the_list()
    {
        var pc = new TestPc();
        var engine = new ApplyEngine(pc.Backend, pc.Workspace.ManagedValues, _ => false);
        var change = new ValueChange(new ValueId(@"SOFTWARE\Altro", "Valore"), ValueState.Absent, ValueState.RegistryOnly(TestPc.D(1)));

        Assert.Throws<InvalidOperationException>(() => engine.Apply([change]));
        Assert.Equal(0, pc.Backend.WriteCount);
    }

    [Fact]
    public async Task Switches_are_applied_through_the_service()
    {
        var pc = new TestPc();
        pc.Workspace.SetSwitch(RemoteDesktopSwitch.Enabled, false);
        pc.Workspace.SetSwitch(RemoteDesktopSwitch.NetworkLevelAuthentication, false);

        var report = await pc.Session.ApplyAsync();

        Assert.Equal([ApplyOutcome.Applied, ApplyOutcome.Applied], report.Rows.Select(row => row.Outcome));
        Assert.False(pc.Workspace.GetSwitch(RemoteDesktopSwitch.Enabled));
        Assert.False(pc.Workspace.GetSwitch(RemoteDesktopSwitch.NetworkLevelAuthentication));
        Assert.False(pc.Session.IsRestartNeeded);
    }

    [Fact]
    public async Task Nothing_is_written_if_the_backup_fails()
    {
        var pc = new TestPc(data: new ReadOnlyDataStore());
        var before = pc.Dump();
        Assert.NotNull(pc.Session.InitialBackupError);
        pc.Workspace.SelectPreset(pc.Preset("betterrdp-standard"));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(pc.Session.ApplyAsync);

        Assert.Equal(before, pc.Dump());
        Assert.Equal(0, pc.Backend.WriteCount);
        Assert.True(pc.Workspace.HasChanges);
    }

    [Theory]
    [InlineData("CoreCountrySpecific", true, ReadOnlyReason.UnsupportedEdition)]
    [InlineData("Professional", false, ReadOnlyReason.NotAdministrator)]
    public async Task Read_only_sessions_cannot_apply(string edition, bool isAdministrator, ReadOnlyReason reason)
    {
        var clean = Scenario.Load(Scenario.DefaultName);
        var pc = new TestPc(new Scenario
        {
            Name = clean.Name,
            System = clean.System with { EditionId = edition, IsAdministrator = isAdministrator },
            RemoteDesktop = clean.RemoteDesktop,
            Keys = clean.Keys,
            Values = clean.Values,
            LocalPolicy = clean.LocalPolicy,
            Managed = clean.Managed,
        });
        pc.Workspace.SelectPreset(pc.Preset("betterrdp-standard"));

        Assert.Equal(reason, pc.Session.ReadOnlyReason);
        await Assert.ThrowsAsync<InvalidOperationException>(pc.Session.ApplyAsync);
        Assert.Equal(0, pc.Backend.WriteCount);
    }

    [Fact]
    public async Task The_restart_is_only_proposed()
    {
        var pc = new TestPc();
        Assert.False(pc.Session.IsRestartNeeded);
        await pc.ApplyPreset("betterrdp-standard");

        Assert.True(pc.Session.IsRestartNeeded);
        Assert.Equal(0, pc.Backend.RestartCount);

        // L'avviso resta anche riaprendo l'app, e sparisce dopo il riavvio.
        Assert.True(new HostSession(pc.Backend, pc.Data, TestPc.Catalog, TestPc.Policies, pc.Time).IsRestartNeeded);
        pc.Time.Advance(TimeSpan.FromMinutes(-1));
        pc.Session.Restart();
        Assert.False(new HostSession(pc.Backend, pc.Data, TestPc.Catalog, TestPc.Policies, pc.Time).IsRestartNeeded);
    }

    [Fact]
    public async Task Aligning_does_not_ask_for_a_restart()
    {
        var pc = new TestPc("betterrdp-standard-solo-registro");
        await pc.ApplyPreset("betterrdp-standard");

        Assert.False(pc.Session.IsRestartNeeded);
        Assert.All(TestPc.Policies.Policies, policy => Assert.NotEqual(PolicyOrigin.RegistryOnly, pc.Workspace.GetPolicy(policy).Origin));
    }

    private static ApplyOutcome Outcome(ApplyReport report, string name) =>
        report.Rows.Single(row => row.Change is ValueChange change && change.Id.Name == name).Outcome;
}
