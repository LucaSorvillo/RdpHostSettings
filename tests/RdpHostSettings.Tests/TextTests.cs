using System.Text.RegularExpressions;
using RdpHostSettings.Core.Localization;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;
using RdpHostSettings.Core.Settings;
using RdpHostSettings.Core.Simulation;

namespace RdpHostSettings.Tests;

/// <summary>Testi, etichette, ricerca e scenari.</summary>
public partial class TextTests
{
    [Fact]
    public void Numbers_look_like_regedit()
    {
        Assert.Equal("0x0000003c (60)", TestPc.D(60).ToString());
        Assert.Equal("0xffffffff (4294967295)", RegistryData.FromRegistry(-1, Microsoft.Win32.RegistryValueKind.DWord).ToString());
        Assert.Equal(-1, TestPc.D(uint.MaxValue).ToRegistry());
        Assert.Equal("REG_DWORD", TestPc.D(1).TypeName);
        Assert.Equal(@"HKLM\SOFTWARE\Prova\Valore", new ValueId(@"HKEY_LOCAL_MACHINE\SOFTWARE\\Prova\", "Valore").ToString());
    }

    [Theory]
    [InlineData("ImageQuality", 3, "Attivata: Discreta", "0x00000003 (3)")]
    [InlineData("SelectTransport", 0, "Attivata: 0 (non previsto da Windows)", "0x00000000 (0)")]
    [InlineData("AVC444ModePreferred", 1, "Attivata", "0x00000001 (1)")]
    [InlineData("AVC444ModePreferred", 0, "Disattivata", "0x00000000 (0)")]
    [InlineData("AVC444ModePreferred", 7, "7 (non previsto da Windows)", null)]
    [InlineData("MaxMonitors", 4, "Attivata: 4", "0x00000004 (4)")]
    [InlineData("MaxMonitors", 40, "Attivata: 40 (non previsto da Windows)", "0x00000028 (40)")]
    [InlineData("fTestDeny", 1, "Disattivata", "0x00000001 (1)")]
    [InlineData("GraphicsProfile", 2, "0x00000002 (2)", null)] // non è tra i criteri di prova
    public void Values_are_described_with_the_names_of_Windows(string name, uint number, string main, string? raw) =>
        Assert.Equal(new ValueText(main, raw), TestPc.Describer().Describe(TestPc.Ts(name), ValueState.FromPolicy(new PolicyEntry(TestPc.D(number)))));

    [Fact]
    public void Missing_values_are_described_too()
    {
        var describer = TestPc.Describer();
        Assert.Equal(new ValueText("Non configurata"), describer.Describe(TestPc.Ts("ImageQuality"), ValueState.Absent));
        Assert.Equal(new ValueText("Disattivata"), describer.Describe(TestPc.Ts("ImageQuality"), new ValueState(null, PolicyEntry.Delete)));
        Assert.Equal(new ValueText("Assente"), describer.Describe(new ValueId(TestPc.TermDD, "FlowControlDisable"), ValueState.Absent));
        Assert.Equal("Grafica virtuale, nuova / Grafica virtuale, vecchia", describer.Title(TestPc.Ts("fEnableVirtualizedGraphics")));
        Assert.Equal("FlowControlDisable", describer.Title(new ValueId(TestPc.TermDD, "FlowControlDisable")));
    }

    [Fact]
    public void Labels_follow_the_rules_of_the_presets()
    {
        var pc = new TestPc("betterrdp-standard-solo-registro");
        IReadOnlyList<ValueLabel> Labels(ValueId id) => TestPc.Describer().Labels(id, pc.Workspace.Current.Get(id));

        Assert.Equal([ValueLabel.RegistryOnly, ValueLabel.NotDefinedByWindows], Labels(TestPc.Ts("SelectTransport")));
        Assert.Equal([ValueLabel.RegistryOnly], Labels(TestPc.Ts("ImageQuality")));
        Assert.Equal([ValueLabel.RegistryOnly, ValueLabel.NotDefinedByWindows, ValueLabel.UncertainEffect], Labels(TestPc.Ts("VGOptimization_CaptureFrameRate")));
        Assert.Equal([ValueLabel.NotInGpedit], Labels(TestPc.Ts("GraphicsProfile")));
        Assert.Equal([ValueLabel.WholeComputer], Labels(new ValueId(TestPc.Lanman, "DisableLargeMtu")));
        Assert.Equal([ValueLabel.UncertainEffect], Labels(new ValueId(TestPc.TermDD, "FlowControlDisable")));

        var mixed = new TestPc("valori-misti").Workspace.Current;
        Assert.Equal([ValueLabel.ControlledElsewhere], TestPc.Describer().Labels(TestPc.Ts("ImageQuality"), mixed.Get(TestPc.Ts("ImageQuality"))));
    }

    [Theory]
    [InlineData("qualita", "TEST_QUALITY")]
    [InlineData("imagequality", "TEST_QUALITY")]
    [InlineData("QUALITÀ prova", "TEST_QUALITY")]
    [InlineData("vgopt", "TEST_CAPTURE")]
    public void Search_finds_policies_by_name_or_value(string query, string policy) =>
        Assert.Equal(policy, Search(query)[0].Policy?.Name);

    [Fact]
    public void Search_finds_registry_values()
    {
        Assert.Equal(new ValueId(TestPc.WinStations, "DWMFRAMEINTERVAL"), Assert.Single(Search("dwmframe")).Value);
        Assert.Equal(4, Search("flowcontrol").Count);
        Assert.Empty(Search("  "));
        Assert.Empty(Search("inesistente"));
    }

    [Theory]
    [InlineData(null, "it-IT", "it")]
    [InlineData(null, "fr-FR", "en")]
    [InlineData("en", "it-IT", "en")]
    [InlineData("xx", "it-IT", "it")]
    public void The_language_follows_Windows_unless_chosen(string? chosen, string windows, string expected) =>
        Assert.Equal(expected, Localizer.Resolve(chosen, windows));

    [Fact]
    public void Both_languages_have_the_same_texts()
    {
        var italian = Localizer.LoadStrings("it");
        var english = Localizer.LoadStrings("en");

        Assert.Equal(italian.Keys.Order(), english.Keys.Order());
        Assert.All(italian.Concat(english), text => Assert.False(string.IsNullOrWhiteSpace(text.Value), text.Key));
        Assert.All(italian, text => Assert.Equal(Placeholders(text.Value), Placeholders(english[text.Key])));
    }

    [Fact]
    public void Every_label_state_and_outcome_has_a_text()
    {
        var strings = Localizer.LoadStrings("it");
        Assert.All(Enum.GetNames<ValueLabel>(), name => Assert.Contains("Label_" + name, strings.Keys));
        Assert.All(Enum.GetNames<PolicyState>(), name => Assert.Contains("PolicyState_" + name, strings.Keys));
    }

    [Fact]
    public void The_four_scenarios_are_included()
    {
        Assert.Equal(["betterrdp-gaming", "betterrdp-standard-solo-registro", "valori-misti", "windows-pulito"], Scenario.BuiltInNames);

        var registryOnly = new TestPc("betterrdp-standard-solo-registro").Workspace;
        Assert.All(TestPc.Catalog.Settings.Where(setting => TestPc.Policies.IsDefined(setting.Id)),
            setting => Assert.Null(registryOnly.Current.Get(setting.Id).Local));
    }

    private static IReadOnlyList<SearchResult> Search(string query) => new SettingsSearch(TestPc.Catalog, TestPc.Policies).Find(query);

    private static IEnumerable<string> Placeholders(string text) => PlaceholderPattern().Matches(text).Select(match => match.Value).Distinct().Order();

    [GeneratedRegex(@"\{\d+[^}]*\}")]
    private static partial Regex PlaceholderPattern();
}
