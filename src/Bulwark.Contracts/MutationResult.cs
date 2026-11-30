namespace Bulwark.Contracts;

public sealed record MutationResult
{
    public required MutationDispositionValue Disposition { get; init; }

    public long? MutationId { get; init; }

    /// <summary>中文短句；失败时附关联 ID。</summary>
    public string? Message { get; init; }
}
