namespace Bulwark.Core.Activity;

/// <summary>Sysmon 事件 1（进程创建），与 process_activity 表一一对应（ADR-0012 §3）。</summary>
public sealed record ProcessActivity
{
    /// <summary>写入时忽略。</summary>
    public long Id { get; init; }

    /// <summary>Sysmon 事件的 EventRecordID。</summary>
    public required long RecordId { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }

    public required string ProcessGuid { get; init; }

    public required int ProcessId { get; init; }

    public required string Image { get; init; }

    /// <summary>可能包含密码：只存数据库，不写诊断日志（ADR-0007 §5）；用户管道上按 ADR-0012 §4 隐藏。</summary>
    public string? CommandLine { get; init; }

    public string? CurrentDirectory { get; init; }

    /// <summary>域\名称。</summary>
    public string? UserName { get; init; }

    public string? IntegrityLevel { get; init; }

    public string? Hashes { get; init; }

    public string? Company { get; init; }

    public string? Description { get; init; }

    public string? ParentProcessGuid { get; init; }

    public string? ParentImage { get; init; }
}
