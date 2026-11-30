namespace Bulwark.Core.Safety;

/// <summary>上限来源的固定名称（T0.12）；界面据此翻译为中文。</summary>
public static class SafetySourceNames
{
    public const string Baseline = "Baseline";
    public const string TrustedFile = "TrustedFile";
    public const string EnvironmentVariable = "EnvironmentVariable";
    public const string HostProfile = "HostProfile";
    public const string PanicFlag = "PanicFlag";
    public const string RuntimePanic = "RuntimePanic";
    public const string UntrustedDataRoot = "UntrustedDataRoot";
}
