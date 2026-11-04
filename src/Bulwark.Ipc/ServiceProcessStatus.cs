namespace Bulwark.Ipc;

/// <summary>SCM 报告的服务进程状态；服务不存在时调用方使用 null。</summary>
internal sealed record ServiceProcessStatus(bool IsRunning, int ProcessId);
