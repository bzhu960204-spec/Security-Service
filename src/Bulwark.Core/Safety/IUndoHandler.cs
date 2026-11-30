namespace Bulwark.Core.Safety;

/// <summary>按 <see cref="UndoRecord.UndoType"/> 撤销一类改动；由对应功能注册（M1 起）。</summary>
public interface IUndoHandler
{
    string UndoType { get; }

    /// <summary>
    /// 必须幂等：对已部分或全部恢复的状态再执行一次不出错（ADR-0004 §4）。
    /// 闸门传入 <see cref="CancellationToken.None"/>：撤销一旦开始就不受调用取消影响。
    /// </summary>
    Task RevertAsync(UndoRecord undo, CancellationToken cancellationToken);
}
