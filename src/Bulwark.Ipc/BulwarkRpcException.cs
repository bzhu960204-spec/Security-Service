namespace Bulwark.Ipc;

/// <summary>客户端看到的唯一 RPC 错误类型（ADR-0006 §3）。<see cref="Code"/> 取自 RpcErrorCodes。</summary>
public sealed class BulwarkRpcException : Exception
{
    public BulwarkRpcException(int code, string message, string? correlationId = null, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
        CorrelationId = correlationId;
    }

    public int Code { get; }

    public string? CorrelationId { get; }
}
