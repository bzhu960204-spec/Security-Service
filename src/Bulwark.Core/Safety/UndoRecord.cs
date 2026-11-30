namespace Bulwark.Core.Safety;

/// <summary>撤销一次改动所需的信息；由对应 <see cref="IUndoHandler"/> 解释。</summary>
public sealed record UndoRecord(string UndoType, string PayloadJson);
