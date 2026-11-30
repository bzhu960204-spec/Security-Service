using Bulwark.Core.Diagnostics;

namespace Bulwark.Service.Ipc;

/// <summary>
/// 当前 RPC 调用的关联 ID（ADR-0009 §3）。单例；值保存在 AsyncLocal 中，随每次调用的异步流传递，
/// 由 <see cref="BulwarkJsonRpc"/> 在分发请求时设置。
/// </summary>
internal sealed class RpcCallContext : ICorrelationContext
{
    private readonly AsyncLocal<string?> _current = new();

    public string? CurrentCorrelationId => _current.Value;

    /// <summary>只影响当前及其后续的异步流。</summary>
    public void Set(string? correlationId) => _current.Value = correlationId;
}
