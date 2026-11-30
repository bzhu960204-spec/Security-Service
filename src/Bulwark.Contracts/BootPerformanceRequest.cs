namespace Bulwark.Contracts;

public sealed record BootPerformanceRequest
{
    public const int MinCount = 1;
    public const int MaxCount = 30;

    /// <summary>最近几次开机，1–30。</summary>
    public int Count { get; init; } = 10;
}
