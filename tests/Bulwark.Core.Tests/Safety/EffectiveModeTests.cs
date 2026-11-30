using Bulwark.Core.Safety;

namespace Bulwark.Core.Tests.Safety;

public sealed class EffectiveModeTests
{
    [Theory]
    [InlineData(FeatureMode.Disabled, SafetyCeiling.Off, FeatureMode.Disabled)]
    [InlineData(FeatureMode.Audit, SafetyCeiling.Off, FeatureMode.Disabled)]
    [InlineData(FeatureMode.Learn, SafetyCeiling.Off, FeatureMode.Disabled)]
    [InlineData(FeatureMode.Enforce, SafetyCeiling.Off, FeatureMode.Disabled)]
    [InlineData(FeatureMode.Disabled, SafetyCeiling.ObserveOnly, FeatureMode.Disabled)]
    [InlineData(FeatureMode.Audit, SafetyCeiling.ObserveOnly, FeatureMode.Audit)]
    [InlineData(FeatureMode.Learn, SafetyCeiling.ObserveOnly, FeatureMode.Learn)]
    [InlineData(FeatureMode.Enforce, SafetyCeiling.ObserveOnly, FeatureMode.Audit)]
    [InlineData(FeatureMode.Disabled, SafetyCeiling.Full, FeatureMode.Disabled)]
    [InlineData(FeatureMode.Audit, SafetyCeiling.Full, FeatureMode.Audit)]
    [InlineData(FeatureMode.Learn, SafetyCeiling.Full, FeatureMode.Learn)]
    [InlineData(FeatureMode.Enforce, SafetyCeiling.Full, FeatureMode.Enforce)]
    public void Clamp_AllCombinations_MatchAdr0004Table(FeatureMode configured, SafetyCeiling ceiling, FeatureMode expected) =>
        Assert.Equal(expected, EffectiveMode.Clamp(configured, ceiling));

    [Fact]
    public void FeatureModeProvider_UnconfiguredFeature_DefaultsToAudit()
    {
        var state = new SafetyState(SafetyCeilingResolver.Resolve(new SafetyInputs { TrustedFileCeiling = SafetyCeiling.Full }));
        var provider = new FeatureModeProvider(new Dictionary<FeatureId, FeatureMode>(), state);

        Assert.Equal(FeatureMode.Audit, FeatureModeProvider.DefaultMode);
        Assert.Equal(FeatureMode.Audit, provider.GetEffectiveMode(new FeatureId("any.feature")));
    }

    [Fact]
    public void FeatureModeProvider_CeilingLowered_NextCallUsesNewCeiling()
    {
        var feature = new FeatureId("autostart.guard");
        var state = new SafetyState(SafetyCeilingResolver.Resolve(new SafetyInputs { TrustedFileCeiling = SafetyCeiling.Full }));
        var provider = new FeatureModeProvider(new Dictionary<FeatureId, FeatureMode> { [feature] = FeatureMode.Enforce }, state);
        Assert.Equal(FeatureMode.Enforce, provider.GetEffectiveMode(feature));

        state.Lower(SafetyCeiling.Off, SafetySourceNames.RuntimePanic, "test");

        Assert.Equal(FeatureMode.Disabled, provider.GetEffectiveMode(feature));
    }
}
