using Bulwark.Core.Defender;
using Bulwark.Core.Events;

namespace Bulwark.Service.Tests.Defender;

internal sealed class RecordingEventPublisher : IEventPublisher
{
    private readonly Lock _sync = new();
    private readonly List<SecurityEvent> _events = [];

    public IReadOnlyList<SecurityEvent> Events
    {
        get
        {
            lock (_sync)
            {
                return [.. _events];
            }
        }
    }

    public bool TryPublish(SecurityEvent securityEvent)
    {
        lock (_sync)
        {
            _events.Add(securityEvent);
        }

        return true;
    }
}

/// <summary>记录 Start 调用的运行器；Start 后进入“进行中”状态，直到 <see cref="Finish"/>。</summary>
internal sealed class FakeOperationRunner : IDefenderOperationRunner
{
    private readonly Lock _sync = new();
    private readonly List<(DefenderOperation Operation, string? Path, string Trigger)> _started = [];

    public DefenderOperationState? CurrentScan { get; set; }

    public DefenderOperationState? CurrentUpdate { get; set; }

    public IReadOnlyList<(DefenderOperation Operation, string? Path, string Trigger)> Started
    {
        get
        {
            lock (_sync)
            {
                return [.. _started];
            }
        }
    }

    public void Start(DefenderOperation operation, string? customPath, string trigger)
    {
        lock (_sync)
        {
            _started.Add((operation, customPath, trigger));
        }

        var state = new DefenderOperationState(operation, DateTimeOffset.UnixEpoch, trigger);
        if (operation == DefenderOperation.SignatureUpdate)
        {
            CurrentUpdate = state;
        }
        else
        {
            CurrentScan = state;
        }
    }

    public void Finish()
    {
        CurrentScan = null;
        CurrentUpdate = null;
    }
}

/// <summary>可编排的 Defender 客户端：每次读取返回队列中的下一个结果（队列为空时重复最后一个）；扫描等待 <see cref="ScanRelease"/>。</summary>
internal sealed class ScriptedDefenderClient : IDefenderClient
{
    private readonly Lock _sync = new();
    private readonly Queue<Func<(DefenderStatus Status, IReadOnlyList<DefenderThreat> Threats)>> _reads = new();
    private Func<(DefenderStatus Status, IReadOnlyList<DefenderThreat> Threats)> _last = () => (Status(), []);
    private int _scans;

    public TaskCompletionSource ScanRelease { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public int Scans => Volatile.Read(ref _scans);

    public static DefenderStatus Status(bool realTime = true, bool antivirus = true, bool? tamper = true) => new()
    {
        Available = true,
        AmRunningMode = "Normal",
        AntivirusEnabled = antivirus,
        RealTimeProtectionEnabled = realTime,
        BehaviorMonitorEnabled = true,
        IsTamperProtected = tamper,
        EngineVersion = "1.1.24090.11",
        SignatureVersion = "1.421.1.0",
    };

    public static DefenderThreat Threat(long id, int minute, string name = "Virus:DOS/EICAR_Test_File") => new()
    {
        ThreatId = id,
        ThreatName = name,
        SeverityId = 5,
        DetectedAt = new DateTimeOffset(2026, 11, 30, 8, minute, 0, TimeSpan.Zero),
        ActionTaken = "已隔离",
        Resources = [@"file:_C:\Users\test\eicar.com"],
        IsActive = false,
    };

    public void Enqueue(DefenderStatus status, params DefenderThreat[] threats) => Enqueue(() => (status, threats));

    public void EnqueueFailure(Exception exception) => Enqueue(() => throw exception);

    public Task<DefenderStatus> GetStatusAsync(CancellationToken cancellationToken) => Task.FromResult(Next().Status);

    public Task<IReadOnlyList<DefenderThreat>> GetThreatsAsync(CancellationToken cancellationToken) => Task.FromResult(Current().Threats);

    public async Task RunScanAsync(DefenderScanKind kind, string? customPath, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _scans);
        await ScanRelease.Task.WaitAsync(cancellationToken);
    }

    public Task RunSignatureUpdateAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private void Enqueue(Func<(DefenderStatus Status, IReadOnlyList<DefenderThreat> Threats)> read)
    {
        lock (_sync)
        {
            _reads.Enqueue(read);
        }
    }

    // GetStatusAsync 取下一个结果，同一轮的 GetThreatsAsync 复用它
    private (DefenderStatus Status, IReadOnlyList<DefenderThreat> Threats) Next()
    {
        Func<(DefenderStatus Status, IReadOnlyList<DefenderThreat> Threats)> read;
        lock (_sync)
        {
            if (_reads.Count > 0)
            {
                _last = _reads.Dequeue();
            }

            read = _last;
        }

        return read();
    }

    private (DefenderStatus Status, IReadOnlyList<DefenderThreat> Threats) Current()
    {
        lock (_sync)
        {
            return _last();
        }
    }
}
