using System.Xml.Linq;
using RdpHostSettings.Core.Catalog;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;

namespace RdpHostSettings.Tests;

/// <summary>
/// Test facoltativi: leggono (e basta) i file ADMX e ADML del PC su cui girano. Se mancano vengono saltati.
/// </summary>
public class RealPolicyDefinitionsTests
{
    private static readonly string Folder = PolicyCatalogReader.DefaultFolder;

    public static TheoryData<string> Languages =>
        [.. new[] { "en-US", "it-IT" }.Where(language => File.Exists(Path.Combine(Folder, language, "TerminalServer.adml")))];

    [RealFilesFact]
    public void The_policies_of_the_presets_have_the_names_of_the_specification()
    {
        var policies = PolicyCatalogReader.Read(Folder, "en-US");
        string[] Names(string value) => [.. policies.FindByValue(TestPc.Ts(value)).Select(policy => policy.DisplayName).Order()];

        Assert.Equal(["Select RDP transport protocols"], Names("SelectTransport"));
        Assert.Equal(
            ["Configure RemoteFX", "Enable RemoteFX encoding for RemoteFX clients designed for Windows Server 2008 R2 SP1"],
            Names("fEnableVirtualizedGraphics"));
        Assert.Equal(["Use advanced RemoteFX graphics for RemoteApp"], Names("fEnableRemoteFXAdvancedRemoteApp"));
        Assert.Equal(["Configure compression for RemoteFX data"], Names("MaxCompressionLevel"));
        Assert.Equal(["Optimize visual experience for Remote Desktop Service Sessions"], Names("VisualExperiencePolicy"));
        Assert.Equal(["Configure RemoteFX Adaptive Graphics"], Names("GraphicsProfile"));
        Assert.Equal(["Use hardware graphics adapters for all Remote Desktop Services sessions"], Names("bEnumerateHWBeforeSW"));
        Assert.Equal(["Prioritize H.264/AVC 444 graphics mode for Remote Desktop Connections"], Names("AVC444ModePreferred"));
        Assert.Equal(["Configure H.264/AVC hardware encoding for Remote Desktop Connections"], Names("AVCHardwareEncodePreferred"));
        Assert.Equal(["Optimize visual experience when using RemoteFX"], Names("VGOptimization_CaptureFrameRate"));
        Assert.Equal(["Optimize visual experience when using RemoteFX"], Names("VGOptimization_CompressionRatio"));
        Assert.Equal(["Configure image quality for RemoteFX Adaptive Graphics"], Names("ImageQuality"));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Names_are_those_of_the_ADML_file(string language)
    {
        var strings = XDocument.Load(Path.Combine(Folder, language, "TerminalServer.adml")).Descendants()
            .Where(element => element.Name.LocalName == "string")
            .ToDictionary(element => (string)element.Attribute("id")!, element => element.Value.Trim());
        var references = XDocument.Load(Path.Combine(Folder, "TerminalServer.admx")).Descendants()
            .Where(element => element.Name.LocalName == "policy")
            .ToDictionary(element => (string)element.Attribute("name")!, element => (string)element.Attribute("displayName")!);

        var policies = PolicyCatalogReader.Read(Folder, language);

        Assert.Equal(language, policies.Language);
        Assert.True(policies.Policies.Count > 50);
        Assert.All(policies.Policies, policy => Assert.Equal(strings[references[policy.Name]["$(string.".Length..^1]], policy.DisplayName));
    }

    [RealFilesFact]
    public void The_root_of_gpedit_is_read_from_its_resources()
    {
        Assert.Equal(["Computer Configuration", "Administrative Templates"], GpeditRoot.Read("en-US"));
        Assert.Equal(["Computer Configuration", "Administrative Templates"], GpeditRoot.Read("xx-XX"));
        if (File.Exists(Path.Combine(Environment.SystemDirectory, "it-IT", "gpedit.dll.mui")))
        {
            Assert.Equal(["Configurazione computer", "Modelli amministrativi"], GpeditRoot.Read("it-IT"));
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_policy_is_complete(string language)
    {
        var policies = PolicyCatalogReader.Read(Folder, language);
        var withoutSupportedOn = PoliciesWithBrokenSupportedOn();

        Assert.All(policies.Policies, policy =>
        {
            Assert.True(policy.CanEdit, policy.Name);
            Assert.NotEmpty(policy.Values);
            Assert.Equal(withoutSupportedOn.Contains(policy.Name), policy.SupportedOn.Length == 0);
            Assert.NotEmpty(policy.Explanation);
            Assert.DoesNotContain("$(", policy.DisplayName + policy.Explanation + policy.SupportedOn + string.Concat(policy.Category.Path));
            Assert.All(policy.Elements.OfType<ChoiceElement>(), choice => Assert.All(choice.Items, item => Assert.DoesNotContain("$(", item.DisplayName)));

            // Ogni stato si scrive e si rilegge uguale, anche con le sole opzioni proposte all'inizio.
            foreach (var state in new[] { PolicyState.NotConfigured, PolicyState.Enabled, PolicyState.Disabled })
            {
                var values = PolicyRules.Compose(policy, state, PolicyRules.DefaultOptions(policy));
                Assert.True(PolicyRules.Evaluate(policy, id => values[id]).State == state, $"{policy.Name}: {state}");
            }
        });
    }

    /// <summary>
    /// In Windows 11 26H2 due criteri citano una definizione "Supportato in" che non esiste in nessun file ADMX.
    /// </summary>
    private static HashSet<string> PoliciesWithBrokenSupportedOn()
    {
        XElement Root(string name) => XDocument.Load(Path.Combine(Folder, name + ".admx")).Root!;
        var terminalServer = Root("TerminalServer");
        var defined = terminalServer.Descendants().Concat(Root("Windows").Descendants())
            .Where(element => element.Name.LocalName == "definition")
            .Select(element => (string)element.Attribute("name")!)
            .ToHashSet();
        return
        [
            .. terminalServer.Descendants().Where(element => element.Name.LocalName == "policy")
                .Where(policy => !defined.Contains(((string)policy.Elements().Single(item => item.Name.LocalName == "supportedOn").Attribute("ref")!).Split(':')[^1]))
                .Select(policy => (string)policy.Attribute("name")!),
        ];
    }

    [RealFilesFact]
    public void Recommended_policies_exist()
    {
        var policies = PolicyCatalogReader.Read(Folder, "en-US");

        Assert.All(TestPc.Catalog.RecommendedPolicies, name => Assert.NotNull(policies.Find(name)));
        Assert.All(
            TestPc.Catalog.Settings.Where(setting => setting.Kind == SettingKind.Policy),
            setting => Assert.True(policies.IsDefined(setting.Id), setting.Id.Name));
    }

    [RealFilesFact]
    public async Task Presets_become_the_policy_states_of_the_specification()
    {
        var policies = PolicyCatalogReader.Read(Folder, "en-US");
        var ofPresets = policies.Policies.Where(policy => policy.Values.Any(id => TestPc.Catalog.Find(id) is not null)).ToList();
        var pc = new TestPc(policies: policies);
        Assert.Equal(12, ofPresets.Count);

        foreach (var preset in TestPc.Catalog.Presets)
        {
            await pc.ApplyPreset(preset.Id);
            Assert.All(ofPresets, policy =>
            {
                // Tutti "Attivata", tranne AVC 4:4:4 nel preset gaming.
                var expected = preset.Id == SettingsCatalog.DefaultPresetId ? PolicyState.NotConfigured
                    : preset.Id == SettingsCatalog.GamingPresetId && policy.Name == "TS_SERVER_AVC444_MODE_PREFERRED" ? PolicyState.Disabled
                    : PolicyState.Enabled;
                Assert.Equal(expected, pc.Workspace.GetPolicy(policy).State);
                Assert.True(pc.Workspace.GetPolicy(policy).Origin is PolicyOrigin.LocalPolicy or PolicyOrigin.None);
            });
        }
    }
}

public sealed class RealFilesFactAttribute : FactAttribute
{
    public RealFilesFactAttribute()
    {
        if (!File.Exists(Path.Combine(PolicyCatalogReader.DefaultFolder, "en-US", "TerminalServer.adml")))
        {
            Skip = "Su questo PC mancano i file ADMX e ADML in inglese.";
        }
    }
}
