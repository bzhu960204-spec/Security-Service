using Bulwark.Contracts;
using Bulwark.Core.Safety;
using Bulwark.Service.Safety;

namespace Bulwark.Service.Tests.Safety;

public sealed class SafetyContractMapperTests
{
    private static MutationRecord Record(MutationStatus status, UndoRecord? undo) => new()
    {
        Id = 3,
        Feature = new FeatureId("test.alpha"),
        Kind = MutationKind.Remediate,
        Subject = "subject",
        Description = "改动",
        Undo = undo,
        Status = status,
        Error = "raw exception message",
        Trigger = "auto",
        ActorSid = "S-1-5-21-1",
        CreatedAt = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero),
    };

    [Theory]
    [InlineData(MutationStatus.Applied, true, true)]
    [InlineData(MutationStatus.Unknown, true, true)]
    [InlineData(MutationStatus.Applied, false, false)]
    [InlineData(MutationStatus.Reverted, true, false)]
    [InlineData(MutationStatus.Failed, true, false)]
    [InlineData(MutationStatus.Pending, true, false)]
    public void ToContract_Record_RevertibleOnlyWithUndoAndAppliedOrUnknown(MutationStatus status, bool hasUndo, bool expected)
    {
        var info = SafetyContractMapper.ToContract(Record(status, hasUndo ? new UndoRecord("t", "{}") : null));

        Assert.Equal(expected, info.Revertible);
    }

    [Fact]
    public void MutationInfo_DoesNotExposeErrorUndoOrActor() =>
        Assert.DoesNotContain(
            typeof(MutationInfo).GetProperties(),
            p => p.Name is "Error" or "Undo" or "UndoPayloadJson" or "ActorSid");

    [Fact]
    public void ToContract_UnknownStatus_IsUnknown() =>
        Assert.Equal(MutationStatusValue.Unknown, SafetyContractMapper.ToContract((MutationStatus)99));

    [Fact]
    public void ToContract_UnknownKind_IsIntercept() =>
        Assert.Equal(MutationKindValue.Intercept, SafetyContractMapper.ToContract((MutationKind)99));

    [Fact]
    public void ToContract_UnknownDisposition_IsFailed() =>
        Assert.Equal(MutationDispositionValue.Failed, SafetyContractMapper.ToContract((MutationDisposition)99));
}
