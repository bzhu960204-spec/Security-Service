namespace Bulwark.Core.Boot;

/// <summary>拖慢开机的一项（Diagnostics-Performance 事件 101–110）。</summary>
/// <param name="Name">文件名或服务名。</param>
public sealed record BootDegradation(
    BootDegradationKind Kind,
    string Name,
    string? FriendlyName,
    long TotalTimeMs,
    long DegradationTimeMs);
