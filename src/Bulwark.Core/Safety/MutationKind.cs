namespace Bulwark.Core.Safety;

/// <summary>改动的类别（ADR-0004 §3）。</summary>
public enum MutationKind
{
    /// <summary>拦截类：结束进程、回滚启动项、阻止联网。</summary>
    Intercept,

    /// <summary>修复类：一键修复合规项、修改系统设置。必须可撤销。</summary>
    Remediate,

    /// <summary>操作类：用户主动发起的良性操作。新增必须经 Opus 确认归类。</summary>
    Operate,
}
