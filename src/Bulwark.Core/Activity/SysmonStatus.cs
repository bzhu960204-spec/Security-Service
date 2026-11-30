namespace Bulwark.Core.Activity;

/// <summary>Sysmon 的检测结果（ADR-0012 §1）。</summary>
/// <param name="State">安装与运行状态。</param>
/// <param name="Version">Sysmon 二进制的文件版本；未安装或无法读取时为 null。</param>
/// <param name="BinaryPath">Sysmon 服务的二进制路径；未安装或无法解析时为 null。</param>
/// <param name="Config">当前配置是否为推荐配置。</param>
/// <param name="RecommendedConfigPath">随壁垒提供的推荐配置文件路径。</param>
public sealed record SysmonStatus(SysmonState State, string? Version, string? BinaryPath, SysmonConfigState Config, string? RecommendedConfigPath);
