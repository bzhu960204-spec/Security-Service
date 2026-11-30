using Bulwark.Core.Diagnostics;

using Serilog.Events;
using Serilog.Sinks.EventLog;

namespace Bulwark.Service.Hosting;

/// <summary>
/// Windows 事件日志的事件 ID 白名单（ADR-0007 §3）：只有 <see cref="LogEventIds"/> 中定义的值原样输出，
/// 其他情况（没有 EventId 属性、不是整数、不在白名单中）一律为 0。
/// 源生成器会为未指定 EventId 的 [LoggerMessage] 方法按方法名哈希生成 ID，不能直接使用。
/// </summary>
internal sealed class WhitelistedEventIdProvider : IEventIdProvider
{
    private const string EventIdProperty = "EventId";
    private const string IdProperty = "Id";

    public ushort ComputeEventId(LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(logEvent);

        if (!logEvent.Properties.TryGetValue(EventIdProperty, out var eventId) || eventId is not StructureValue structure)
        {
            return 0;
        }

        foreach (var property in structure.Properties)
        {
            if (property.Name == IdProperty
                && property.Value is ScalarValue { Value: int id }
                && LogEventIds.IsDefined(id)
                && id is >= ushort.MinValue and <= ushort.MaxValue)
            {
                return (ushort)id;
            }
        }

        return 0;
    }
}
