namespace Bulwark.Desktop.Services;

/// <summary>重连间隔（ADR-0008 §8）：1、2、5、10 秒，之后每 10 秒。</summary>
internal static class ReconnectSchedule
{
    private static readonly TimeSpan[] Delays =
    [
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10),
    ];

    /// <param name="failureCount">自上次成功连接以来已经失败的次数（从 0 开始）。</param>
    public static TimeSpan GetDelay(int failureCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(failureCount);
        return Delays[Math.Min(failureCount, Delays.Length - 1)];
    }
}
