namespace Bulwark.Platform.Windows.Services;

/// <summary>创建服务的参数。服务一律以 LocalSystem 运行、自动启动。</summary>
public sealed record ServiceCreationSpec
{
    public required string ServiceName { get; init; }

    public required string DisplayName { get; init; }

    public required string Description { get; init; }

    /// <summary>可执行文件的完整路径（不带引号，创建时会加引号）。</summary>
    public required string ExecutablePath { get; init; }

    /// <summary>第 1、2、3…… 次失败后等待多久重启。</summary>
    public required IReadOnlyList<TimeSpan> RestartDelays { get; init; }

    /// <summary>多久没有失败后把失败计数清零。</summary>
    public required TimeSpan FailureResetPeriod { get; init; }

    /// <summary>壁垒服务（T0.10）：5 秒 / 30 秒 / 60 秒后重启，计数周期 1 天。</summary>
    public static ServiceCreationSpec ForBulwark(string installDirectory) => new()
    {
        ServiceName = BulwarkServiceInfo.ServiceName,
        DisplayName = BulwarkServiceInfo.DisplayName,
        Description = BulwarkServiceInfo.Description,
        ExecutablePath = Path.Combine(installDirectory, BulwarkServiceInfo.ServiceExeName),
        RestartDelays = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60)],
        FailureResetPeriod = TimeSpan.FromDays(1),
    };
}
