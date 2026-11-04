namespace Bulwark.Contracts;

/// <summary>随 RPC 错误返回的附加数据；ADR-0006 §3 规定为位置参数记录。</summary>
public sealed record RpcErrorData(string? CorrelationId);
