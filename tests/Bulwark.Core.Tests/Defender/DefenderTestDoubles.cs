using Bulwark.Core.Defender;
using Bulwark.Core.Diagnostics;
using Bulwark.Core.Events;

namespace Bulwark.Core.Tests.Defender;

/// <summary>可控的 Defender 客户端：扫描 / 更新等待 <see cref="ScanRelease"/> / <see cref="UpdateRelease"/>（为 null 时立即完成）。</summary>
internal sealed class FakeDefenderClient : IDefenderClient
{
    private readonly Lock _sync = new();
    private readonly List<string> _calls = [];

    public TaskCompletionSource? ScanRelease { get; set; }

    public TaskCompletionSource? UpdateRelease { get; set; }

    public Exception? ScanThrows { get; set; }

    public TaskCompletionSource ScanEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_sync)
            {
                return [.. _calls];
            }
        }
    }

    public Task<DefenderStatus> GetStatusAsync(CancellationToken cancellationToken) =>
        Task.FromResult(DefenderStatus.Unavailable("测试"));

    public Task<IReadOnlyList<DefenderThreat>> GetThreatsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DefenderThreat>>([]);

    public async Task RunScanAsync(DefenderScanKind kind, string? customPath, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            _calls.Add(customPath is null ? $"scan:{kind}" : $"scan:{kind}:{customPath}");
        }

        ScanEntered.TrySetResult();
        if (ScanRelease is { } release)
        {
            await release.Task.WaitAsync(cancellationToken);
        }

        if (ScanThrows is { } exception)
        {
            throw exception;
        }
    }

    public async Task RunSignatureUpdateAsync(CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            _calls.Add("update");
        }

        if (UpdateRelease is { } release)
        {
            await release.Task.WaitAsync(cancellationToken);
        }
    }
}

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

internal sealed class FixedCorrelationContext(string? correlationId) : ICorrelationContext
{
    public string? CurrentCorrelationId => correlationId;
}
