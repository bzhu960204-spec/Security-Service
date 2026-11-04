namespace Bulwark.Service.Ipc;

public sealed record IpcOptions
{
    public int UserMaxConnections { get; init; } = 8;

    public int AdminMaxConnections { get; init; } = 4;

    /// <summary>仅测试使用，由依赖注入提供，不绑定任何配置文件或环境变量。</summary>
    public string? PipeNameSuffixOverride { get; init; }
}
