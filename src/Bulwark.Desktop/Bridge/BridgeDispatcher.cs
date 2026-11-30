using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Ipc;

using Microsoft.Extensions.Logging;

namespace Bulwark.Desktop.Bridge;

/// <summary>
/// 网页与服务之间的白名单桥接（ADR-0008 §4）。只处理来自应用源的 request 消息，
/// 只调用处理表中登记的方法；不存在按名称转发任意方法的路径。与 WebView2 解耦，便于单元测试。
/// </summary>
public sealed partial class BridgeDispatcher
{
    private const string RequestType = "request";

    private readonly Uri _allowedOrigin;
    private readonly int _maxMessageBytes;
    private readonly IBridgeBackend _backend;
    private readonly ILogger<BridgeDispatcher> _logger;
    private readonly Dictionary<string, Func<CancellationToken, Task<object?>>> _handlers;

    public BridgeDispatcher(BridgeOptions options, IBridgeBackend backend, ILogger<BridgeDispatcher> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(backend);
        ArgumentNullException.ThrowIfNull(logger);

        if (!Uri.TryCreate(options.AllowedOrigin, UriKind.Absolute, out var allowedOrigin))
        {
            throw new ArgumentException("The allowed origin must be an absolute URI.", nameof(options));
        }

        _allowedOrigin = allowedOrigin;
        _maxMessageBytes = options.MaxMessageBytes;
        _backend = backend;
        _logger = logger;
        _handlers = new Dictionary<string, Func<CancellationToken, Task<object?>>>(StringComparer.Ordinal)
        {
            ["shell.getInfo"] = _ => Task.FromResult<object?>(_backend.GetShellInfo()),
            ["user.getServerInfo"] = async cancellationToken =>
                await RequireUserApi().GetServerInfoAsync(cancellationToken).ConfigureAwait(false),
            ["user.getSafetyStatus"] = async cancellationToken =>
                await RequireUserApi().GetSafetyStatusAsync(cancellationToken).ConfigureAwait(false),
        };
    }

    /// <summary>
    /// sourceUri：WebMessageReceived 的 Source；messageJson：WebMessageAsJson。
    /// 返回要回发的 JSON；返回 null 表示丢弃（来源不符、过大、无法解析、不是 request）。
    /// </summary>
    public async Task<string?> HandleAsync(string sourceUri, string messageJson, CancellationToken cancellationToken)
    {
        if (!IsAllowedOrigin(sourceUri))
        {
            LogRejectedOrigin();
            return null;
        }

        if (Encoding.UTF8.GetByteCount(messageJson) > _maxMessageBytes)
        {
            LogOversizedMessage();
            return null;
        }

        if (!TryParseRequest(messageJson, out var id, out var method))
        {
            LogInvalidMessage();
            return null;
        }

        try
        {
            if (!_handlers.TryGetValue(method, out var handler))
            {
                return CreateError(id, RpcErrorCodes.MethodNotAllowed, "界面请求的操作不被允许。", null);
            }

            var result = await handler(cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Serialize(new SuccessResponse("response", id, result), BulwarkJson.Options);
        }
        catch (BulwarkRpcException ex)
        {
            return CreateError(id, ex.Code, ex.Message, ex.CorrelationId);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // ADR-0006：桥接器分发边界。不把异常消息返回给网页
            LogHandlerFailed(ex, method);
            return CreateError(id, RpcErrorCodes.InternalError, "界面外壳内部错误", null);
        }
    }

    /// <summary>构造 event 消息的 JSON。</summary>
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "任务卡规定的实例方法签名")]
    public string CreateEvent(string name, object payload) =>
        JsonSerializer.Serialize(new EventMessage("event", name, payload), BulwarkJson.Options);

    private IUserApi RequireUserApi() =>
        _backend.UserApi ?? throw new BulwarkRpcException(RpcErrorCodes.ServiceUnavailable, "无法连接壁垒服务");

    // 只比较 scheme + host + port，不比较路径
    private bool IsAllowedOrigin(string? sourceUri) => OriginMatcher.Matches(_allowedOrigin, sourceUri);

    private static bool TryParseRequest(string messageJson, out string id, out string method)
    {
        id = string.Empty;
        method = string.Empty;
        try
        {
            using var document = JsonDocument.Parse(messageJson);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("type", out var type)
                || type.ValueKind != JsonValueKind.String
                || type.GetString() != RequestType
                || !root.TryGetProperty("id", out var idElement)
                || idElement.ValueKind != JsonValueKind.String
                || string.IsNullOrEmpty(idElement.GetString()))
            {
                return false;
            }

            id = idElement.GetString() ?? string.Empty;
            if (root.TryGetProperty("method", out var methodElement) && methodElement.ValueKind == JsonValueKind.String)
            {
                method = methodElement.GetString() ?? string.Empty;
            }

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string CreateError(string id, int code, string message, string? correlationId) =>
        JsonSerializer.Serialize(
            new ErrorResponse("response", id, new BridgeError(code, message, correlationId)),
            BulwarkJson.Options);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Dropped a bridge message from an unexpected origin")]
    private partial void LogRejectedOrigin();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Dropped a bridge message that exceeds the size limit")]
    private partial void LogOversizedMessage();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Dropped a malformed bridge message")]
    private partial void LogInvalidMessage();

    [LoggerMessage(Level = LogLevel.Error, Message = "Bridge method {Method} failed")]
    private partial void LogHandlerFailed(Exception exception, string method);

    private sealed record SuccessResponse(string Type, string Id, object? Result);

    private sealed record ErrorResponse(string Type, string Id, BridgeError Error);

    private sealed record BridgeError(int Code, string Message, string? CorrelationId);

    private sealed record EventMessage(string Type, string Name, object Payload);
}
