namespace Bulwark.Core.Safety;

/// <summary>字段与 ADR-0005 §6 的 mutations 表一一对应。</summary>
public sealed record MutationRecord
{
    public long Id { get; init; }

    public required FeatureId Feature { get; init; }

    public required MutationKind Kind { get; init; }

    public required string Subject { get; init; }

    public required string Description { get; init; }

    /// <summary>null 表示本质上不可撤销，不参与撤销和紧急开关。</summary>
    public UndoRecord? Undo { get; init; }

    public required MutationStatus Status { get; init; }

    public string? Error { get; init; }

    public required string Trigger { get; init; }

    public string? CorrelationId { get; init; }

    public string? ActorSid { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? AppliedAt { get; init; }

    public DateTimeOffset? RevertedAt { get; init; }
}
