namespace Bulwark.Core.Activity;

/// <summary>Sysmon 事件日志不存在或无权读取。行为日志运行体收到后回到检测步骤，不算故障。</summary>
public sealed class SysmonLogUnavailableException : Exception
{
    public SysmonLogUnavailableException()
        : base("The Sysmon event log is not available.")
    {
    }

    public SysmonLogUnavailableException(string message)
        : base(message)
    {
    }

    public SysmonLogUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
