using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;

namespace RdpHostSettings.Tests;

public class PolicyCatalogReaderTests
{
    [Fact]
    public void Only_computer_policies_under_the_host_node_are_listed()
    {
        Assert.Equal(14, TestPc.Policies.Policies.Count);
        Assert.Null(TestPc.Policies.Find("TEST_USER_ONLY"));
        Assert.Null(TestPc.Policies.Find("TEST_CLIENT_ONLY"));
        Assert.NotNull(TestPc.Policies.Find("TEST_TIMEOUT")); // class="Both"
    }

    [Fact]
    public void Texts_follow_the_language_of_Windows()
    {
        var italian = TestPc.Policy("TEST_TRANSPORT");
        var english = TestPc.ReadPolicies("en-US").Find("TEST_TRANSPORT")!;

        Assert.Equal("Scegli il trasporto di prova", italian.DisplayName);
        Assert.Equal("Supportato dal Windows di prova", italian.SupportedOn);
        Assert.Equal("Primo paragrafo.\n\nSecondo paragrafo.", italian.Explanation);
        Assert.Equal(["Scegli un trasporto."], italian.Hints);
        Assert.Equal("Choose the test transport", english.DisplayName);
        Assert.Equal("Supported by the test Windows", english.SupportedOn);
        Assert.Equal("Supportato solo da un vecchio Windows di prova", TestPc.Policy("TEST_CAPTURE").SupportedOn);
    }

    [Theory]
    [InlineData("it-CH", "it-IT")]
    [InlineData("de-DE", "en-US")]
    [InlineData("en-GB", "en-US")]
    public void Missing_languages_fall_back(string windows, string expected) =>
        Assert.Equal(expected, TestPc.ReadPolicies(windows).Language);

    [Fact]
    public void Missing_strings_fall_back_to_English_one_by_one() =>
        Assert.Equal("Hide a test command", TestPc.Policy("TEST_NO_VALUES").DisplayName);

    [Fact]
    public void Category_paths_are_those_of_gpedit()
    {
        var category = TestPc.Policy("TEST_CAPTURE").Category;

        Assert.Equal(["Componenti di prova", "Prova remota", "Host di prova", "Grafica di prova", "Vecchia grafica di prova"], category.Path);
        Assert.Equal(["Grafica di prova", "Vecchia grafica di prova"], category.PathFromHost);
        Assert.Empty(TestPc.Policy("TEST_TRANSPORT").Category.PathFromHost);
    }

    [Fact]
    public void Dropdown_lists_keep_order_default_and_labels()
    {
        var transport = Assert.IsType<ChoiceElement>(Assert.Single(TestPc.Policy("TEST_TRANSPORT").Elements));

        Assert.Equal("Trasporto", transport.Label);
        Assert.True(transport.IsRequired);
        Assert.Equal([("Solo TCP", 1u), ("UDP e TCP", 2u)], transport.Items.Select(item => (item.DisplayName, item.Data.Number!.Value)));
        Assert.Equal("UDP e TCP", transport.DefaultItem.DisplayName);
        Assert.Null(transport.Find(TestPc.D(0)));
    }

    [Fact]
    public void Dropdown_lists_without_noSort_are_sorted_but_keep_their_default()
    {
        var drive = Assert.IsType<ChoiceElement>(Assert.Single(TestPc.Policy("TEST_SORTED").Elements));

        Assert.Equal(["Unità G", "Unità Z"], drive.Items.Select(item => item.DisplayName));
        Assert.Equal(RegistryData.Text("Z:"), drive.DefaultItem.Data);
        Assert.False(drive.IsRequired);
    }

    [Fact]
    public void Numbers_and_texts_keep_their_limits()
    {
        var monitors = Assert.IsType<NumberElement>(Assert.Single(TestPc.Policy("TS_MAXMONITOR").Elements));
        Assert.Equal((1u, 16u, 4u, 2u), (monitors.Min, monitors.Max, monitors.Default, monitors.Step));

        var texts = TestPc.Policy("TEST_TEXTS").Elements.Cast<TextElement>().ToList();
        Assert.Equal(("Percorso del programma", true, 128, false, ""), (texts[0].Label, texts[0].IsRequired, texts[0].MaxLength, texts[0].IsExpandable, texts[0].Default));
        Assert.Equal(("Cartella", false, true, "%TEMP%"), (texts[1].Label, texts[1].IsRequired, texts[1].IsExpandable, texts[1].Default));
    }

    [Fact]
    public void A_value_can_belong_to_two_policies() =>
        Assert.Equal(["TEST_VIRTUAL_A", "TEST_VIRTUAL_B"],
            TestPc.Policies.FindByValue(TestPc.Ts("fEnableVirtualizedGraphics")).Select(policy => policy.Name));

    [Fact]
    public void Trailing_backslashes_and_case_do_not_matter() =>
        Assert.Equal("TEST_CAPTURE", Assert.Single(TestPc.Policies.FindByValue(
            new ValueId(@"HKLM\software\policies\microsoft\windows nt\terminal services\", "vgoptimization_captureframerate"))).Name);

    [Fact]
    public void Policies_with_unknown_structures_can_only_be_read()
    {
        Assert.False(TestPc.Policy("TEST_UNSUPPORTED").CanEdit);
        Assert.All(TestPc.Policies.Policies.Where(policy => policy.Name != "TEST_UNSUPPORTED"), policy => Assert.True(policy.CanEdit, policy.Name));
    }
}
