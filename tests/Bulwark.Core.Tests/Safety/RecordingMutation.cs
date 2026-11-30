using Bulwark.Core.Safety;

namespace Bulwark.Core.Tests.Safety;

/// <summary>记录调用情况的假改动；所有调用按顺序写入共享的 <see cref="Calls"/>。</summary>
internal sealed class RecordingMutation(
    MutationKind kind,
    string name = "m",
    UndoRecord? undo = null,
    bool returnNullUndo = false) : ISystemMutation
{
    public static readonly FeatureId TestFeature = new("test.feature");

    public List<string> Calls { get; init; } = [];

    public Func<Task>? OnApply { get; init; }

    public Action? OnCapture { get; init; }

    public Exception? CaptureThrows { get; init; }

    public Exception? ApplyThrows { get; init; }

    public FeatureId Feature => TestFeature;

    public MutationKind Kind => kind;

    public string Subject => $"subject:{name}";

    public string Description => $"改动 {name}";

    public Task<UndoRecord?> CaptureUndoAsync(CancellationToken cancellationToken)
    {
        lock (Calls)
        {
            Calls.Add($"capture:{name}");
        }

        OnCapture?.Invoke();

        if (CaptureThrows is not null)
        {
            throw CaptureThrows;
        }

        return Task.FromResult(returnNullUndo ? null : undo ?? new UndoRecord("test.undo", $"{{\"name\":\"{name}\"}}"));
    }

    public async Task ApplyAsync(CancellationToken cancellationToken)
    {
        lock (Calls)
        {
            Calls.Add($"apply:{name}");
        }

        if (OnApply is not null)
        {
            await OnApply();
        }

        if (ApplyThrows is not null)
        {
            throw ApplyThrows;
        }

        lock (Calls)
        {
            Calls.Add($"applied:{name}");
        }
    }
}
