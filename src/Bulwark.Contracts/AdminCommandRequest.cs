namespace Bulwark.Contracts;

/// <summary>桥接方法 shell.runAdminCommand 的参数。每个命令只允许它需要的字段，其他字段必须为 null（ADR-0009 §5.2）。</summary>
public sealed record AdminCommandRequest
{
    public required AdminCommand Command { get; init; }

    /// <summary>SetFeatureMode、RestartFeature。</summary>
    public string? Feature { get; init; }

    /// <summary>SetFeatureMode。</summary>
    public FeatureMode? Mode { get; init; }

    /// <summary>ComplianceFix。</summary>
    public string? CheckId { get; init; }

    /// <summary>RevertMutation。</summary>
    public long? MutationId { get; init; }

    /// <summary>AllowAutostartChange。</summary>
    public long? ChangeId { get; init; }
}
