namespace Bulwark.Core.Boot;

/// <summary>开机性能日志不可读（无权限、日志不存在等）。Message 是给用户看的中文原因。</summary>
public sealed class BootPerformanceUnavailableException : Exception
{
    public BootPerformanceUnavailableException()
        : base("无法读取开机性能诊断日志。")
    {
    }

    public BootPerformanceUnavailableException(string message)
        : base(message)
    {
    }

    public BootPerformanceUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
