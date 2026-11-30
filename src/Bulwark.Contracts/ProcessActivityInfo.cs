namespace Bulwark.Contracts;

/// <summary>进程启动记录。调用方无权查看命令行时 CommandLine 为 null、CommandLineRedacted 为 true（ADR-0012 §4）。</summary>
public sealed record ProcessActivityInfo
{
    public required long Id { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }

    public required int ProcessId { get; init; }

    public required string Image { get; init; }

    public string? CommandLine { get; init; }

    public required bool CommandLineRedacted { get; init; }

    public string? UserName { get; init; }

    public string? IntegrityLevel { get; init; }

    public string? Company { get; init; }

    public string? Description { get; init; }

    public string? ParentImage { get; init; }
}
