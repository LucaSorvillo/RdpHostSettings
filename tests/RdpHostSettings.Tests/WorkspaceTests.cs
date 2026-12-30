using RdpHostSettings.Core.Catalog;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;
using RdpHostSettings.Core.Settings;

namespace RdpHostSettings.Tests;

/// <summary>Riconoscimento del preset e differenze.</summary>
public class WorkspaceTests
{
    [Theory]
    [InlineData("windows-pulito", "default")]
    [InlineData("betterrdp-standard-solo-registro", "betterrdp-standard")]
    [InlineData("betterrdp-gaming", "betterrdp-gaming")]
    [InlineData("valori-misti", null)]
    public void The_active_preset_is_recognized(string scenario, string? expected) =>
        Assert.Equal(expected, new TestPc(scenario).Workspace.DetectPreset()?.Id);

    [Theory]
    [InlineData(0u)]
    [InlineData(20u)]
    [InlineData(null)]
    public void Gaming_ignores_SystemResponsiveness(uint? number)
    {
        var pc = new TestPc("betterrdp-gaming");
        pc.Workspace.SetRegistryValue(new ValueId(TestPc.SystemProfile, "SystemResponsiveness"), number is { } value ? TestPc.D(value) : null);

        Assert.Equal("betterrdp-gaming", pc.Workspace.DetectPreset(desired: true)?.Id);
    }

    [Fact]
    public void A_disabled_policy_is_not_the_default_state()
    {
        // In gpedit è "Disattivata" anche se nel registro non c'è nulla.
        var pc = new TestPc();
        pc.Workspace.SetPolicy(TestPc.Policy("TEST_QUALITY"), PolicyState.Disabled);

        Assert.Null(pc.Workspace.DetectPreset(desired: true));
        Assert.Equal("default", pc.Workspace.DetectPreset()?.Id);
    }

    [Fact]
    public void Changing_one_value_by_hand_makes_the_preset_custom()
    {
        var pc = new TestPc("betterrdp-gaming");
        pc.Workspace.SetRegistryValue(new ValueId(TestPc.WinStations, "DWMFRAMEINTERVAL"), TestPc.D(15));
        Assert.Null(pc.Workspace.DetectPreset(desired: true));

        var saved = pc.Session.Presets.Save("Il mio", pc.Workspace.CapturePreset());
        Assert.Equal(saved.Id, pc.Workspace.DetectPreset(desired: true, saved: pc.Session.Presets.List())?.Id);
    }

    [Fact]
    public void Nothing_is_written_while_changes_are_pending()
    {
        var pc = new TestPc();
        var before = pc.Dump();

        pc.Workspace.SelectPreset(pc.Preset("betterrdp-standard"));
        pc.Workspace.SetSwitch(RemoteDesktopSwitch.Enabled, false);
        pc.Workspace.SetPolicy(TestPc.Policy("TS_MAXMONITOR"), PolicyState.Disabled);

        Assert.True(pc.Workspace.HasChanges);
        Assert.Equal(before, pc.Dump());
        Assert.Equal(0, pc.Backend.WriteCount);
    }

    [Fact]
    public void Differences_from_clean_Windows_are_the_21_values_of_the_preset()
    {
        var pc = new TestPc();
        pc.Workspace.SelectPreset(pc.Preset("betterrdp-standard"));

        var changes = pc.Workspace.GetChanges().Cast<ValueChange>().ToList();

        // Nell'ordine delle tabelle, con il valore di prima e quello di dopo.
        Assert.Equal(TestPc.Catalog.Settings.Select(setting => setting.Id), changes.Select(change => change.Id));
        Assert.All(changes, change =>
        {
            Assert.Equal(TestPc.Catalog.Find(change.Id)!.Default, change.Before.Effective);
            Assert.Equal(pc.Preset("betterrdp-standard").Values[change.Id].Data, change.After.Effective);
        });
    }

    [Fact]
    public void Gaming_leaves_SystemResponsiveness_out_of_the_differences()
    {
        var pc = new TestPc("betterrdp-standard-solo-registro");
        pc.Workspace.SelectPreset(pc.Preset("betterrdp-gaming"));

        var names = pc.Workspace.GetChanges().Cast<ValueChange>().Where(change => !change.IsAlignmentOnly).Select(change => change.Id.Name);
        Assert.Equal(
            ["MaxCompressionLevel", "AVC444ModePreferred", "VGOptimization_CompressionRatio", "ImageQuality", "FlowControlDisplayBandwidth", "DWMFRAMEINTERVAL"],
            names);
    }

    [Fact]
    public void Going_back_to_the_current_state_leaves_no_changes()
    {
        var pc = new TestPc("betterrdp-gaming");
        pc.Workspace.SelectPreset(pc.Preset("default"));
        Assert.True(pc.Workspace.HasChanges);
        pc.Workspace.SelectPreset(pc.Preset("betterrdp-gaming"));
        Assert.Empty(pc.Workspace.GetChanges());

        pc.Workspace.SetSwitch(RemoteDesktopSwitch.NetworkLevelAuthentication, false);
        pc.Workspace.SetSwitch(RemoteDesktopSwitch.NetworkLevelAuthentication, true);
        Assert.False(pc.Workspace.HasChanges);
    }

