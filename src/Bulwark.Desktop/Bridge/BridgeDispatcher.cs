using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

using Bulwark.Contracts;
using Bulwark.Desktop.Notifications;
using Bulwark.Ipc;

using Microsoft.Extensions.Logging;

namespace Bulwark.Desktop.Bridge;

/// <summary>
/// 网页与服务之间的白名单桥接（ADR-0008 §4）。只处理来自应用源的 request 消息，
/// 只调用处理表中登记的方法；不存在按名称转发任意方法的路径。与 WebView2 解耦，便于单元测试。
/// </summary>
public sealed partial class BridgeDispatcher
{
    /// <summary>服务端推送转发给网页时的事件名（ADR-0009 §4）。</summary>
    public const string ServerNotificationEventName = "server.notification";

    /// <summary>让网页跳转到应用内路由的事件名（T1.13，点击系统通知后打开事件页面）。</summary>
    public const string NavigateEventName = "shell.navigate";

    private const string RequestType = "request";
    private const string InvalidArgumentMessage = "界面请求的参数无效。";

    // 与 IPC 相同的选项，另外拒绝多余字段（ADR-0009 §5.1）
    private static readonly JsonSerializerOptions ParamsOptions = new(BulwarkJson.Options)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private readonly Uri _allowedOrigin;
    private readonly int _maxMessageBytes;
    private readonly IBridgeBackend _backend;
    private readonly ILogger<BridgeDispatcher> _logger;
    private readonly Dictionary<string, Func<JsonElement?, CancellationToken, Task<object?>>> _handlers;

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

