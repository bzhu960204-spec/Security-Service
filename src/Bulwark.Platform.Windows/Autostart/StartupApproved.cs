namespace Bulwark.Platform.Windows.Autostart;

/// <summary>
/// Explorer\StartupApproved 中的启用状态（ADR-0011 §2.1）：同名值第一个字节为偶数（0x02、0x06）或值不存在 → 启用；
/// 奇数（0x03 等）→ 禁用。值类型不对时按“不存在”处理。
/// </summary>
internal static class StartupApproved
{
    public static bool IsEnabled(object? value) =>
        value is not byte[] { Length: > 0 } data || (data[0] % 2) == 0;
}
