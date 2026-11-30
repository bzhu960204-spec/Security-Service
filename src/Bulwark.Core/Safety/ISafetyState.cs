namespace Bulwark.Core.Safety;

/// <summary>服务运行期间的安全上限。运行时只能降低（ADR-0004 §2）。</summary>
public interface ISafetyState
{
    SafetyResolution Current { get; }

    /// <summary>只能降低；传入的值不低于当前值时什么也不做。返回是否发生了变化。</summary>
    bool Lower(SafetyCeiling ceiling, string sourceName, string detail);

    event EventHandler<SafetyResolution>? Changed;
}
