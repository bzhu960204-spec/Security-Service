using Bulwark.Contracts;
using Bulwark.Ipc;

using Microsoft.Extensions.Logging;

namespace Bulwark.Desktop.Services;

/// <summary>保持与服务用户管道的连接，断开后按固定间隔重连（ADR-0008 §8）。只连接用户管道。</summary>
public sealed partial class ServiceConnectionManager : IAsyncDisposable
{
    private const string VersionMismatchReason = "版本不一致";
    private const string ForgedServiceReason = "检测到伪造的壁垒服务";
    private const string DisconnectedReason = "与壁垒服务的连接已断开";
    private const string UnavailableReason = "无法连接壁垒服务，请确认服务正在运行";

    private readonly BulwarkClientOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ServiceConnectionManager> _logger;
    private readonly Func<BulwarkClientOptions, CancellationToken, Task<IBulwarkConnection>> _connectAsync;
    private readonly CancellationTokenSource _stopping = new();

    private IBulwarkConnection? _connection;
    private string? _lastReason;
    private ConnectionState? _lastRaised;
    private Task? _loop;
    private bool _disposed;

    public ServiceConnectionManager(
        BulwarkClientOptions options,
        TimeProvider timeProvider,
        ILogger<ServiceConnectionManager> logger)
        : this(options, timeProvider, logger, BulwarkClient.ConnectAsync)
    {
    }

    internal ServiceConnectionManager(
        BulwarkClientOptions options,
        TimeProvider timeProvider,
        ILogger<ServiceConnectionManager> logger,
        Func<BulwarkClientOptions, CancellationToken, Task<IBulwarkConnection>> connectAsync)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(connectAsync);

        // Desktop 永远不连接管理员管道（ADR-0003 §6）
        if (options.Channel != PipeChannel.User)
        {
            throw new ArgumentException("Desktop may only connect to the user pipe.", nameof(options));
        }

        _options = options with { Callbacks = new CallbackSink(this) };
        _timeProvider = timeProvider;
        _logger = logger;
        _connectAsync = connectAsync;
    }

    /// <summary>未连接时为 null。</summary>
    public IUserApi? CurrentUserApi => Volatile.Read(ref _connection)?.User;

    public bool IsConnected => Volatile.Read(ref _connection) is not null;

    /// <summary>最近一次未连接的原因；已连接或尚未尝试时为 null。</summary>
    public string? DisconnectReason => Volatile.Read(ref _lastReason);

    /// <summary>在后台线程上触发。</summary>
    public event EventHandler<ConnectionChangedEventArgs>? ConnectionChanged;

    /// <summary>服务端推送（ADR-0009 §4）；在 RPC 线程上触发，处理函数不得阻塞。</summary>
    public event EventHandler<ServerNotificationEventArgs>? ServerNotificationReceived;

    /// <summary>启动后台连接循环；只能调用一次。</summary>
    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_loop is not null)
        {
            throw new InvalidOperationException("The connection loop has already been started.");
        }

        _loop = Task.Run(() => RunAsync(_stopping.Token));
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _stopping.CancelAsync().ConfigureAwait(false);
        if (_loop is not null)
        {
            await _loop.ConfigureAwait(false);
        }

        _stopping.Dispose();
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        var failureCount = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            string reason;
            try
            {
                var failure = await ConnectAndWaitAsync(cancellationToken).ConfigureAwait(false);
                if (failure is null)
                {
                    // 成功连接过，之后断开：从最短间隔重新开始
                    failureCount = 0;
                    reason = DisconnectedReason;
                    LogDisconnected();
                }
                else
                {
                    reason = failure;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // ADR-0006：后台连接循环的边界，任何意外都不能让它停止
                LogLoopFailed(ex);
                reason = UnavailableReason;
            }

            Raise(new ConnectionState(false, reason));
            try
            {
                await Task.Delay(ReconnectSchedule.GetDelay(failureCount), _timeProvider, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            failureCount++;
        }
    }

    /// <summary>
    /// 尝试连接一次。连接成功并随后断开返回 null；连接失败返回失败原因。
    /// </summary>
    private async Task<string?> ConnectAndWaitAsync(CancellationToken cancellationToken)
    {
        IBulwarkConnection? connection = null;
        try
        {
            connection = await _connectAsync(_options, cancellationToken).ConfigureAwait(false);

            var info = await connection.User.GetServerInfoAsync(cancellationToken).ConfigureAwait(false);
            if (info.ApiVersion != ApiInfo.Version)
            {
                LogVersionMismatch(info.ApiVersion, ApiInfo.Version);
                return VersionMismatchReason;
            }

            Volatile.Write(ref _connection, connection);
            Raise(new ConnectionState(true, null));
            LogConnected();

            try
            {
                await connection.Completion.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // 连接以错误结束也只是断开，随后重连
                LogConnectionBroken(ex);
            }

            return null;
        }
        catch (ServerIdentityException ex)
        {
            // 每个连接周期只会走到这里一次，不会刷屏
            LogForgedService(ex);
            return ForgedServiceReason;
        }
        catch (BulwarkRpcException ex)
        {
            LogConnectFailed(ex.Code);
            return UnavailableReason;
        }
        finally
        {
            Volatile.Write(ref _connection, null);
            if (connection is not null)
            {
                await connection.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    // 只在状态（含原因）发生变化时触发，避免重试期间反复通知界面；只由连接循环调用
    private void Raise(ConnectionState state)
    {
        if (_lastRaised == state)
        {
            return;
        }

        _lastRaised = state;
        Volatile.Write(ref _lastReason, state.Connected ? null : state.Reason);
        ConnectionChanged?.Invoke(this, new ConnectionChangedEventArgs(state.Connected, state.Reason));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Connected to the Bulwark service")]
    private partial void LogConnected();

    [LoggerMessage(Level = LogLevel.Information, Message = "Disconnected from the Bulwark service; will retry")]
    private partial void LogDisconnected();

    [LoggerMessage(Level = LogLevel.Debug, Message = "The service connection ended with an error")]
    private partial void LogConnectionBroken(Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Could not connect to the Bulwark service (RPC error code {Code})")]
    private partial void LogConnectFailed(int code);

    [LoggerMessage(Level = LogLevel.Error, Message = "API version mismatch: the service reports {ServerVersion}, this client expects {ClientVersion}")]
    private partial void LogVersionMismatch(int serverVersion, int clientVersion);

    [LoggerMessage(Level = LogLevel.Critical, Message = "The service failed identity verification; it may be an impostor. The connection was dropped")]
    private partial void LogForgedService(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The service connection loop hit an unexpected error")]
    private partial void LogLoopFailed(Exception exception);

    private sealed record ConnectionState(bool Connected, string? Reason);

    /// <summary>登记到客户端连接上的回调（只暴露 IClientCallbacks 的成员），把推送转为 C# 事件。</summary>
    private sealed class CallbackSink(ServiceConnectionManager owner) : IClientCallbacks
    {
        public Task OnServerNotificationAsync(ServerNotification notification)
        {
            if (notification is not null)
            {
                owner.ServerNotificationReceived?.Invoke(owner, new ServerNotificationEventArgs(notification));
            }

            return Task.CompletedTask;
        }
    }
}
