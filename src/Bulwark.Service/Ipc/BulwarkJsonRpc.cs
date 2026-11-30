using Bulwark.Contracts;

using Microsoft.Extensions.Logging;

using StreamJsonRpc;
using StreamJsonRpc.Protocol;

namespace Bulwark.Service.Ipc;

/// <summary>
/// 服务端 JsonRpc（ADR-0006 §3、ADR-0007 §4、ADR-0009 §3）：每次调用生成 CorrelationId，写入 <see cref="RpcCallContext"/>
/// 并以日志 scope 附加；非 <see cref="LocalRpcException"/> 的异常统一映射为 InternalError，不向客户端泄露异常消息和堆栈。
/// </summary>
internal sealed partial class BulwarkJsonRpc(IJsonRpcMessageHandler messageHandler, ILogger logger, RpcCallContext callContext) : JsonRpc(messageHandler)
{
    protected override async ValueTask<JsonRpcMessage> DispatchRequestAsync(JsonRpcRequest request, TargetMethod targetMethod, CancellationToken cancellationToken)
    {
        var correlationId = ShortId.New();
        // AsyncLocal：随本次调用的异步流传递到目标方法和 CreateErrorDetails，日志 scope、错误数据、审计事件读到的是同一个值
        callContext.Set(correlationId);
        using var scope = logger.BeginScope(new KeyValuePair<string, object?>[] { new("CorrelationId", correlationId) });
        LogDispatching(request.Method);

        // 必须在任何会让出的 await 之前调用基类（StreamJsonRpc 要求，以保持消息顺序）
        return await base.DispatchRequestAsync(request, targetMethod, cancellationToken).ConfigureAwait(false);
    }

    protected override JsonRpcError.ErrorDetail CreateErrorDetails(JsonRpcRequest request, Exception exception)
    {
        var correlationId = callContext.CurrentCorrelationId ?? ShortId.New();

        switch (exception)
        {
            case LocalRpcException local:
                return new JsonRpcError.ErrorDetail
                {
                    Code = (JsonRpcErrorCode)local.ErrorCode,
                    Message = local.Message,
                    Data = new RpcErrorData(correlationId),
                };

            case OperationCanceledException:
                return new JsonRpcError.ErrorDetail
                {
                    Code = JsonRpcErrorCode.RequestCanceled,
                    Message = "请求已取消。",
                };

            default:
                LogInternalError(exception, request.Method, correlationId);
                return new JsonRpcError.ErrorDetail
                {
                    Code = (JsonRpcErrorCode)RpcErrorCodes.InternalError,
                    Message = $"服务内部错误（关联 ID：{correlationId}）",
                    Data = new RpcErrorData(correlationId),
                };
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "RPC call {Method}")]
    private partial void LogDispatching(string? method);

    [LoggerMessage(Level = LogLevel.Error, Message = "RPC call {Method} failed with an internal error (correlation {CorrelationId})")]
    private partial void LogInternalError(Exception exception, string? method, string correlationId);
}
