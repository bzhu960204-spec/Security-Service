namespace Bulwark.Contracts;

public sealed record PanicRequest
{
    public const int MaxReasonLength = 200;

    /// <summary>最多 200 字符，超出 → InvalidArgument。</summary>
    public string? Reason { get; init; }
}
