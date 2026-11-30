using Bulwark.Core.Safety;

namespace Bulwark.Platform.Windows.Safety;

/// <param name="File">机器配置文件的读取结果，用于记录 Warning / Error。</param>
public sealed record CollectedSafetyInputs(SafetyInputs Inputs, SafetyFileResult File);
