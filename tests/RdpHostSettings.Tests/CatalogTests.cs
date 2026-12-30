using RdpHostSettings.Core.Catalog;
using RdpHostSettings.Core.Model;

namespace RdpHostSettings.Tests;

public class CatalogTests
{
    /// <summary>
    /// Le due tabelle della sezione 6 della specifica, riscritte a mano. -1 = assente, -2 = non scritto dal preset.
    /// </summary>
    public static TheoryData<string, string, int, int, int> SpecificationTable => new()
    {
        { TestPc.TerminalServices, "SelectTransport", -1, 0, 0 },
        { TestPc.TerminalServices, "fEnableVirtualizedGraphics", -1, 1, 1 },
        { TestPc.TerminalServices, "fEnableRemoteFXAdvancedRemoteApp", -1, 1, 1 },
        { TestPc.TerminalServices, "MaxCompressionLevel", -1, 2, 4 },
        { TestPc.TerminalServices, "VisualExperiencePolicy", -1, 1, 1 },
        { TestPc.TerminalServices, "GraphicsProfile", -1, 2, 2 },
        { TestPc.TerminalServices, "bEnumerateHWBeforeSW", -1, 1, 1 },
        { TestPc.TerminalServices, "AVC444ModePreferred", -1, 1, 0 },
        { TestPc.TerminalServices, "AVCHardwareEncodePreferred", -1, 1, 1 },
        { TestPc.TerminalServices, "VGOptimization_CaptureFrameRate", -1, 60, 60 },
        { TestPc.TerminalServices, "VGOptimization_CompressionRatio", -1, 2, 4 },
        { TestPc.TerminalServices, "ImageQuality", -1, 3, 2 },
        { TestPc.TermDD, "FlowControlDisable", -1, 1, 1 },
        { TestPc.TermDD, "FlowControlDisplayBandwidth", -1, 16, 32 },
        { TestPc.TermDD, "FlowControlChannelBandwidth", -1, 144, 144 },
        { TestPc.TermDD, "FlowControlChargePostCompression", -1, 0, 0 },
        { TestPc.WinStations, "DWMFRAMEINTERVAL", -1, 15, 8 },
        { TestPc.RdpTcp, "InteractiveDelay", 50, 0, 0 },
        { TestPc.SystemProfile, "SystemResponsiveness", 20, 0, -2 },
        { TestPc.Lanman, "DisableBandwidthThrottling", -1, 1, 1 },
        { TestPc.Lanman, "DisableLargeMtu", -1, 0, 0 },
    };

    [Theory]
    [MemberData(nameof(SpecificationTable))]
    public void Presets_have_the_values_of_the_specification(string key, string name, int windows, int standard, int gaming)
    {
        var id = new ValueId(key, name);

        Assert.Equal(Expected(windows), TestPc.Catalog.GetPreset("default").Values[id]);
        Assert.Equal(Expected(standard), TestPc.Catalog.GetPreset("betterrdp-standard").Values[id]);
        Assert.Equal(Expected(gaming), TestPc.Catalog.GetPreset("betterrdp-gaming").Values[id]);
    }

    [Fact]
    public void Presets_touch_only_the_21_values()
    {
        var expected = SpecificationTable.Select(row => new ValueId((string)row[0], (string)row[1])).ToHashSet();

        Assert.Equal(21, expected.Count);
        Assert.Equal(expected, TestPc.Catalog.Settings.Select(setting => setting.Id).ToHashSet());
        Assert.All(TestPc.Catalog.Presets, preset => Assert.Equal(expected, preset.Values.Keys.ToHashSet()));
    }

    [Fact]
    public void Preset_names_are_the_same_in_every_language() =>
        Assert.Equal(["Default", "BetterRDP standard", "BetterRDP gaming"], TestPc.Catalog.Presets.Select(preset => preset.Name));

    [Fact]
    public void Values_that_affect_the_whole_computer_are_marked() =>
        Assert.Equal(
            ["SystemResponsiveness", "DisableBandwidthThrottling", "DisableLargeMtu"],
            TestPc.Catalog.Settings.Where(setting => setting.Scope == SettingScope.Computer).Select(setting => setting.Id.Name));

    [Theory]
    [InlineData("\"betterrdp-standard\": 1", "\"betterrdp-standard\": 7")] // valore non ammesso
    [InlineData("\"betterrdp-standard\": 1, ", "")] // preset dimenticato
    [InlineData("\"REG_DWORD\"", "\"REG_SZ\"")]
    [InlineData("\"schema\": 1", "\"schema\": 2")]
    public void Incomplete_catalogs_are_rejected(string text, string replacement)
    {
        const string json = """
            {
              "schema": 1,
              "source": { "name": "a", "author": "b", "url": "c", "commit": "d", "license": "e" },
              "presets": [
                { "id": "default", "name": "Default", "description": { "it": "", "en": "" } },
                { "id": "betterrdp-standard", "name": "S", "description": { "it": "", "en": "" } }
              ],
              "recommendedPolicies": [],
              "groups": [ { "kind": "registry", "key": "SOFTWARE\\Test", "settings": [
                { "name": "V", "type": "REG_DWORD", "default": null, "presets": { "betterrdp-standard": 1, "x": 0 },
                  "allowed": { "values": [ 0, 1 ] }, "scope": "rdp", "restart": true } ] } ]
            }
            """;

        Assert.Single(CatalogReader.Read(json).Settings);
        Assert.Throws<InvalidDataException>(() => CatalogReader.Read(json.Replace(text, replacement)));
    }

    private static PresetValue Expected(int number) => number switch
    {
        -1 => new PresetValue(true, null),
        -2 => PresetValue.Unmodified,
        _ => new PresetValue(true, RegistryData.DWord((uint)number)),
    };
}
