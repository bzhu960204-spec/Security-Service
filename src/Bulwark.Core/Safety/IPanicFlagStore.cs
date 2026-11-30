namespace Bulwark.Core.Safety;

/// <summary>紧急开关标记 panic.flag。Core 不调用文件系统，由 Platform.Windows 的 PanicFlag 实现。</summary>
public interface IPanicFlagStore
{
    /// <summary>不做信任检查：降低上限的来源不需要信任（ADR-0004 §2）。</summary>
    bool Exists();

    void Write(string? reason, DateTimeOffset at);

    void Clear();
}
