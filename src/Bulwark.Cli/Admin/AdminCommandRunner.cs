using Bulwark.Contracts;
using Bulwark.Ipc;

using Microsoft.Extensions.Logging;

namespace Bulwark.Cli.Admin;

/// <summary>
/// 管理员命令的统一流程（ADR-0009 §5.2）：已提权检查 → 连接管理员管道 → 调用 → 输出 → 退出码（ADR-0006 §7）。
/// 只打印异常的 Message（服务端保证是中文短句），不打印堆栈。
/// </summary>
internal static partial class AdminCommandRunner
{
    /// <summary>单次调用的默认超时（ADR-0002 §6）。</summary>
    internal static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(30);

    internal const string NotElevatedText = "请以管理员身份运行。";
    internal const string ForgedServiceText = "服务端身份校验失败，疑似伪造的壁垒服务，已断开连接。";
    internal const string TimeoutText = "调用壁垒服务超时。";

    /// <summary>
    /// 已提权检查（否 → 3）→ 连接管理员管道（--dev 时用 Dev 管道）→ 调用 action → 输出 → 退出码。
    /// BulwarkRpcException：ServiceUnavailable → 4，AccessDenied → 3，其他 → 1；ServerIdentityException → 1。
    /// </summary>
    public static Task<int> RunAsync(
        AdminCommandContext context,
        Func<IAdminApi, CancellationToken, Task<int>> action,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(action);

        if (!context.Elevation.IsElevated)
        {
            return WriteNotElevatedAsync(context);
        }

        return InvokeAsync(context, PipeChannel.Admin, (connection, token) => action(connection.Admin, token), cancellationToken);
    }

    /// <summary>同组的只读命令：不需要提权，连接用户管道；错误映射与 <see cref="RunAsync"/> 相同。</summary>
    public static Task<int> RunUserAsync(
        AdminCommandContext context,
        Func<IUserApi, CancellationToken, Task<int>> action,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(action);

        return InvokeAsync(context, PipeChannel.User, (connection, token) => action(connection.User, token), cancellationToken);
    }

    internal static int MapErrorCode(int rpcErrorCode) => rpcErrorCode switch
    {
        RpcErrorCodes.ServiceUnavailable => ExitCodes.ServiceUnavailable,
        RpcErrorCodes.AccessDenied => ExitCodes.AccessDenied,
        _ => ExitCodes.GeneralError,
    };

    private static async Task<int> WriteNotElevatedAsync(AdminCommandContext context)
    {
        await context.Error.WriteLineAsync(NotElevatedText);
        return ExitCodes.AccessDenied;
    }

    private static async Task<int> InvokeAsync(
        AdminCommandContext context,
        PipeChannel channel,
        Func<IBulwarkConnection, CancellationToken, Task<int>> action,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(CallTimeout);
        try
        {
            await using var connection = await context.Connections.ConnectAsync(channel, context.Development, timeout.Token);
            return await action(connection, timeout.Token);
        }
        catch (BulwarkRpcException ex)
        {
            LogRpcFailed(context.Logger, ex.Code, ex.CorrelationId);
            await context.Error.WriteLineAsync(ex.CorrelationId is null ? ex.Message : $"{ex.Message}（关联 ID：{ex.CorrelationId}）");
            return MapErrorCode(ex.Code);
        }
        catch (ServerIdentityException ex)
        {
            LogForgedService(context.Logger, ex);
            await context.Error.WriteLineAsync(ForgedServiceText);
            return ExitCodes.GeneralError;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogTimedOut(context.Logger);
            await context.Error.WriteLineAsync(TimeoutText);
            return ExitCodes.GeneralError;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Admin command failed with RPC error code {Code} (correlation ID {CorrelationId})")]
    private static partial void LogRpcFailed(ILogger logger, int code, string? correlationId);

    [LoggerMessage(Level = LogLevel.Critical, Message = "The service failed identity verification; it may be an impostor")]
    private static partial void LogForgedService(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Admin command timed out")]
    private static partial void LogTimedOut(ILogger logger);
}
