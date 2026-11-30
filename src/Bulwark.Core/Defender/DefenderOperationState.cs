namespace Bulwark.Core.Defender;

public sealed record DefenderOperationState(DefenderOperation Operation, DateTimeOffset StartedAt, string Trigger);
