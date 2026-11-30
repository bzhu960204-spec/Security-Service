using Bulwark.Core.Safety;

namespace Bulwark.Core.Defender;

/// <summary>更新 Defender 病毒库（Operate，ADR-0009 §6）。不可撤销；<see cref="ApplyAsync"/> 只启动后台任务并立即返回。</summary>
public sealed class DefenderSignatureUpdateMutation : ISystemMutation
{
    private readonly IDefenderOperationRunner _runner;
    private readonly string _trigger;

    public DefenderSignatureUpdateMutation(IDefenderOperationRunner runner, string trigger = "user")
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentException.ThrowIfNullOrEmpty(trigger);
        _runner = runner;
        _trigger = trigger;
    }

    public FeatureId Feature => DefenderFeatureIds.Actions;

    public MutationKind Kind => MutationKind.Operate;

    public string Subject => "更新病毒库";

    public string Description => "更新 Defender 病毒库";

    public Task<UndoRecord?> CaptureUndoAsync(CancellationToken cancellationToken) => Task.FromResult<UndoRecord?>(null);

    public Task ApplyAsync(CancellationToken cancellationToken)
    {
        _runner.Start(DefenderOperation.SignatureUpdate, null, _trigger);
        return Task.CompletedTask;
    }
}
