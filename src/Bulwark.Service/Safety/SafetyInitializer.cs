using System.Text.Json;

using Bulwark.Core.Diagnostics;
using Bulwark.Core.Events;
using Bulwark.Core.Hosting;
using Bulwark.Core.Safety;
using Bulwark.Core.Settings;
using Bulwark.Platform.Windows.Safety;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Safety;

/// <summary>
/// 启动顺序中位于 DatabaseInitializer 之后（T0.12 §6）：把 Pending 改为 Unknown → 计算安全上限 →
/// 记录上限和每个来源 → 读取功能模式 → 创建闸门与紧急开关，填充 <see cref="SafetyRuntime"/>。
/// </summary>
internal sealed partial class SafetyInitializer(
    SafetyRuntime runtime,
    DataRootStatus dataRoot,
    IAppPaths paths,
    SafetyInputsCollector collector,
    IPanicFlagStore panicFlag,
    IMutationStore mutations,
    ISettingsStore settings,
    IEventStore events,
    IEnumerable<IUndoHandler> undoHandlers,
    IEnumerable<IPanicHandler> panicHandlers,
    IHostApplicationLifetime lifetime,
    TimeProvider timeProvider,
    ILoggerFactory loggerFactory,
    ILogger<SafetyInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (dataRoot.Degraded)
        {
            LogDegradedMode(dataRoot.Detail);
        }

        var unknown = await mutations.MarkPendingAsUnknownAsync(cancellationToken);
        if (unknown > 0)
        {
            LogPendingMarkedUnknown(unknown);
        }

        var collected = collector.Collect(paths.MachineConfigDirectory, dataRoot.Degraded);
        if (collected.File.IgnoredAsUntrusted)
        {
            LogUntrustedSafetyFile(collected.File.Detail);
        }
        else if (collected.File.Invalid)
        {
            LogInvalidSafetyFile(collected.File.Detail);
        }

        var resolution = SafetyCeilingResolver.Resolve(collected.Inputs);
        var state = new SafetyState(resolution);
        LogResolution(resolution, initial: true);
        await RecordCeilingAsync(resolution, "安全上限", cancellationToken);
        state.Changed += OnCeilingChanged;

        var modes = new FeatureModeProvider(await ReadConfiguredModesAsync(cancellationToken), state);
        var gate = new MutationGate(modes, mutations, events, undoHandlers, timeProvider, loggerFactory.CreateLogger<MutationGate>());
        var panic = new PanicCoordinator(
            panicFlag,
            state,
            mutations,
            gate,
            panicHandlers,
            events,
            timeProvider,
            loggerFactory.CreateLogger<PanicCoordinator>(),
            lifetime.ApplicationStopping);
        runtime.Initialize(state, modes, gate, panic);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    // M1 的功能宿主也会订阅 Changed 以停止功能；这里只负责记录
    private void OnCeilingChanged(object? sender, SafetyResolution resolution)
    {
        LogResolution(resolution, initial: false);
        _ = RecordCeilingAsync(resolution, "安全上限已降低", CancellationToken.None);
    }

    private void LogResolution(SafetyResolution resolution, bool initial)
    {
        if (initial)
        {
            LogCeiling(resolution.Ceiling);
        }

        if (logger.IsEnabled(LogLevel.Information))
        {
            foreach (var source in resolution.Sources)
            {
                var ceiling = source.Ceiling is { } value ? value.ToString() : "-";
                LogSource(source.Name, ceiling, source.Detail);
            }
        }

        if (!initial || resolution.Ceiling < SafetyCeiling.ObserveOnly)
        {
            LogCeilingLowered(resolution.Ceiling);
        }
    }

    private async Task<IReadOnlyDictionary<FeatureId, FeatureMode>> ReadConfiguredModesAsync(CancellationToken cancellationToken)
    {
        var configured = new Dictionary<FeatureId, FeatureMode>();
        foreach (var feature in FeatureCatalog.All)
        {
            try
            {
                if (await settings.GetAsync<FeatureMode?>($"feature.{feature.Value}.mode", cancellationToken) is { } mode
                    && Enum.IsDefined(mode))
                {
                    configured[feature] = mode;
                }
            }
            catch (JsonException ex)
            {
                // 无法解析时使用默认模式 Audit（ADR-0004 §1）
                LogInvalidFeatureMode(ex, feature.Value);
            }
        }

        return configured;
    }

    // 写事件失败只记录 Error，不影响启动
    private async Task RecordCeilingAsync(SafetyResolution resolution, string title, CancellationToken cancellationToken)
    {
        try
        {
            await events.AppendAsync(
            [
                new SecurityEvent
                {
                    OccurredAt = timeProvider.GetUtcNow(),
                    Category = EventCategories.System,
                    Kind = EventKinds.SafetyCeiling,
                    Severity = resolution.Ceiling < SafetyCeiling.ObserveOnly ? EventSeverity.Warning : EventSeverity.Info,
                    Outcome = EventOutcome.Observed,
                    Summary = $"{title}：{SafetyText.Describe(resolution.Ceiling)}",
                    DataJson = JsonSerializer.Serialize(resolution.Sources.Select(s => new { s.Name, Ceiling = s.Ceiling?.ToString(), s.Detail })),
                },
            ], cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogEventWriteFailed(ex);
        }
    }

    [LoggerMessage(EventId = LogEventIds.UntrustedConfiguration, Level = LogLevel.Critical,
        Message = "Data root is not trusted; running in degraded mode (no file log, no database): {Reason}")]
    private partial void LogDegradedMode(string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} mutation record(s) were still pending from a previous run and are now Unknown")]
    private partial void LogPendingMarkedUnknown(int count);

    [LoggerMessage(EventId = LogEventIds.UntrustedConfiguration, Level = LogLevel.Warning, Message = "Ignored untrusted safety.json: {Reason}")]
    private partial void LogUntrustedSafetyFile(string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Ignored invalid safety.json: {Reason}")]
    private partial void LogInvalidSafetyFile(string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Safety ceiling resolved: {Ceiling}")]
    private partial void LogCeiling(SafetyCeiling ceiling);

    [LoggerMessage(Level = LogLevel.Information, Message = "Safety source {Source}: {Ceiling} ({Detail})")]
    private partial void LogSource(string source, string ceiling, string detail);

    [LoggerMessage(EventId = LogEventIds.SafetyCeilingLowered, Level = LogLevel.Warning, Message = "Safety ceiling is {Ceiling}")]
    private partial void LogCeilingLowered(SafetyCeiling ceiling);

    [LoggerMessage(Level = LogLevel.Error, Message = "Configured mode for feature {Feature} is invalid; using Audit")]
    private partial void LogInvalidFeatureMode(Exception exception, string feature);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to write the safety.ceiling event")]
    private partial void LogEventWriteFailed(Exception exception);
}
