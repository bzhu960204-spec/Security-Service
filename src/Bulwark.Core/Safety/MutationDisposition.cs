namespace Bulwark.Core.Safety;

public enum MutationDisposition
{
    /// <summary>已执行。</summary>
    Applied,

    /// <summary>Audit / Learn：只记录，没有执行。</summary>
    Simulated,

    /// <summary>Disabled：什么也没做。</summary>
    Skipped,

    /// <summary>执行时出错。</summary>
    Failed,
}
