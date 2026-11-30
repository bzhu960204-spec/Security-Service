using Bulwark.Core.Features;
using Bulwark.Core.Safety;

namespace Bulwark.Core.Tests.Features;

public sealed class FeatureModeProviderTests
{
    private static readonly FeatureId Feature = new("autostart.guard");

    private static SafetyState State(SafetyCeiling? trustedFile) =>
        new(SafetyCeilingResolver.Resolve(new SafetyInputs { TrustedFileCeiling = trustedFile }));

    [Fact]
    public void GetEffectiveMode_UnconfiguredFeature_DefaultsToAudit()
    {
        var provider = new FeatureModeProvider(new InMemoryFeatureModeConfiguration(), State(SafetyCeiling.Full));

        Assert.Equal(FeatureMode.Audit, FeatureModeProvider.DefaultMode);
        Assert.Equal(FeatureMode.Audit, provider.GetEffectiveMode(new FeatureId("any.feature")));
    }

    [Fact]
    public void GetEffectiveMode_EnforceUnderObserveOnly_ReturnsAudit()
    {
        var provider = new FeatureModeProvider(new InMemoryFeatureModeConfiguration((Feature, FeatureMode.Enforce)), State(null));

        Assert.Equal(FeatureMode.Audit, provider.GetEffectiveMode(Feature));
    }

    [Fact]
    public void GetEffectiveMode_ConfigurationChanged_NextCallUsesNewMode()
    {
        var configuration = new InMemoryFeatureModeConfiguration((Feature, FeatureMode.Audit));
        var provider = new FeatureModeProvider(configuration, State(SafetyCeiling.Full));
        Assert.Equal(FeatureMode.Audit, provider.GetEffectiveMode(Feature));

        configuration.Set(Feature, FeatureMode.Enforce);

        Assert.Equal(FeatureMode.Enforce, provider.GetEffectiveMode(Feature));
    }

    [Fact]
    public void GetEffectiveMode_CeilingLowered_NextCallUsesNewCeiling()
    {
        var state = State(SafetyCeiling.Full);
        var provider = new FeatureModeProvider(new InMemoryFeatureModeConfiguration((Feature, FeatureMode.Enforce)), state);
        Assert.Equal(FeatureMode.Enforce, provider.GetEffectiveMode(Feature));

        state.Lower(SafetyCeiling.Off, SafetySourceNames.RuntimePanic, "test");

        Assert.Equal(FeatureMode.Disabled, provider.GetEffectiveMode(Feature));
    }
}
