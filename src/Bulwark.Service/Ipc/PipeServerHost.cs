using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Security.Principal;

using Bulwark.Core.Diagnostics;
using Bulwark.Ipc;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Ipc;

/// <summary>为用户管道和管理员管道各运行一个接受循环（ADR-0002 §6）。</summary>
internal sealed partial class PipeServerHost : BackgroundService
{
    private static readonly TimeSpan ShutdownWait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan InstanceRetryDelay = TimeSpan.FromSeconds(1);

    private readonly ILogger<PipeServerHost> logger;
    private readonly ConnectionHandler connectionHandler;
    private readonly TimeProvider timeProvider;
    private readonly ServiceClock clock;
    private readonly IpcOptions options;
    private readonly bool development;
    private readonly Dictionary<PipeChannel, ChannelState> channels;
    private readonly ConcurrentDictionary<long, Task> connections = new();

    private long nextConnectionKey;
    private bool firstInstancesTaken;

    public PipeServerHost(
        ILogger<PipeServerHost> logger,
        IHostEnvironment environment,
        IpcOptions options,
        ConnectionHandler connectionHandler,
        ServiceClock clock,
        TimeProvider timeProvider)
    {
        this.logger = logger;
        this.options = options;
        this.connectionHandler = connectionHandler;
        this.clock = clock;
        this.timeProvider = timeProvider;
        development = environment.IsDevelopment();

        var serviceIdentity = development
            ? WindowsIdentity.GetCurrent().User ?? throw new InvalidOperationException("The current user has no SID.")
            : new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        channels = new Dictionary<PipeChannel, ChannelState>
        {
            [PipeChannel.User] = new(
                PipeNames.Get(PipeChannel.User, development, options.PipeNameSuffixOverride),
                options.UserMaxConnections,
                PipeSecurityFactory.Create(PipeChannel.User, development, serviceIdentity)),
            [PipeChannel.Admin] = new(
                PipeNames.Get(PipeChannel.Admin, development, options.PipeNameSuffixOverride),
                options.AdminMaxConnections,
                PipeSecurityFactory.Create(PipeChannel.Admin, development, serviceIdentity)),
        };
    }

    // 第一个实例在 StartAsync 中同步创建：管道被抢注时让宿主启动失败，而不是让后台任务静默失败
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            foreach (var state in channels.Values)
            {
                state.Listening = CreateFirstInstance(state);
            }

