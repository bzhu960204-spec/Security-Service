namespace Bulwark.Contracts;

public sealed record FeatureRequest
{
    public required string Feature { get; init; }
}
