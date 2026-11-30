namespace Bulwark.Core.Safety;

/// <summary>服务运行期间的安全上限。运行时只能降低（ADR-0004 §2）。</summary>
public interface ISafetyState
{
    SafetyResolution Current { get; }

    /// <summary>只能降低；传入的值不低于当前值时什么也不做。返回是否发生了变化。</summary>
    /// <exception cref="AggregateException">
    /// 有 <see cref="Changed"/> 订阅者抛出异常。此时新的上限已经生效，其余订阅者也都已收到通知。
    /// </exception>
    bool Lower(SafetyCeiling ceiling, string sourceName, string detail);

    event EventHandler<SafetyResolution>? Changed;
}
