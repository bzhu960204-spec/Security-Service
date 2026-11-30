namespace Bulwark.Core.Activity;

/// <summary>Sysmon 事件 3（网络连接），与 network_activity 表一一对应（ADR-0012 §3）。</summary>
public sealed record NetworkActivity
{
    /// <summary>写入时忽略。</summary>
    public long Id { get; init; }

    /// <summary>Sysmon 事件的 EventRecordID。</summary>
    public required long RecordId { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }

    public required string ProcessGuid { get; init; }

    public required int ProcessId { get; init; }

    public required string Image { get; init; }

    /// <summary>域\名称。</summary>
    public string? UserName { get; init; }

    /// <summary>tcp / udp。</summary>
    public required string Protocol { get; init; }

    /// <summary>true：本机发起。</summary>
    public required bool Initiated { get; init; }

    public required string SourceIp { get; init; }

    public required int SourcePort { get; init; }

    public required string DestinationIp { get; init; }

    public string? DestinationHostname { get; init; }

    public required int DestinationPort { get; init; }
}
