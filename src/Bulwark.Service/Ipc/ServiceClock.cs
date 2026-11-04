namespace Bulwark.Service.Ipc;

/// <summary>记录服务启动时刻，并按注入的 TimeProvider 计算运行时长。必须在服务启动时创建（由 PipeServerHost 持有）。</summary>
public sealed class ServiceClock(TimeProvider timeProvider)
{
    public DateTimeOffset StartedAtUtc { get; } = timeProvider.GetUtcNow();

    public TimeSpan Uptime => timeProvider.GetUtcNow() - StartedAtUtc;
}
