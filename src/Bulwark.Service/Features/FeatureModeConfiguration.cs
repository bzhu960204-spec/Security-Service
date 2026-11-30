using Bulwark.Core.Features;
using Bulwark.Core.Safety;
using Bulwark.Core.Settings;

using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Features;

/// <summary>
/// 功能的配置模式（ADR-0009 §1.3）。<see cref="LoadAsync"/> 由 SafetyInitializer 在启动时调用；
/// 读取失败（任何异常）按 Audit 处理（ADR-0006 §1、T0.11 O4）。
/// </summary>
internal sealed partial class FeatureModeConfiguration(
    FeatureRegistry registry,
    ISettingsStore settings,
    ILogger<FeatureModeConfiguration> logger) : IFeatureModeConfiguration
{
    private readonly Lock _sync = new();
    private readonly Dictionary<FeatureId, FeatureMode> _configured = [];

    public event EventHandler<FeatureId>? Changed;

    public static string SettingKeyFor(FeatureId feature) => $"feature.{feature.Value}.mode";

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        foreach (var descriptor in registry.Descriptors)
        {
            var mode = await ReadAsync(descriptor.Id, cancellationToken).ConfigureAwait(false);
            lock (_sync)
            {
                _configured[descriptor.Id] = mode;
            }
        }
    }

    public FeatureMode GetConfigured(FeatureId feature)
    {
        lock (_sync)
        {
            return _configured.TryGetValue(feature, out var mode) ? mode : FeatureModeProvider.DefaultMode;
        }
    }

    public async Task SetConfiguredAsync(FeatureId feature, FeatureMode mode, string actorSid, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actorSid);
        if (!registry.IsRegistered(feature))
        {
            throw new ArgumentException($"Feature '{feature}' is not registered.", nameof(feature));
        }

        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown feature mode.");
        }

        // 先写库：写入失败时内存不变、不触发 Changed
        await settings.SetAsync(SettingKeyFor(feature), mode, actorSid, cancellationToken).ConfigureAwait(false);
        lock (_sync)
        {
            _configured[feature] = mode;
        }

        Changed?.Invoke(this, feature);
    }

    private async Task<FeatureMode> ReadAsync(FeatureId feature, CancellationToken cancellationToken)
    {
        try
        {
            var stored = await settings.GetAsync<FeatureMode?>(SettingKeyFor(feature), cancellationToken).ConfigureAwait(false);
            if (stored is not { } mode)
            {
                return FeatureModeProvider.DefaultMode;
            }

            if (Enum.IsDefined(mode))
            {
                return mode;
            }

            LogUnknownMode(feature.Value);
            return FeatureModeProvider.DefaultMode;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 无法读取时使用默认模式 Audit（ADR-0004 §1、ADR-0006 §1）；不只是 JSON 错误，存储异常也一样
            LogReadFailed(ex, feature.Value);
            return FeatureModeProvider.DefaultMode;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Configured mode for feature {Feature} could not be read; using Audit")]
    private partial void LogReadFailed(Exception exception, string feature);

    [LoggerMessage(Level = LogLevel.Error, Message = "Configured mode for feature {Feature} is not a known value; using Audit")]
    private partial void LogUnknownMode(string feature);
}
