namespace Bulwark.Core.Boot;

/// <summary>Microsoft-Windows-Diagnostics-Performance/Operational 中与开机有关的事件 ID 与字段名。</summary>
public static class BootEventIds
{
    public const int BootCompleted = 100;
    public const int Application = 101;
    public const int Driver = 102;
    public const int Service = 103;
    public const int FirstOther = 106;
    public const int LastOther = 110;

    public const int First = BootCompleted;
    public const int Last = LastOther;

    public const string BootStartTime = "BootStartTime";
    public const string BootTime = "BootTime";
    public const string MainPathBootTime = "MainPathBootTime";
    public const string BootPostBootTime = "BootPostBootTime";
    public const string Name = "Name";
    public const string FriendlyName = "FriendlyName";
    public const string TotalTime = "TotalTime";
    public const string DegradationTime = "DegradationTime";

    public static IReadOnlyList<string> FieldNames { get; } =
    [
        BootStartTime,
        BootTime,
        MainPathBootTime,
        BootPostBootTime,
        Name,
        FriendlyName,
        TotalTime,
        DegradationTime,
    ];
}
