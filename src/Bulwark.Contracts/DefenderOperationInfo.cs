namespace Bulwark.Contracts;

/// <summary>正在进行的 Defender 操作。</summary>
public sealed record DefenderOperationInfo
{
    public required DefenderOperationKind Operation { get; init; }

    public required DateTimeOffset StartedAt { get; init; }
}
