namespace Bulwark.Contracts;

/// <summary>不包含 DataJson、ActorSid（ADR-0003 已知限制，用户管道不暴露）。</summary>
public sealed record SecurityEventInfo
{
    public required long Id { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }

    public required string Category { get; init; }

    public required string Kind { get; init; }

    public required EventSeverityLevel Severity { get; init; }

    public string? Feature { get; init; }

    public required EventOutcomeValue Outcome { get; init; }

    public string? Subject { get; init; }

    public required string Summary { get; init; }

    public string? CorrelationId { get; init; }
}
