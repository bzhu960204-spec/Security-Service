namespace Bulwark.Contracts;

/// <summary>网络连接记录。</summary>
public sealed record NetworkActivityInfo
{
    public required long Id { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }

    public required int ProcessId { get; init; }

    public required string Image { get; init; }

    public string? UserName { get; init; }

    public required string Protocol { get; init; }

    /// <summary>true：本机发起；false：入站。</summary>
    public required bool Initiated { get; init; }

    public required string DestinationIp { get; init; }

    public string? DestinationHostname { get; init; }

    public required int DestinationPort { get; init; }
}
