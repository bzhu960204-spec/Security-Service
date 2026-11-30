namespace Bulwark.Contracts;

/// <summary>开机耗时查询结果。日志不可读时 Available 为 false，UnavailableReason 是中文原因。</summary>
public sealed record BootPerformanceInfo
{
    public required bool Available { get; init; }

    public string? UnavailableReason { get; init; }

    /// <summary>按开机时间倒序。</summary>
    public required IReadOnlyList<BootRecordInfo> Boots { get; init; }
}
