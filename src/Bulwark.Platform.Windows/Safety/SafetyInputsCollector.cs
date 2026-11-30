using Bulwark.Core.Safety;

namespace Bulwark.Platform.Windows.Safety;

/// <summary>组装 <see cref="SafetyInputs"/>：机器配置文件、环境变量、紧急开关标记、数据根信任结果。</summary>
public sealed class SafetyInputsCollector
{
    public const string CeilingVariable = "BULWARK_SAFETY_CEILING";
    public const string HostProfileVariable = "BULWARK_HOST_PROFILE";

    private readonly IPanicFlagStore _panicFlag;
    private readonly IEnvironmentReader _environment;

    public SafetyInputsCollector(IPanicFlagStore panicFlag, IEnvironmentReader environment)
    {
        ArgumentNullException.ThrowIfNull(panicFlag);
        ArgumentNullException.ThrowIfNull(environment);
        _panicFlag = panicFlag;
        _environment = environment;
    }

    /// <param name="dataRootUntrusted">来自服务启动最早阶段的 <see cref="DataRootTrustCheck"/> 结果。</param>
    public CollectedSafetyInputs Collect(string machineConfigDirectory, bool dataRootUntrusted)
    {
        var file = SafetyFileReader.Read(machineConfigDirectory);
        var inputs = new SafetyInputs
        {
            TrustedFileCeiling = file.Ceiling,
            TrustedFileDetail = file.Detail,
            EnvironmentCeilingRaw = _environment.GetVariable(CeilingVariable),
            HostProfileRaw = _environment.GetVariable(HostProfileVariable),
            PanicFlagPresent = _panicFlag.Exists(),
            RuntimePanicActive = false,
            DataRootUntrusted = dataRootUntrusted,
        };
        return new CollectedSafetyInputs(inputs, file);
    }
}
