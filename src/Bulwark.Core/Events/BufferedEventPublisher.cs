using System.Threading.Channels;

namespace Bulwark.Core.Events;

/// <summary>
/// 有界队列（ADR-0009 §2.1）：满时丢弃新事件并计数。泵（Service 中的 EventPublisherPump）读取 <see cref="Reader"/> 并批量写入。
/// </summary>
public sealed class BufferedEventPublisher : IEventPublisher
{
    public const int DefaultCapacity = 10_000;

    private readonly Channel<SecurityEvent> _channel;
    private long _dropped;

    public BufferedEventPublisher()
        : this(DefaultCapacity)
    {
    }

    internal BufferedEventPublisher(int capacity)
    {
        // 不用 DropWrite：该模式下 TryWrite 在队列满时仍返回 true（事件被静默丢弃），调用方无法得知。
        // Wait 模式下 TryWrite 在满时同步返回 false；本类从不调用 WriteAsync，因此不会有任何等待
        _channel = Channel.CreateBounded<SecurityEvent>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false,
        });
    }

    public ChannelReader<SecurityEvent> Reader => _channel.Reader;

    public bool TryPublish(SecurityEvent securityEvent)
    {
        ArgumentNullException.ThrowIfNull(securityEvent);

        if (_channel.Writer.TryWrite(securityEvent))
        {
            return true;
        }

        Interlocked.Increment(ref _dropped);
        return false;
    }

    /// <summary>返回自上次调用以来被丢弃的事件数，并清零。</summary>
    public long TakeDroppedCount() => Interlocked.Exchange(ref _dropped, 0);
}
