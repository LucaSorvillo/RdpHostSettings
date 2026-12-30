using System.Text.RegularExpressions;
using RdpHostSettings.Core.Backend;
using RdpHostSettings.Core.Localization;
using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;
using RdpHostSettings.Core.Settings;
using RdpHostSettings.Core.Simulation;
using RdpHostSettings.Core.Storage;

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

    /// <summary>Un testo che manca si vedrebbe con la sua chiave; uno che non serve più non deve restare nei file.</summary>
    [Fact]
    public void The_app_uses_exactly_the_texts_it_has()
    {
        var keys = Localizer.LoadStrings("it").Keys.ToHashSet();
        string[] composed =
        [
            .. Names<ValueLabel>("Label_"),
            .. Names<PolicyState>("PolicyState_"),
            .. Names<ApplyOutcome>("Outcome_"),
            .. Names<ServiceState>("ServiceState_"),
            .. Names<BackupKind>("Backup_"),
            .. Names<IgnoredReason>("Backup_Ignored_"),
            .. Names<StateFileError>("StateFileError_"),
            .. Names<ReadOnlyReason>("ReadOnly_").Where(key => key != "ReadOnly_" + ReadOnlyReason.None),
            .. Names<RemoteDesktopSwitch>("Switch_"),
            .. Names<RemoteDesktopSwitch>("Confirm_Disable").SelectMany(key => new[] { key + "Title", key + "Message" }),
            "Apply_Success", "Apply_SuccessMessage", "Apply_Overridden", "Apply_OverriddenMessage", "Apply_FailedMessage", "Apply_RollbackFailedMessage",
        ];

        var sources = SourceFiles(".xaml", ".cs");
        var written = sources.SelectMany(source => WrittenKeyPattern().Matches(source)).Select(match => match.Groups["key"].Value).ToHashSet();
        var counted = sources.SelectMany(source => CountedKeyPattern().Matches(source)).Select(match => match.Groups["key"].Value).ToHashSet();
        var used = written.Where(key => !key.EndsWith('_') && !counted.Contains(key))
            .Concat(counted.SelectMany(key => new[] { key + "_One", key + "_Many" }))
            .Concat(composed)
            .ToHashSet();

        Assert.True(used.Count > 150, "I sorgenti dell'app non sono stati letti.");
        Assert.Empty(used.Except(keys));
        Assert.Empty(keys.Except(used));
    }

    [Fact]
    public void Changes_are_described_before_and_after()
    {
        var describer = new ChangeDescriber(TestPc.Policies, TestPc.Describer(), new Localizer("it"));
        var quality = TestPc.Ts("ImageQuality");
        var three = ValueState.FromPolicy(new PolicyEntry(TestPc.D(3)));

        var policy = describer.Describe(new ValueChange(quality, ValueState.Absent, three));
        Assert.Equal((TestPc.Policy("TEST_QUALITY").DisplayName, "ImageQuality", null), (policy.Title, policy.Detail, policy.Note));
        Assert.Equal((new ValueText("Non configurata"), new ValueText("Attivata: Discreta", "0x00000003 (3)")), (policy.Before, policy.After));

        // Se cambia solo ciò che mostra gpedit lo si dice, e l'etichetta "Solo registro" non serve.
        var aligned = describer.Describe(new ValueChange(quality, ValueState.RegistryOnly(TestPc.D(3)), three));
        Assert.Equal(new Localizer("it")["Change_JoinsLocalPolicy"], aligned.Note);
        Assert.Empty(aligned.Labels);
        Assert.Equal(new Localizer("it")["Change_LeavesLocalPolicy"],
            describer.Describe(new ValueChange(quality, three, ValueState.RegistryOnly(TestPc.D(3)))).Note);

        var flow = new ValueId(TestPc.TermDD, "FlowControlDisable");
        var registry = describer.Describe(new ValueChange(flow, ValueState.RegistryOnly(TestPc.D(1)), ValueState.Absent));
        Assert.Equal(("FlowControlDisable", @"HKLM\" + TestPc.TermDD), (registry.Title, registry.Detail));
        Assert.Equal((new ValueText("0x00000001 (1)"), new ValueText("Assente")), (registry.Before, registry.After));
        Assert.Equal([ValueLabel.UncertainEffect], registry.Labels);

        var toggle = describer.Describe(new SwitchChange(RemoteDesktopSwitch.NetworkLevelAuthentication, false, true));
        Assert.Equal(("Autenticazione a livello di rete", "Disattivato", "Attivato"), (toggle.Title, toggle.Before.Main, toggle.After.Main));

        var unmodified = describer.DescribeUnmodified(flow, ValueState.RegistryOnly(TestPc.D(1)));
        Assert.Equal(("0x00000001 (1)", "Non modificato da questo preset"), (unmodified.Before.Main, unmodified.After.Main));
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

    private static IEnumerable<string> Names<T>(string prefix)
        where T : struct, Enum => Enum.GetNames<T>().Select(name => prefix + name);

    /// <summary>I sorgenti dell'app, trovati risalendo dalla cartella dei test.</summary>
    private static List<string> SourceFiles(params string[] extensions)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "RdpHostSettings.slnx")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        return
        [
            .. Directory.EnumerateFiles(Path.Combine(root.FullName, "src"), "*.*", SearchOption.AllDirectories)
                .Where(file => extensions.Contains(Path.GetExtension(file)) && !file.Contains(@"\obj\") && !file.Contains(@"\bin\"))
                .Select(File.ReadAllText),
        ];
    }

    [GeneratedRegex(@"\{\d+[^}]*\}")]
    private static partial Regex PlaceholderPattern();

    /// <summary><c>{c:Loc Key=Pagina_Testo}</c> oppure <c>"Pagina_Testo"</c>: solo le chiavi hanno una maiuscola e poi una minuscola.</summary>
    [GeneratedRegex(@"(?:\{c:Loc Key=|"")(?<key>[A-Z][a-z][A-Za-z]*_[A-Za-z_]*)[}""]")]
    private static partial Regex WrittenKeyPattern();

    [GeneratedRegex(@"\.Count\(""(?<key>[A-Za-z_]+)""")]
    private static partial Regex CountedKeyPattern();
}
