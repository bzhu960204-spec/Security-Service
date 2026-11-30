namespace Bulwark.Core.Safety;

/// <summary>紧急开关时执行的、撤销记录无法覆盖的恢复步骤（ADR-0004 §4）。</summary>
public interface IPanicHandler
{
    string Name { get; }

    Task ExecuteAsync(CancellationToken cancellationToken);
}
