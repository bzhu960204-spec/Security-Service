using Bulwark.Contracts;

namespace Bulwark.Cli.Status;

/// <summary>安全状态的中文显示（与界面一致）。</summary>
internal static class SafetyText
{
    public static string Describe(SafetyCeiling ceiling) => ceiling switch
    {
        SafetyCeiling.Off => "已完全禁用",
        SafetyCeiling.ObserveOnly => "只记录模式",
        SafetyCeiling.Full => "完全保护",
        _ => ceiling.ToString(),
    };

    public static string SourceName(string name) => name switch
    {
        "Baseline" => "默认基线",
        "TrustedFile" => "机器配置文件",
        "EnvironmentVariable" => "环境变量 BULWARK_SAFETY_CEILING",
        "HostProfile" => "主机类型（公司电脑）",
        "PanicFlag" => "紧急开关标记",
        "RuntimePanic" => "紧急开关（本次运行）",
        "UntrustedDataRoot" => "数据目录不受信任",
        _ => name,
    };
}
