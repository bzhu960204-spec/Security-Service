namespace Bulwark.Contracts;

public sealed record FeatureInfo
{
    public required string Id { get; init; }

    public required string DisplayName { get; init; }

    public required string Description { get; init; }

    public required FeatureMode ConfiguredMode { get; init; }

    public required FeatureMode EffectiveMode { get; init; }

    public required bool HasRunner { get; init; }

    public required FeatureState State { get; init; }

    /// <summary>中文短句，不含异常消息。</summary>
    public string? LastError { get; init; }

    public required int ConsecutiveFailures { get; init; }

    public DateTimeOffset? NextRetryAt { get; init; }
}
