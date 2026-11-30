namespace Bulwark.Contracts;

/// <summary>读取失败的位置（ADR-0011 §2.3）。Reason 为中文。</summary>
public sealed record AutostartSourceErrorInfo
{
    public required AutostartKindValue Kind { get; init; }

    public string? UserName { get; init; }

    public required string Reason { get; init; }
}
