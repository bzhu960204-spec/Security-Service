using System.IO.Pipes;

using Bulwark.Core.Diagnostics;
using Bulwark.Ipc;

using Microsoft.Extensions.Logging;

using StreamJsonRpc;

namespace Bulwark.Service.Ipc;

/// <summary>单个连接的处理：识别调用方 → 管理员管道再次检查 → 注册目标 → 等待连接结束。连接中的异常只关闭这个连接（ADR-0006 §4）。</summary>
internal sealed partial class ConnectionHandler
{
    private readonly ILogger<ConnectionHandler> logger;
    private readonly IServiceProvider services;
    private readonly RpcCallContext callContext;
    private readonly NotificationHub notifications;
    private readonly Func<NamedPipeServerStream, PipeChannel, CallerContext?> readCaller;

    public ConnectionHandler(
        ILogger<ConnectionHandler> logger,
        IServiceProvider services,
        RpcCallContext callContext,
        NotificationHub notifications)
        : this(logger, services, callContext, notifications, CallerIdentityReader.Read)
    {
    }

    // 测试用：注入识别调用方的方法
    internal ConnectionHandler(
        ILogger<ConnectionHandler> logger,
        IServiceProvider services,
        RpcCallContext callContext,
        NotificationHub notifications,
        Func<NamedPipeServerStream, PipeChannel, CallerContext?> readCaller)
    {
        this.logger = logger;
        this.services = services;
        this.callContext = callContext;
        this.notifications = notifications;
        this.readCaller = readCaller;
    }

    public async Task HandleAsync(NamedPipeServerStream pipe, PipeChannel channel, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pipe);

        try
        {
            var caller = readCaller(pipe, channel);
            if (caller is null)
            {
                LogUnidentifiedCaller(channel);
                return;
            }

            using var scope = logger.BeginScope(new KeyValuePair<string, object?>[] { new("ConnectionId", caller.ConnectionId) });

            // 管理员管道上出现非管理员说明 ACL 配置有误（ADR-0003 §3 第 4 步）
            if (channel == PipeChannel.Admin && !caller.IsElevatedAdministrator && !caller.IsLocalSystem)
            {
                LogNonAdministratorOnAdminPipe(caller.UserSid, caller.ProcessId);
                return;
            }

            var targets = RpcTargetComposer.Compose(caller, services);

            using var rpc = new BulwarkJsonRpc(new HeaderDelimitedMessageHandler(pipe, BulwarkJson.CreateFormatter()), logger, callContext);
            RpcTargetRegistration.Register(rpc, targets);
            rpc.StartListening();
            LogConnected(caller.UserName, caller.UserSid, caller.ProcessId, channel);

            // 用户管道和管理员管道都登记推送（推送只是提示，不含业务数据，ADR-0009 §4）
            notifications.Register(rpc);
            try
            {
                await rpc.Completion.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                notifications.Unregister(rpc);
            }

            LogClosed();
        }
        catch (OperationCanceledException)
        {
            // 服务停止：取消不是错误（ADR-0006 §2）
        }
        catch (IOException ex)
        {
            LogConnectionBroken(ex);
        }
        catch (Exception ex)
        {
            LogConnectionFailed(ex, channel);
        }
    }

    [LoggerMessage(EventId = LogEventIds.AuthAnomaly, Level = LogLevel.Warning, Message = "Rejected a connection on the {Channel} pipe: the caller identity could not be determined")]
    private partial void LogUnidentifiedCaller(PipeChannel channel);

    [LoggerMessage(EventId = LogEventIds.AuthAnomaly, Level = LogLevel.Warning, Message = "Non-administrator {UserSid} (process {ProcessId}) reached the admin pipe; disconnecting. The pipe ACL may be misconfigured")]
    private partial void LogNonAdministratorOnAdminPipe(string userSid, int processId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Connection established: {UserName} ({UserSid}), process {ProcessId}, channel {Channel}")]
    private partial void LogConnected(string userName, string userSid, int processId, PipeChannel channel);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Connection closed")]
    private partial void LogClosed();

    [LoggerMessage(Level = LogLevel.Debug, Message = "Connection ended by an I/O error")]
    private partial void LogConnectionBroken(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Connection on the {Channel} pipe failed")]
    private partial void LogConnectionFailed(Exception exception, PipeChannel channel);
}
