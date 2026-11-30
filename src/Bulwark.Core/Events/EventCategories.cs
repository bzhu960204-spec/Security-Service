namespace Bulwark.Core.Events;

public static class EventCategories
{
    public const string System = "system";
    public const string Audit = "audit";
    public const string Mutation = "mutation";
    public const string Defender = "defender";
    public const string Compliance = "compliance";
    public const string Autostart = "autostart";
    public const string Activity = "activity";

    private static readonly HashSet<string> Known = new(StringComparer.Ordinal)
    {
        System,
        Audit,
        Mutation,
        Defender,
        Compliance,
        Autostart,
        Activity,
    };

    /// <summary>是否为本类定义的类别（区分大小写）。查询接口用它校验外部传入的类别。</summary>
    public static bool IsKnown(string? category) => category is not null && Known.Contains(category);
}
