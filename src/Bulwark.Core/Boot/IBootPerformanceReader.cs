namespace Bulwark.Core.Boot;

/// <summary>读取开机性能诊断日志（按需只读查询，ADR-0009 §1.1）。</summary>
public interface IBootPerformanceReader
{
    /// <summary>最近 count 次开机，按时间倒序。日志不可读 → <see cref="BootPerformanceUnavailableException"/>。</summary>
    Task<IReadOnlyList<BootRecord>> ReadAsync(int count, CancellationToken cancellationToken);
}
