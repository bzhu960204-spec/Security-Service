namespace Bulwark.Contracts;

/// <summary>不包含撤销载荷、错误详情、ActorSid（用户管道不暴露）。</summary>
public sealed record MutationInfo
{
    public required long Id { get; init; }

    public required string Feature { get; init; }

    public required MutationKindValue Kind { get; init; }

    public required string Subject { get; init; }

    public required string Description { get; init; }

    public required MutationStatusValue Status { get; init; }

    /// <summary>有撤销信息且状态为 Applied / Unknown。</summary>
    public required bool Revertible { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? AppliedAt { get; init; }

    public DateTimeOffset? RevertedAt { get; init; }
}