            firstInstancesTaken = true;
        }
        catch
        {
            DisposeListeningInstances();
            throw;
        }

        LogStarted(clock.StartedAtUtc);
        await base.StartAsync(cancellationToken).ConfigureAwait(false);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);

        // 停止令牌已取消所有连接，最多再等 5 秒
        var pending = connections.Values.ToArray();
        try
        {
            await Task.WhenAll(pending).WaitAsync(ShutdownWait, timeProvider, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            LogShutdownTimedOut(pending.Count(t => !t.IsCompleted));
        }
    }

    public override void Dispose()
    {
        DisposeListeningInstances();
        foreach (var state in channels.Values)
        {
            state.Slots.Dispose();
        }

        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!firstInstancesTaken)
        {
            throw new InvalidOperationException("PipeServerHost must be started through StartAsync.");
        }

        try
        {
            await Task.WhenAll(channels.Select(c => RunAcceptLoopAsync(c.Key, c.Value, stoppingToken))).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // 服务停止
        }
    }

    private NamedPipeServerStream CreateFirstInstance(ChannelState state)
    {
        state.Slots.Wait(0);
        try
        {
            var pipe = CreateInstance(state, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance);
            LogListening(state.PipeName, state.MaxConnections);
            return pipe;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 同名管道已存在：绝不连接或复用别人的管道（ADR-0002 §6）
            LogPipeAlreadyExists(ex, state.PipeName);
            throw new InvalidOperationException("The IPC pipe already exists; refusing to start.", ex);
        }
    }

    private static NamedPipeServerStream CreateInstance(ChannelState state, PipeOptions pipeOptions) =>
        NamedPipeServerStreamAcl.Create(
            state.PipeName,
            PipeDirection.InOut,
            state.MaxConnections,
            PipeTransmissionMode.Byte,
            pipeOptions,
            0,
            0,
            state.Security);

    private async Task RunAcceptLoopAsync(PipeChannel channel, ChannelState state, CancellationToken cancellationToken)
    {
        var pipe = state.Listening;
        state.Listening = null;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                if (pipe is null)
                {
                    // 实例数达到上限时在此等待已有连接释放，新客户端会在 CreateFile 处等待而不是失败
                    await state.Slots.WaitAsync(cancellationToken).ConfigureAwait(false);
                    pipe = TryCreateNextInstance(state);
                    if (pipe is null)
                    {
                        await Task.Delay(InstanceRetryDelay, timeProvider, cancellationToken).ConfigureAwait(false);
                        continue;
                    }
                }

                try
                {
                    await pipe.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (IOException ex)
                {
                    // 客户端在连接完成前就断开了
                    LogAcceptFailed(ex, state.PipeName);
                    await pipe.DisposeAsync().ConfigureAwait(false);
                    state.Slots.Release();
                    pipe = null;
                    continue;
                }

                StartConnection(channel, state, pipe, cancellationToken);
                pipe = null;
            }
        }
        finally
        {
            if (pipe is not null)
            {
                await pipe.DisposeAsync().ConfigureAwait(false);
                state.Slots.Release();
            }
        }
    }

    private NamedPipeServerStream? TryCreateNextInstance(ChannelState state)
    {
        try
        {
            return CreateInstance(state, PipeOptions.Asynchronous);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogCreateInstanceFailed(ex, state.PipeName);
            state.Slots.Release();
            return null;
        }
    }

    private void StartConnection(PipeChannel channel, ChannelState state, NamedPipeServerStream pipe, CancellationToken cancellationToken)
    {
        var key = Interlocked.Increment(ref nextConnectionKey);
        var registered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connections[key] = RunConnectionAsync(key, registered.Task, channel, state, pipe, cancellationToken);
        registered.SetResult();
    }

    private async Task RunConnectionAsync(
        long key,
        Task registered,
        PipeChannel channel,
        ChannelState state,
        NamedPipeServerStream pipe,
        CancellationToken cancellationToken)
    {
        // 等任务登记进字典之后再开始，保证结束时的移除不会早于登记
        await registered.ConfigureAwait(false);
        try
        {
            await connectionHandler.HandleAsync(pipe, channel, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            state.Slots.Release();
            connections.TryRemove(key, out _);
        }
    }

    private void DisposeListeningInstances()
    {
        foreach (var state in channels.Values)
        {
            state.Listening?.Dispose();
            state.Listening = null;
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "IPC servers starting; service clock started at {StartedAtUtc}")]
    private partial void LogStarted(DateTimeOffset startedAtUtc);

    [LoggerMessage(Level = LogLevel.Information, Message = "IPC pipe {PipeName} listening (max instances {MaxInstances})")]
    private partial void LogListening(string pipeName, int maxInstances);

    [LoggerMessage(EventId = LogEventIds.AuthAnomaly, Level = LogLevel.Critical, Message = "IPC pipe {PipeName} already exists; refusing to start (possible pipe squatting)")]
    private partial void LogPipeAlreadyExists(Exception exception, string pipeName);

    [LoggerMessage(Level = LogLevel.Debug, Message = "A client disconnected before completing the connection on {PipeName}")]
    private partial void LogAcceptFailed(Exception exception, string pipeName);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to create a pipe instance for {PipeName}; retrying")]
    private partial void LogCreateInstanceFailed(Exception exception, string pipeName);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} IPC connections did not close within the shutdown wait")]
    private partial void LogShutdownTimedOut(int count);

    private sealed class ChannelState(string pipeName, int maxConnections, PipeSecurity security)
    {
        public string PipeName { get; } = pipeName;

        public int MaxConnections { get; } = maxConnections;

        public PipeSecurity Security { get; } = security;

        public SemaphoreSlim Slots { get; } = new(maxConnections, maxConnections);

        public NamedPipeServerStream? Listening { get; set; }
    }
}
