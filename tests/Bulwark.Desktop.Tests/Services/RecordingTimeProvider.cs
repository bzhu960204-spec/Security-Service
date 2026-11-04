using System.Threading.Channels;

using Microsoft.Extensions.Time.Testing;

namespace Bulwark.Desktop.Tests.Services;

/// <summary>记录每个计时器请求的等待时长，让测试可以逐个验证重连间隔并手动推进时间。</summary>
internal sealed class RecordingTimeProvider : FakeTimeProvider
{
    private readonly Channel<TimeSpan> _dueTimes = Channel.CreateUnbounded<TimeSpan>();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        _dueTimes.Writer.TryWrite(dueTime);
        return timer;
    }

    /// <summary>等待下一个计时器被创建，返回它的等待时长。</summary>
    public async Task<TimeSpan> NextDueTimeAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            return await _dueTimes.Reader.ReadAsync(timeout.Token);
        }
        catch (OperationCanceledException ex)
        {
            throw new TimeoutException("The connection loop did not schedule another retry.", ex);
        }
    }
}
