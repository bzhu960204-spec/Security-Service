namespace Bulwark.Core.Autostart;

/// <summary>一个自启动项（ADR-0011 §1）。</summary>
public sealed record AutostartEntry
{
    /// <summary>稳定标识，见 <see cref="AutostartKey"/>。</summary>
    public required string Key { get; init; }

    public required AutostartKind Kind { get; init; }

    public required AutostartScope Scope { get; init; }

    /// <summary>Scope == User 时为该用户的 SID。</summary>
    public string? UserSid { get; init; }

    /// <summary>人类可读：注册表键完整路径 / 文件夹路径 / 任务路径 / 服务注册表键。</summary>
    public required string Location { get; init; }

    /// <summary>值名 / 文件名 / 任务名 / 服务名。</summary>
    public required string Name { get; init; }

    /// <summary>原始数据：命令行、快捷方式目标 + 参数、服务 ImagePath 等。</summary>
    public required string Command { get; init; }

    /// <summary>解析出的“真正被执行的文件”完整路径（ADR-0011 §3.2）；无法解析为 null。</summary>
    public string? ImagePath { get; init; }

    /// <summary>命令由脚本宿主执行、无法确定目标（ADR-0011 §3.2）。</summary>
    public bool IsScriptHost { get; init; }

    public required bool Enabled { get; init; }

    /// <summary>ImagePath 为 null 时为 null。</summary>
    public SignatureInfo? Signature { get; init; }

    /// <summary>中文补充：服务启动类型、任务触发器摘要等。</summary>
    public string? Detail { get; init; }
}