        // 白名单：user.* 只转发到 IUserApi 的只读方法；IAdminApi 永远不在这里出现（ADR-0008 §4）
        _handlers = new Dictionary<string, Func<JsonElement?, CancellationToken, Task<object?>>>(StringComparer.Ordinal)
        {
            ["shell.getInfo"] = NoParams(_ => Task.FromResult<object?>(_backend.GetShellInfo())),
            ["shell.runAdminCommand"] = WithParams<AdminCommandRequest>(async (request, cancellationToken) =>
                await _backend.RunAdminCommandAsync(request, cancellationToken).ConfigureAwait(false)),
            ["shell.getPreferences"] = NoParams(async cancellationToken =>
                await _backend.GetPreferencesAsync(cancellationToken).ConfigureAwait(false)),
            ["shell.setPreferences"] = WithParams<DesktopPreferences>(async (preferences, cancellationToken) =>
                await _backend.SetPreferencesAsync(preferences, cancellationToken).ConfigureAwait(false)),
            ["user.getServerInfo"] = NoParams(async cancellationToken =>
                await RequireUserApi().GetServerInfoAsync(cancellationToken).ConfigureAwait(false)),
            ["user.getSafetyStatus"] = NoParams(async cancellationToken =>
                await RequireUserApi().GetSafetyStatusAsync(cancellationToken).ConfigureAwait(false)),
            ["user.getFeatures"] = NoParams(async cancellationToken =>
                await RequireUserApi().GetFeaturesAsync(cancellationToken).ConfigureAwait(false)),
            ["user.queryEvents"] = WithParams<EventQueryRequest>(async (request, cancellationToken) =>
                await RequireUserApi().QueryEventsAsync(request, cancellationToken).ConfigureAwait(false)),
            ["user.getEventStats"] = WithParams<EventStatsRequest>(async (request, cancellationToken) =>
                await RequireUserApi().GetEventStatsAsync(request, cancellationToken).ConfigureAwait(false)),
            ["user.queryMutations"] = WithParams<MutationQueryRequest>(async (request, cancellationToken) =>
                await RequireUserApi().QueryMutationsAsync(request, cancellationToken).ConfigureAwait(false)),
            ["user.getComplianceReport"] = NoParams(async cancellationToken =>
                await RequireUserApi().GetComplianceReportAsync(cancellationToken).ConfigureAwait(false)),
            ["user.runComplianceCheck"] = NoParams(async cancellationToken =>
                await RequireUserApi().RunComplianceCheckAsync(cancellationToken).ConfigureAwait(false)),
            ["user.getBootPerformance"] = WithParams<BootPerformanceRequest>(async (request, cancellationToken) =>
                await RequireUserApi().GetBootPerformanceAsync(request, cancellationToken).ConfigureAwait(false)),
            ["user.getDefenderStatus"] = NoParams(async cancellationToken =>
                await RequireUserApi().GetDefenderStatusAsync(cancellationToken).ConfigureAwait(false)),
            ["user.getDefenderThreats"] = NoParams(async cancellationToken =>
                await RequireUserApi().GetDefenderThreatsAsync(cancellationToken).ConfigureAwait(false)),

            // ADR-0009 §6 登记的 Operate 请求；枚举也接受数字，未定义的值在这里就拒绝
            ["user.startDefenderScan"] = WithParams<StartDefenderScanRequest>(async (request, cancellationToken) =>
                await RequireUserApi().StartDefenderScanAsync(
                    Enum.IsDefined(request.Kind) ? request : throw InvalidArgument(),
                    cancellationToken).ConfigureAwait(false)),
            ["user.updateDefenderSignatures"] = NoParams(async cancellationToken =>
                await RequireUserApi().UpdateDefenderSignaturesAsync(cancellationToken).ConfigureAwait(false)),

            ["user.getSysmonStatus"] = NoParams(async cancellationToken =>
                await RequireUserApi().GetSysmonStatusAsync(cancellationToken).ConfigureAwait(false)),
            ["user.queryProcessActivity"] = WithParams<ActivityQuery>(async (query, cancellationToken) =>
                await RequireUserApi().QueryProcessActivityAsync(query, cancellationToken).ConfigureAwait(false)),
            ["user.queryNetworkActivity"] = WithParams<ActivityQuery>(async (query, cancellationToken) =>
                await RequireUserApi().QueryNetworkActivityAsync(query, cancellationToken).ConfigureAwait(false)),
        };
    }

    /// <summary>白名单中的方法名（测试用）。</summary>
    internal IReadOnlyCollection<string> MethodNames => _handlers.Keys;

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

        if (!TryParseRequest(messageJson, out var id, out var method, out var parameters))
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

            var result = await handler(parameters, cancellationToken).ConfigureAwait(false);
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

    /// <summary>服务端推送 → 桥接事件 server.notification；payload 只有 topic 与 maxSeverity（推送只是提示，ADR-0009 §4）。</summary>
    public string CreateServerNotificationEvent(ServerNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        return CreateEvent(ServerNotificationEventName, new ServerNotificationPayload(notification.Topic, notification.MaxSeverity));
    }

    /// <summary>shell.navigate 事件；路径只能是以单个 / 开头的应用内路由，不接受外部 URL。</summary>
    public string CreateNavigateEvent(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (path[0] != '/' || path.StartsWith("//", StringComparison.Ordinal) || path.Contains('\\', StringComparison.Ordinal))
        {
            throw new ArgumentException("The path must be an in-app route starting with '/'.", nameof(path));
        }

        return CreateEvent(NavigateEventName, new NavigatePayload(path));
    }

    // 无参数方法：params 缺省、null 或 {} 才接受
    private static Func<JsonElement?, CancellationToken, Task<object?>> NoParams(Func<CancellationToken, Task<object?>> handler) =>
        (parameters, cancellationToken) =>
        {
            if (parameters is { } element
                && element.ValueKind != JsonValueKind.Null
                && (element.ValueKind != JsonValueKind.Object || element.EnumerateObject().Any()))
            {
                throw InvalidArgument();
            }

            return handler(cancellationToken);
        };

    // 有参数方法：反序列化为具体请求类型（多余字段、类型错误、缺必填一律拒绝），失败时不调用后端
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "任务卡规定的实例方法签名")]
    private Func<JsonElement?, CancellationToken, Task<object?>> WithParams<TRequest>(Func<TRequest, CancellationToken, Task<object?>> handler)
        where TRequest : class =>
        (parameters, cancellationToken) =>
        {
            if (parameters is not { ValueKind: JsonValueKind.Object } element)
            {
                throw InvalidArgument();
            }

            TRequest? request;
            try
            {
                request = element.Deserialize<TRequest>(ParamsOptions);
            }
            catch (JsonException ex)
            {
                throw InvalidArgument(ex);
            }

            return request is null ? throw InvalidArgument() : handler(request, cancellationToken);
        };

    private static BulwarkRpcException InvalidArgument(Exception? innerException = null) =>
        new(RpcErrorCodes.InvalidArgument, InvalidArgumentMessage, innerException: innerException);

    private IUserApi RequireUserApi() =>
        _backend.UserApi ?? throw new BulwarkRpcException(RpcErrorCodes.ServiceUnavailable, "无法连接壁垒服务");

    // 只比较 scheme + host + port，不比较路径
    private bool IsAllowedOrigin(string? sourceUri) => OriginMatcher.Matches(_allowedOrigin, sourceUri);

    private static bool TryParseRequest(string messageJson, out string id, out string method, out JsonElement? parameters)
    {
        id = string.Empty;
        method = string.Empty;
        parameters = null;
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

            if (root.TryGetProperty("params", out var paramsElement))
            {
                // 文档随后释放，必须复制
                parameters = paramsElement.Clone();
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

    private sealed record ServerNotificationPayload(NotificationTopic Topic, EventSeverityLevel? MaxSeverity);

    private sealed record NavigatePayload(string Path);
}
