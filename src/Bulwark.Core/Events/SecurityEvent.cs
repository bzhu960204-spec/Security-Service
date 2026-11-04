using Bulwark.Core.Safety;

namespace Bulwark.Core.Events;

public sealed record SecurityEvent
{
    /// <summary>写入时忽略，由数据库分配。</summary>
    public long Id { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }

    public required string Category { get; init; }

    public required string Kind { get; init; }

    public required EventSeverity Severity { get; init; }

    public FeatureId? Feature { get; init; }

    public FeatureMode? EffectiveMode { get; init; }

    public required EventOutcome Outcome { get; init; }

    /// <summary>事件对象：路径、注册表键等。</summary>
    public string? Subject { get; init; }

    /// <summary>面向用户的中文摘要。</summary>
    public required string Summary { get; init; }

    public string? DataJson { get; init; }

    public string? CorrelationId { get; init; }

    public string? ActorSid { get; init; }
}
