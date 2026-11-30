using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance;

/// <summary>合规事实采集（T1.20 在 Platform.Windows 中实现）。只读系统（ADR-0010 §1）。</summary>
public interface IComplianceFactSource
{
    /// <summary>不抛出异常（取消除外）：每组事实的失败都表现为 <see cref="Fact{T}.Unavailable(string)"/>。</summary>
    Task<ComplianceFacts> CollectAsync(CancellationToken cancellationToken);
}
