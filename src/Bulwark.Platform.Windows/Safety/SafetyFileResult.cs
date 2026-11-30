using Bulwark.Core.Safety;

namespace Bulwark.Platform.Windows.Safety;

/// <param name="Ceiling">受信任且有效时的值；否则为 null（按不存在处理）。</param>
/// <param name="Detail">中文说明，显示在安全状态中。</param>
/// <param name="IgnoredAsUntrusted">文件存在但因不受信任被忽略（需要记录 Warning 3002）。</param>
/// <param name="Invalid">文件受信任但内容无效（需要记录 Error）。</param>
public sealed record SafetyFileResult(SafetyCeiling? Ceiling, string Detail, bool IgnoredAsUntrusted, bool Invalid);
