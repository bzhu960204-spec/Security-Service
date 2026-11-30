namespace Bulwark.Core.Autostart;

/// <summary>读取失败的位置（ADR-0011 §2.3）。Reason 为中文。</summary>
public sealed record AutostartSourceError(AutostartKind Kind, AutostartScope Scope, string? UserSid, string Reason);
