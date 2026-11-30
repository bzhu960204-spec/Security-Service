using Bulwark.Core.Compliance;

namespace Bulwark.Service.Compliance;

/// <summary>运行一次合规检查（<see cref="ComplianceService"/> 实现；<see cref="ComplianceMonitor"/> 依赖此接口以便测试）。</summary>
internal interface IComplianceRunner
{
    /// <param name="trigger">"auto"（定时）/ "user"（按需）。</param>
    Task<ComplianceReport> RunAsync(string trigger, CancellationToken cancellationToken);
}
