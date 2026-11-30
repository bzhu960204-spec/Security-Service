using Bulwark.Core.Autostart;

namespace Bulwark.Platform.Windows.Autostart;

/// <summary>ADR-0011 §2.1 位置表中的一组位置。只读；由 WindowsAutostartCollector 放到线程池并限时。</summary>
internal interface IAutostartLocationCollector
{
    /// <summary>诊断日志中使用的英文名称。</summary>
    string Name { get; }

    /// <summary>本采集器负责的位置；整个采集器失败或超时时，这些位置全部记为错误。</summary>
    IReadOnlyList<(AutostartKind Kind, AutostartScope Scope)> Locations { get; }

    /// <summary>整个采集器失败时的原因（中文）。</summary>
    string FailureReason { get; }

    Task CollectAsync(AutostartCollectionContext context, AutostartSourceResult result, CancellationToken cancellationToken);
}
