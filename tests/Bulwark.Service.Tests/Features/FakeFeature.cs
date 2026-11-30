using Bulwark.Core.Features;
using Bulwark.Core.Safety;

namespace Bulwark.Service.Tests.Features;

/// <summary>可控的假运行体；只用于测试（T1.18 “不要做什么”）。</summary>
internal sealed class FakeFeature(string id) : IFeature
{
    private readonly Lock _sync = new();
    private int _starts;
    private CancellationToken _lastToken;

    public FeatureId Id { get; } = new(id);

    public int Starts => Volatile.Read(ref _starts);

    public CancellationToken LastToken
    {
        get
        {
            lock (_sync)
            {
                return _lastToken;
            }
        }
    }

    /// <summary>参数为第几次启动（从 1 开始）。默认一直运行直到被取消。</summary>
    public Func<int, CancellationToken, Task> Behavior { get; set; } = (_, token) => RunUntilCancelledAsync(token);

    public static Func<int, CancellationToken, Task> AlwaysThrows { get; } = (_, _) => throw new InvalidOperationException("boom");

    public Task RunAsync(CancellationToken cancellationToken)
    {
        var attempt = Interlocked.Increment(ref _starts);
        lock (_sync)
        {
            _lastToken = cancellationToken;
        }

        return Behavior(attempt, cancellationToken);
    }

    public static async Task RunUntilCancelledAsync(CancellationToken cancellationToken) =>
        await Task.Delay(Timeout.Infinite, cancellationToken);
}
