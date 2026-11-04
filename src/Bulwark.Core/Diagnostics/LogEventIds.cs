namespace Bulwark.Core.Diagnostics;

/// <summary>日志事件 ID（ADR-0007 §3）。修改此处必须先修改 ADR。</summary>
public static class LogEventIds
{
    /// <summary>服务启动。</summary>
    public const int ServiceStarted = 1000;

    /// <summary>服务停止。</summary>
    public const int ServiceStopped = 1001;

    /// <summary>未处理异常、致命错误。</summary>
    public const int Fatal = 1900;

    /// <summary>鉴权异常（无法识别调用方、管理员管道出现非管理员、管道被抢注）。</summary>
    public const int AuthAnomaly = 2001;

    /// <summary>安全上限降低 / 紧急开关触发。</summary>
    public const int SafetyCeilingLowered = 3001;

    /// <summary>不受信任的配置被忽略；数据根目录不受信任（降级模式）。</summary>
    public const int UntrustedConfiguration = 3002;
}
