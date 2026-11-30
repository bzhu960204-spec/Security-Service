using Bulwark.Core.Safety;

namespace Bulwark.Service.Safety;

internal static class SafetyText
{
    public static string Describe(SafetyCeiling ceiling) => ceiling switch
    {
        SafetyCeiling.Off => "已完全禁用",
        SafetyCeiling.ObserveOnly => "只记录模式",
        SafetyCeiling.Full => "完全保护",
        _ => ceiling.ToString(),
    };
}
