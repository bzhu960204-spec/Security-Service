namespace Bulwark.Core.Autostart;

/// <summary><see cref="CommandLineImage.Resolve"/> 的结果（ADR-0011 §3.2）。</summary>
/// <param name="Path">真正被执行的文件的完整路径；无法解析为 null。</param>
/// <param name="IsScriptHost">由脚本宿主执行、无法确定目标。</param>
public sealed record ResolvedImage(string? Path, bool IsScriptHost);
