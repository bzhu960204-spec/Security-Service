namespace Bulwark.Service.Ipc;

/// <summary>连接 ID 与关联 ID 使用的短 GUID（ADR-0007 §4）。</summary>
internal static class ShortId
{
    public static string New() => Guid.NewGuid().ToString("N")[..12];
}
