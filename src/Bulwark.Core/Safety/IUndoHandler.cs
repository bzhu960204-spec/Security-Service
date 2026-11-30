namespace Bulwark.Core.Safety;

/// <summary>按 <see cref="UndoRecord.UndoType"/> 撤销一类改动；由对应功能注册（M1 起）。</summary>
public interface IUndoHandler
{
    string UndoType { get; }

    Task RevertAsync(UndoRecord undo, CancellationToken cancellationToken);
}
