namespace Bulwark.Contracts;

public sealed record SetFeatureModeRequest
{
    public required string Feature { get; init; }

    public required FeatureMode Mode { get; init; }
}
