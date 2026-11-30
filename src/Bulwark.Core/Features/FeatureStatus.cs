using Bulwark.Core.Safety;

namespace Bulwark.Core.Features;

public sealed record FeatureStatus
{
    public required FeatureId Id { get; init; }

    public required string DisplayName { get; init; }

    public required FeatureMode ConfiguredMode { get; init; }

    public required FeatureMode EffectiveMode { get; init; }

    public required bool HasRunner { get; init; }

    /// <summary>没有运行体的功能：Disabled 或 Running（表示“可用”）。</summary>
    public required FeatureState State { get; init; }

    /// <summary>中文短句，不含异常消息。</summary>
    public string? LastError { get; init; }

    public required int ConsecutiveFailures { get; init; }

    public DateTimeOffset? NextRetryAt { get; init; }
}
