namespace Bulwark.Contracts;

public sealed record StartDefenderScanRequest
{
    public required DefenderScanKind Kind { get; init; }
}
