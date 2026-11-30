namespace Bulwark.Contracts;

public sealed record PanicResult
{
    public required int RevertedCount { get; init; }

    public required int FailedCount { get; init; }

    public required IReadOnlyList<PanicItemResult> Items { get; init; }
}
