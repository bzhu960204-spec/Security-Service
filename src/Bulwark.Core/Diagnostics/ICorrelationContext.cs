namespace Bulwark.Core.Diagnostics;

/// <summary>当前调用的关联 ID（ADR-0009 §3、ADR-0007 §4）。</summary>
public interface ICorrelationContext
{
    /// <summary>当前 RPC 调用的关联 ID；不在 RPC 调用中（后台任务）时为 null。</summary>
    string? CurrentCorrelationId { get; }
}