    [Fact]
    public void Registry_only_values_can_be_aligned_without_changing_them()
    {
        var pc = new TestPc("betterrdp-standard-solo-registro");
        pc.Workspace.SelectPreset(pc.Preset("betterrdp-standard"));

        var changes = pc.Workspace.GetChanges().Cast<ValueChange>().ToList();

        // Solo i valori che hanno un criterio in questo Windows: gli altri restano nel registro.
        Assert.Equal(TestPc.Catalog.Settings.Select(setting => setting.Id).Where(TestPc.Policies.IsDefined), changes.Select(change => change.Id));
        Assert.All(changes, change => Assert.True(change.IsAlignmentOnly));

        pc.Workspace.Discard();
        pc.Workspace.Align(TestPc.Policies.Policies);
        Assert.Equal(changes, pc.Workspace.GetChanges());
    }

    [Fact]
    public void Aligning_keeps_the_delete_markers()
    {
        var pc = new TestPc("valori-misti");
        pc.Workspace.Align(TestPc.Policies.Policies);

        Assert.DoesNotContain(pc.Workspace.GetChanges(), change => change is ValueChange { Id.Name: "MaxCompressionLevel" });
    }

    [Fact]
    public void Two_policies_on_the_same_value_move_together()
    {
        var pc = new TestPc();
        pc.Workspace.SetPolicy(TestPc.Policy("TEST_VIRTUAL_A"), PolicyState.Enabled);

        Assert.Equal(PolicyState.Enabled, pc.Workspace.GetPolicy(TestPc.Policy("TEST_VIRTUAL_B")).State);
        Assert.Single(pc.Workspace.GetChanges());
    }

    [Fact]
    public void Default_can_also_reset_the_other_policies()
    {
        var pc = new TestPc("valori-misti");
        pc.Workspace.SelectPreset(pc.Preset("default"));
        Assert.Equal(["TS_MAXMONITOR"], pc.Workspace.GetOtherConfiguredPolicies().Select(policy => policy.Name));
        Assert.False(pc.Workspace.IsPending(TestPc.Ts("MaxMonitors")));

        pc.Workspace.ResetOtherPolicies(true);
        Assert.Equal(PolicyState.NotConfigured, pc.Workspace.GetPolicy(TestPc.Policy("TS_MAXMONITOR")).State);

        pc.Workspace.ResetOtherPolicies(false);
        Assert.False(pc.Workspace.IsPending(TestPc.Ts("MaxMonitors")));
    }

    [Fact]
    public void Required_texts_must_be_filled_in()
    {
        var pc = new TestPc();
        var policy = TestPc.Policy("TEST_TEXTS");
        pc.Workspace.SetPolicy(policy, PolicyState.Enabled, PolicyRules.DefaultOptions(policy));
        Assert.Equal([policy], pc.Workspace.GetIncompletePolicies());

        pc.Workspace.SetPolicy(policy, PolicyState.Enabled, new Dictionary<string, RegistryData?> { ["TEST_TEXTS_PATH"] = RegistryData.Text("a.exe") });
        Assert.Empty(pc.Workspace.GetIncompletePolicies());
    }

    [Fact]
    public void Values_outside_the_catalog_and_the_policies_are_refused()
    {
        var pc = new TestPc();
        Assert.Throws<InvalidOperationException>(() => pc.Workspace.SetRegistryValue(new ValueId(@"SOFTWARE\Altro", "Valore"), TestPc.D(1)));
        Assert.Throws<InvalidOperationException>(() => pc.Workspace.SetRegistryValue(new ValueId(TestPc.RdpTcp, "PortNumber"), TestPc.D(1)));
    }

    [Fact]
    public void Reloading_drops_the_changes_that_already_happened()
    {
        var pc = new TestPc();
        var id = new ValueId(TestPc.WinStations, "DWMFRAMEINTERVAL");
        pc.Workspace.SetRegistryValue(id, TestPc.D(15));

        pc.Backend.Write(id, TestPc.D(15));
        pc.Workspace.Reload();

        Assert.False(pc.Workspace.HasChanges);
        Assert.Equal(TestPc.D(15), pc.Workspace.Current.Get(id).Effective);
    }

    [Fact]
    public void Switching_things_off_needs_a_confirmation()
    {
        Assert.True(new SwitchChange(RemoteDesktopSwitch.Enabled, true, false).NeedsConfirmation);
        Assert.False(new SwitchChange(RemoteDesktopSwitch.NetworkLevelAuthentication, false, true).NeedsConfirmation);
    }

    [Fact]
    public void Presets_never_touch_the_switches()
    {
        foreach (var preset in TestPc.Catalog.Presets)
        {
            var pc = new TestPc("valori-misti");
            pc.Workspace.SelectPreset(preset);
            Assert.Empty(pc.Workspace.GetChanges().OfType<SwitchChange>());
        }
    }

    [Fact]
    public void Unmodified_values_lose_their_pending_change_when_the_preset_is_chosen()
    {
        var pc = new TestPc();
        pc.Workspace.SelectPreset(pc.Preset(SettingsCatalog.StandardPresetId)); // SystemResponsiveness = 0
        pc.Workspace.SelectPreset(pc.Preset(SettingsCatalog.GamingPresetId));

        Assert.False(pc.Workspace.IsPending(new ValueId(TestPc.SystemProfile, "SystemResponsiveness")));
    }
}
