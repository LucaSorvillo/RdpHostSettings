using RdpHostSettings.Core.Model;
using RdpHostSettings.Core.Policies;

namespace RdpHostSettings.Tests;

public class PolicyRulesTests
{
    public static TheoryData<string> EditablePolicies =>
        [.. TestPc.Policies.Policies.Where(policy => policy.CanEdit).Select(policy => policy.Name)];

    [Theory]
    [MemberData(nameof(EditablePolicies))]
    public void Every_state_survives_a_round_trip(string name)
    {
        var policy = TestPc.Policy(name);
        var options = PolicyRules.DefaultOptions(policy);
        if (name == "TEST_TEXTS")
        {
            options["TEST_TEXTS_PATH"] = RegistryData.Text(@"C:\prova.exe");
        }

        Assert.Equal(PolicyState.NotConfigured, RoundTrip(policy, PolicyState.NotConfigured, options).State);
        Assert.Equal(PolicyState.Disabled, RoundTrip(policy, PolicyState.Disabled, options).State);

        var enabled = RoundTrip(policy, PolicyState.Enabled, options);
        Assert.Equal(PolicyState.Enabled, enabled.State);
        Assert.Equal(options, enabled.Options);
        Assert.Equal(PolicyOrigin.LocalPolicy, enabled.Origin);
    }

    [Fact]
    public void Disabling_uses_the_value_of_the_policy_or_the_delete_marker()
    {
        var avc = PolicyRules.Compose(TestPc.Policy("TEST_AVC444"), PolicyState.Disabled);
        Assert.Equal(ValueState.FromPolicy(new PolicyEntry(TestPc.D(0))), avc[TestPc.Ts("AVC444ModePreferred")]);

        var quality = PolicyRules.Compose(TestPc.Policy("TEST_QUALITY"), PolicyState.Disabled);
        Assert.Equal(new ValueState(null, PolicyEntry.Delete), quality[TestPc.Ts("ImageQuality")]);

        // enabledValue senza disabledValue: anche il valore principale si elimina.
        var texts = PolicyRules.Compose(TestPc.Policy("TEST_TEXTS"), PolicyState.Disabled);
        Assert.All(texts.Values, state => Assert.Equal(PolicyEntry.Delete, state.Local));
    }

    [Fact]
    public void Inverted_and_text_values_are_recognized()
    {
        Assert.Equal(PolicyState.Enabled, Effective("TEST_INVERTED", "fTestDeny", TestPc.D(0)).State);
        Assert.Equal(PolicyState.Disabled, Effective("TEST_INVERTED", "fTestDeny", TestPc.D(1)).State);
        Assert.Equal(PolicyState.Enabled, Effective("TEST_TIMEOUT", "TestTimeout", TestPc.D(0)).State);
        Assert.Equal(PolicyState.Disabled, Effective("TEST_TIMEOUT", "TestTimeout", RegistryData.Text("0")).State);
    }

    [Fact]
    public void Unexpected_values_are_unknown_for_a_switch_and_enabled_for_an_option()
    {
        Assert.Equal(PolicyState.Unknown, Effective("TEST_AVC444", "AVC444ModePreferred", TestPc.D(5)).State);

        var transport = Effective("TEST_TRANSPORT", "SelectTransport", TestPc.D(0));
        Assert.Equal(PolicyState.Enabled, transport.State);
        Assert.Equal(TestPc.D(0), transport.Options["TEST_TRANSPORT_LIST"]);
    }

    [Fact]
    public void The_origin_tells_who_wrote_the_value()
    {
        var policy = TestPc.Policy("TEST_QUALITY");
        PolicyOrigin Origin(RegistryData? effective, PolicyEntry? local) =>
            PolicyRules.Evaluate(policy, _ => new ValueState(effective, local)).Origin;

        Assert.Equal(PolicyOrigin.None, Origin(null, null));
        Assert.Equal(PolicyOrigin.RegistryOnly, Origin(TestPc.D(3), null));
        Assert.Equal(PolicyOrigin.LocalPolicy, Origin(TestPc.D(3), new PolicyEntry(TestPc.D(3))));
        Assert.Equal(PolicyOrigin.LocalPolicy, Origin(null, PolicyEntry.Delete));
        Assert.Equal(PolicyOrigin.Overridden, Origin(TestPc.D(3), new PolicyEntry(TestPc.D(2))));
        Assert.Equal(PolicyOrigin.Overridden, Origin(null, new PolicyEntry(TestPc.D(2))));
        Assert.Equal(PolicyOrigin.Overridden, Origin(TestPc.D(3), PolicyEntry.Delete));
    }

    private static PolicyStatus RoundTrip(PolicyDefinition policy, PolicyState state, IReadOnlyDictionary<string, RegistryData?> options)
    {
        var values = PolicyRules.Compose(policy, state, options);
        return PolicyRules.Evaluate(policy, id => values[id]);
    }

    private static PolicyStatus Effective(string policy, string name, RegistryData data) =>
        PolicyRules.Evaluate(TestPc.Policy(policy), id => id == TestPc.Ts(name) ? ValueState.RegistryOnly(data) : ValueState.Absent);
}
