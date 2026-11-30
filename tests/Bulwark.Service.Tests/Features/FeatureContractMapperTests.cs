using Bulwark.Core.Features;
using Bulwark.Core.Safety;
using Bulwark.Service.Features;

using ContractFeatureMode = Bulwark.Contracts.FeatureMode;
using ContractFeatureState = Bulwark.Contracts.FeatureState;
using CoreFeatureMode = Bulwark.Core.Safety.FeatureMode;
using CoreFeatureState = Bulwark.Core.Features.FeatureState;

namespace Bulwark.Service.Tests.Features;

public sealed class FeatureContractMapperTests
{
    [Fact]
    public void ToContract_KnownModes_MapOneToOne()
    {
        foreach (var mode in Enum.GetValues<CoreFeatureMode>())
        {
            Assert.Equal(mode.ToString(), FeatureContractMapper.ToContract(mode).ToString());
            Assert.Equal(mode, FeatureContractMapper.ToCore(FeatureContractMapper.ToContract(mode)));
        }
    }

    [Fact]
    public void ToContract_UnknownCoreMode_IsDisabled() =>
        Assert.Equal(ContractFeatureMode.Disabled, FeatureContractMapper.ToContract((CoreFeatureMode)99));

    [Fact]
    public void ToCore_UnknownContractMode_IsDisabledNeverEnforce() =>
        Assert.Equal(CoreFeatureMode.Disabled, FeatureContractMapper.ToCore((ContractFeatureMode)99));

    [Fact]
    public void ToContract_UnknownState_IsFaulted() =>
        Assert.Equal(ContractFeatureState.Faulted, FeatureContractMapper.ToContract((CoreFeatureState)99));

    [Fact]
    public void ToContract_Status_CopiesFieldsAndDescription()
    {
        var retry = new DateTimeOffset(2026, 11, 30, 1, 0, 0, TimeSpan.Zero);
        var status = new FeatureStatus
        {
            Id = new FeatureId("test.alpha"),
            DisplayName = "甲",
            ConfiguredMode = CoreFeatureMode.Enforce,
            EffectiveMode = CoreFeatureMode.Audit,
            HasRunner = true,
            State = CoreFeatureState.Faulted,
            LastError = FeatureSupervisor.RetryingError,
            ConsecutiveFailures = 2,
            NextRetryAt = retry,
        };

        var info = FeatureContractMapper.ToContract(status, new FeatureDescriptor(status.Id, "甲", "说明"));

        Assert.Equal("test.alpha", info.Id);
        Assert.Equal("说明", info.Description);
        Assert.Equal(ContractFeatureMode.Enforce, info.ConfiguredMode);
        Assert.Equal(ContractFeatureMode.Audit, info.EffectiveMode);
        Assert.Equal(ContractFeatureState.Faulted, info.State);
        Assert.Equal(FeatureSupervisor.RetryingError, info.LastError);
        Assert.Equal(2, info.ConsecutiveFailures);
        Assert.Equal(retry, info.NextRetryAt);
    }
}
