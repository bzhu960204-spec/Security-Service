namespace Bulwark.Contracts;

/// <summary>Sysmon 的检测结果（ADR-0012 §1）。壁垒不执行 Sysmon：命令由用户自己在管理员终端执行。</summary>
public sealed record SysmonStatusInfo
{
    public required SysmonStateValue State { get; init; }

    public string? Version { get; init; }

    public required SysmonConfigStateValue Config { get; init; }

    public string? RecommendedConfigPath { get; init; }

    /// <summary>服务端生成：Sysmon64.exe -accepteula -i "&lt;RecommendedConfigPath&gt;"</summary>
    public required string InstallCommand { get; init; }

    /// <summary>服务端生成：Sysmon64.exe -c "&lt;RecommendedConfigPath&gt;"</summary>
    public required string UpdateConfigCommand { get; init; }
}
