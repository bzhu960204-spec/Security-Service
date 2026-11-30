namespace Bulwark.Core.Safety;

public sealed record PanicOutcome(int RevertedCount, int FailedCount, IReadOnlyList<PanicItemOutcome> Items);
