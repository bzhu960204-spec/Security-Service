using Bulwark.Core.Activity;
using Bulwark.Core.Events;
using Bulwark.Service.Activity;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Bulwark.Service.Tests.Activity;

public sealed class SysmonIngestorTests : IDisposable
{
    private static readonly SysmonEventBatch EmptyBatch = new([], [], 0, false, null, null);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero));
    private readonly FakeDetector _detector = new();
    private readonly FakeReader _reader = new();
    private readonly FakeStore _store = new();
    private readonly RecordingPublisher _events = new();
    private readonly CancellationTokenSource _cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

    public void Dispose() => _cts.Dispose();

    private Task StartAsync() =>
        new SysmonIngestor(_detector, _reader, _store, _events, _time, NullLogger<SysmonIngestor>.Instance).RunAsync(_cts.Token);

    private async Task StopAsync(Task running)
    {
        await _cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
    }

    private static ProcessActivity Process(long recordId) => new()
    {
        RecordId = recordId,
        OccurredAt = DateTimeOffset.UnixEpoch,
        ProcessGuid = "{g}",
        ProcessId = 1,
        Image = @"C:\x.exe",
    };

    [Theory]
    [InlineData(SysmonState.NotInstalled)]
    [InlineData(SysmonState.Untrusted)]
    [InlineData(SysmonState.Stopped)]
    public async Task RunAsync_SysmonNotRunning_DoesNotReadAndRedetectsEvery60Seconds(SysmonState state)
    {
        _detector.State = state;

        var running = StartAsync();
        await Eventually.AssertAsync(() => _detector.Calls == 1, "first detection");
        _time.Advance(SysmonIngestor.DetectInterval);
        await Eventually.AssertAsync(() => _detector.Calls == 2, "second detection");
        await Eventually.SettleAsync();

        Assert.False(running.IsCompleted);
        Assert.Empty(_reader.Calls);
        Assert.Empty(_store.Appends);
        await StopAsync(running);
    }

    [Fact]
    public async Task RunAsync_FirstRun_OnlyRecordsLatestRecordIdThenReadsAfterIt()
    {
        _reader.Enqueue(EmptyBatch with { LastRecordId = 500 });

        var running = StartAsync();
        await Eventually.AssertAsync(() => _reader.Calls.Count >= 2, "first read after recording the latest record id");

        Assert.Equal((null, SysmonIngestor.BatchSize), _reader.Calls[0]);
        Assert.Equal((500L, SysmonIngestor.BatchSize), _reader.Calls[1]);
        var first = _store.Appends[0];
        Assert.Empty(first.Processes);
        Assert.Empty(first.Connections);
        Assert.Equal(500, first.LastRecordId);
        await StopAsync(running);
    }

    [Fact]
    public async Task RunAsync_FullBatch_ContinuesImmediatelyThenWaitsFiveSeconds()
    {
        _store.LastRecordId = 100;
        var full = Enumerable.Range(1, SysmonIngestor.BatchSize).Select(i => Process(100 + i)).ToList();
        _reader.Enqueue(new SysmonEventBatch(full, [], 1100, false, null, null));
        _reader.Enqueue(new SysmonEventBatch([Process(1101)], [], 1101, false, null, null));

        var running = StartAsync();
        await Eventually.AssertAsync(() => _reader.Calls.Count == 2, "second read without advancing time");
        await Eventually.SettleAsync();
        Assert.Equal(2, _reader.Calls.Count);
        Assert.Equal([100L, 1100L], _reader.Calls.Select(c => c.After!.Value));
        Assert.Equal([1100L, 1101L], _store.Appends.Select(a => a.LastRecordId));

        _time.Advance(SysmonIngestor.ReadInterval);
        await Eventually.AssertAsync(() => _reader.Calls.Count == 3, "third read after five seconds");
        Assert.Equal(1101, _reader.Calls[2].After);
        await StopAsync(running);
    }

    [Fact]
    public async Task RunAsync_GapDetected_PublishesOneWarningEvent()
    {
        _store.LastRecordId = 100;
        _reader.Enqueue(new SysmonEventBatch([Process(300)], [], 300, true, 101, 249));

        var running = StartAsync();
        await Eventually.AssertAsync(() => _store.Appends.Count == 1, "batch written");
        await Eventually.SettleAsync();
        _time.Advance(SysmonIngestor.ReadInterval);
        await Eventually.AssertAsync(() => _reader.Calls.Count == 2, "next read");

        var gap = Assert.Single(_events.Published);
        Assert.Equal(EventCategories.Activity, gap.Category);
        Assert.Equal(EventKinds.ActivityIngestGap, gap.Kind);
        Assert.Equal(EventSeverity.Warning, gap.Severity);
        Assert.Equal(EventOutcome.Observed, gap.Outcome);
        Assert.Equal("activity.sysmon", gap.Feature?.Value);
        Assert.Contains("\"fromRecordId\":101", gap.DataJson, StringComparison.Ordinal);
        Assert.Contains("\"toRecordId\":249", gap.DataJson, StringComparison.Ordinal);
        await StopAsync(running);
    }

    [Fact]
    public async Task RunAsync_LogClearedSavedPositionAboveNewest_ResetsToNewestWithOneWarningThenReadsNormally()
    {
        _store.LastRecordId = 500;
        _reader.Enqueue(new SysmonEventBatch([], [], 40, true, 500, 40));
        _reader.Enqueue(new SysmonEventBatch([Process(41)], [], 41, false, null, null));

        var running = StartAsync();
        await Eventually.AssertAsync(() => _store.Appends.Count == 1, "position reset");
        Assert.Equal(40, _store.Appends[0].LastRecordId);
        Assert.Empty(_store.Appends[0].Processes);
        await Eventually.SettleAsync();
        for (var i = 0; i < 3; i++)
        {
            _time.Advance(SysmonIngestor.ReadInterval);
            await Eventually.AssertAsync(() => _reader.Calls.Count == i + 2, $"read {i + 2}");
            await Eventually.SettleAsync();
        }

        Assert.Equal([500L, 40L, 41L, 41L], _reader.Calls.Select(c => c.After!.Value));
        Assert.Equal([40L, 41L], _store.Appends.Select(a => a.LastRecordId));
        var reset = Assert.Single(_events.Published);
        Assert.Equal(EventKinds.ActivityIngestGap, reset.Kind);
        Assert.Equal(EventSeverity.Warning, reset.Severity);
        Assert.Contains("已被清空或重置", reset.Summary, StringComparison.Ordinal);
        Assert.Contains("\"fromRecordId\":500", reset.DataJson, StringComparison.Ordinal);
        Assert.Contains("\"toRecordId\":40", reset.DataJson, StringComparison.Ordinal);
        await StopAsync(running);
    }

    [Fact]
    public async Task RunAsync_LogEmptiedWithSavedPosition_ResetsToZeroOnce()
    {
        _store.LastRecordId = 500;
        _reader.Enqueue(new SysmonEventBatch([], [], 0, true, 500, 0));

        var running = StartAsync();
        await Eventually.AssertAsync(() => _store.Appends.Count == 1, "position reset");
        await Eventually.SettleAsync();
        for (var i = 0; i < 3; i++)
        {
            _time.Advance(SysmonIngestor.ReadInterval);
            await Eventually.AssertAsync(() => _reader.Calls.Count == i + 2, $"read {i + 2}");
            await Eventually.SettleAsync();
        }

        Assert.Equal(0, Assert.Single(_store.Appends).LastRecordId);
        Assert.Equal([500L, 0L, 0L, 0L], _reader.Calls.Select(c => c.After!.Value));
        var reset = Assert.Single(_events.Published);
        Assert.Contains("\"toRecordId\":0", reset.DataJson, StringComparison.Ordinal);
        await StopAsync(running);
    }

    [Fact]
    public async Task RunAsync_LogUnavailable_ReturnsToDetectionWithoutFaulting()
    {
        _store.LastRecordId = 100;
        _reader.Fail = true;

        var running = StartAsync();
        await Eventually.AssertAsync(() => _reader.Calls.Count == 1, "first read fails");
        await Eventually.SettleAsync();
        Assert.Equal(1, _detector.Calls);
        Assert.False(running.IsCompleted);

        _reader.Fail = false;
        _time.Advance(SysmonIngestor.DetectInterval);
        await Eventually.AssertAsync(() => _detector.Calls == 2, "detects again");
        await Eventually.AssertAsync(() => _reader.Calls.Count == 2, "reads again after detection");
        Assert.False(running.IsCompleted);
        await StopAsync(running);
    }

    [Fact]
    public async Task RunAsync_ReadingForSixtySeconds_RedetectsAndStopsReadingWhenSysmonStops()
    {
        _store.LastRecordId = 100;

        var running = StartAsync();
        await Eventually.AssertAsync(() => _reader.Calls.Count == 1, "first read");
        _detector.State = SysmonState.Stopped;
        for (var i = 0; i < 12; i++)
        {
            await Eventually.AssertAsync(() => _reader.Calls.Count == i + 1, $"read {i + 1}");
            await Eventually.SettleAsync();
            _time.Advance(SysmonIngestor.ReadInterval);
        }

        await Eventually.AssertAsync(() => _detector.Calls == 2, "detects again after 60 seconds");
        _time.Advance(SysmonIngestor.ReadInterval);
        await Eventually.SettleAsync();
        Assert.Equal(12, _reader.Calls.Count);
        await StopAsync(running);
    }

    private sealed class RecordingPublisher : IEventPublisher
    {
        private readonly Lock _sync = new();
        private readonly List<SecurityEvent> _published = [];

        public IReadOnlyList<SecurityEvent> Published
        {
            get
            {
                lock (_sync)
                {
                    return [.. _published];
                }
            }
        }

        public bool TryPublish(SecurityEvent securityEvent)
        {
            lock (_sync)
            {
                _published.Add(securityEvent);
            }

            return true;
        }
    }

    private sealed class FakeDetector : ISysmonDetector
    {
        private int _calls;

        public SysmonState State { get; set; } = SysmonState.Running;

        public int Calls => Volatile.Read(ref _calls);

        public Task<SysmonStatus> DetectAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            return Task.FromResult(new SysmonStatus(State, "15.15", @"C:\Windows\Sysmon64.exe", SysmonConfigState.Recommended, @"C:\sysmon\bulwark-sysmon.xml"));
        }
    }

    private sealed class FakeReader : ISysmonEventReader
    {
        private readonly Lock _sync = new();
        private readonly Queue<SysmonEventBatch> _batches = new();
        private readonly List<(long? After, int Max)> _calls = [];

        public bool Fail { get; set; }

        public IReadOnlyList<(long? After, int Max)> Calls
        {
            get
            {
                lock (_sync)
                {
                    return [.. _calls];
                }
            }
        }

        public void Enqueue(SysmonEventBatch batch)
        {
            lock (_sync)
            {
                _batches.Enqueue(batch);
            }
        }

        public Task<SysmonEventBatch> ReadAsync(long? afterRecordId, int maxEvents, CancellationToken cancellationToken)
        {
            lock (_sync)
            {
                _calls.Add((afterRecordId, maxEvents));
                if (Fail)
                {
                    throw new SysmonLogUnavailableException();
                }

                // 没有排队的批次：没有新事件，记录号不变
                return Task.FromResult(_batches.Count > 0 ? _batches.Dequeue() : EmptyBatch with { LastRecordId = afterRecordId ?? 0 });
            }
        }
    }

    private sealed class FakeStore : IActivityStore
    {
        private readonly Lock _sync = new();
        private readonly List<(IReadOnlyList<ProcessActivity> Processes, IReadOnlyList<NetworkActivity> Connections, long LastRecordId)> _appends = [];

        public long? LastRecordId { get; set; }

        public IReadOnlyList<(IReadOnlyList<ProcessActivity> Processes, IReadOnlyList<NetworkActivity> Connections, long LastRecordId)> Appends
        {
            get
            {
                lock (_sync)
                {
                    return [.. _appends];
                }
            }
        }

        public Task AppendAsync(IReadOnlyList<ProcessActivity> processes, IReadOnlyList<NetworkActivity> connections, long lastRecordId, CancellationToken cancellationToken)
        {
            lock (_sync)
            {
                _appends.Add((processes, connections, lastRecordId));
                LastRecordId = lastRecordId;
            }

            return Task.CompletedTask;
        }

        public Task<long?> GetLastRecordIdAsync(CancellationToken cancellationToken) => Task.FromResult(LastRecordId);

        public Task<IReadOnlyList<ProcessActivity>> QueryProcessesAsync(ActivityFilter filter, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<NetworkActivity>> QueryConnectionsAsync(ActivityFilter filter, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
