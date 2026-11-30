using Bulwark.Core.Safety;

namespace Bulwark.Core.Defender;

/// <summary>
/// 启动 Defender 扫描（Operate，ADR-0009 §6）。不可撤销：<see cref="CaptureUndoAsync"/> 返回 null。
/// <see cref="ApplyAsync"/> 只启动后台任务并立即返回：闸门是串行的，等待扫描结束会让其他改动一起等待几小时。
/// </summary>
public sealed class DefenderScanMutation : ISystemMutation
{
    private readonly DefenderScanKind _kind;
    private readonly string? _customPath;
    private readonly IDefenderOperationRunner _runner;
    private readonly string _trigger;

    public DefenderScanMutation(DefenderScanKind kind, string? customPath, IDefenderOperationRunner runner, string trigger = "user")
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentException.ThrowIfNullOrEmpty(trigger);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown scan kind.");
        }

        if ((kind == DefenderScanKind.Custom) != (customPath is not null))
        {
            throw new ArgumentException("A custom path is required for, and only allowed with, a custom scan.", nameof(customPath));
        }

        _kind = kind;
        _customPath = customPath;
        _runner = runner;
        _trigger = trigger;
    }

    public FeatureId Feature => DefenderFeatureIds.Actions;

    public MutationKind Kind => MutationKind.Operate;

    public string Subject => _kind switch
    {
        DefenderScanKind.Quick => "快速扫描",
        DefenderScanKind.Full => "全盘扫描",
        _ => _customPath ?? "自定义扫描",
    };

    public string Description => _kind switch
    {
        DefenderScanKind.Quick => "启动 Defender 快速扫描",
        DefenderScanKind.Full => "启动 Defender 全盘扫描",
        _ => $"启动 Defender 自定义扫描：{_customPath}",
    };

    public Task<UndoRecord?> CaptureUndoAsync(CancellationToken cancellationToken) => Task.FromResult<UndoRecord?>(null);

    public Task ApplyAsync(CancellationToken cancellationToken)
    {
        var operation = _kind switch
        {
            DefenderScanKind.Quick => DefenderOperation.QuickScan,
            DefenderScanKind.Full => DefenderOperation.FullScan,
            _ => DefenderOperation.CustomScan,
        };
        _runner.Start(operation, _customPath, _trigger);
        return Task.CompletedTask;
    }
}
