using Bulwark.Core.Safety;

namespace Bulwark.Core.Tests.Safety;

internal sealed class RecordingUndoHandler(string undoType = "test.undo") : IUndoHandler
{
    public List<string> Reverted { get; } = [];

    public Func<UndoRecord, bool>? FailWhen { get; init; }

    public string UndoType => undoType;

    public Task RevertAsync(UndoRecord undo, CancellationToken cancellationToken)
    {
        if (FailWhen?.Invoke(undo) == true)
        {
            throw new InvalidOperationException("revert failed");
        }

        lock (Reverted)
        {
            Reverted.Add(undo.PayloadJson);
        }

        return Task.CompletedTask;
    }
}
