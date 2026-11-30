using System.Text.Json;

using Bulwark.Core.Features;
using Bulwark.Core.Safety;
using Bulwark.Core.Settings;
using Bulwark.Service.Features;
using Bulwark.Service.Tests.Ipc;

using Microsoft.Extensions.Logging;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Bulwark.Service.Tests.Features;

public sealed class FeatureModeConfigurationTests
{
    private static readonly FeatureId Feature = new("test.alpha");
    private static readonly string Key = "feature.test.alpha.mode";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (FeatureModeConfiguration Configuration, ISettingsStore Settings, CapturingLoggerProvider Logs) Create()
    {
        var settings = Substitute.For<ISettingsStore>();
        var logs = new CapturingLoggerProvider();
        var registry = new FeatureRegistry([SupervisorHarness.Descriptor(Feature.Value)], []);
        var factory = LoggerFactory.Create(builder => builder.AddProvider(logs));
        return (new FeatureModeConfiguration(registry, settings, factory.CreateLogger<FeatureModeConfiguration>()), settings, logs);
    }

    [Fact]
    public async Task LoadAsync_StoredMode_IsUsed()
    {
        var (configuration, settings, _) = Create();
        settings.GetAsync<FeatureMode?>(Key, Arg.Any<CancellationToken>()).Returns(FeatureMode.Enforce);

        await configuration.LoadAsync(Ct);

        Assert.Equal(FeatureMode.Enforce, configuration.GetConfigured(Feature));
    }

    [Fact]
    public async Task LoadAsync_NotConfigured_IsAudit()
    {
        var (configuration, _, _) = Create();

        await configuration.LoadAsync(Ct);

        Assert.Equal(FeatureMode.Audit, configuration.GetConfigured(Feature));
    }

    public static TheoryData<Exception> ReadFailures => new()
    {
        new JsonException("bad json"),
        new IOException("disk"),
        new InvalidOperationException("database is locked"),
    };

    [Theory]
    [MemberData(nameof(ReadFailures))]
    public async Task LoadAsync_SettingsThrowsAnyException_UsesAuditAndLogsError(Exception failure)
    {
        var (configuration, settings, logs) = Create();
        settings.GetAsync<FeatureMode?>(Key, Arg.Any<CancellationToken>()).ThrowsAsync(failure);

        await configuration.LoadAsync(Ct);

        Assert.Equal(FeatureMode.Audit, configuration.GetConfigured(Feature));
        Assert.Contains(logs.Entries, e => e.Level == LogLevel.Error && ReferenceEquals(e.Exception, failure));
    }

    [Fact]
    public async Task LoadAsync_UndefinedEnumValue_UsesAudit()
    {
        var (configuration, settings, _) = Create();
        settings.GetAsync<FeatureMode?>(Key, Arg.Any<CancellationToken>()).Returns((FeatureMode)99);

        await configuration.LoadAsync(Ct);

        Assert.Equal(FeatureMode.Audit, configuration.GetConfigured(Feature));
    }

    [Fact]
    public async Task SetConfiguredAsync_Success_WritesSettingsThenUpdatesAndRaisesChanged()
    {
        var (configuration, settings, _) = Create();
        var raised = new List<FeatureId>();
        configuration.Changed += (_, feature) => raised.Add(feature);

        await configuration.SetConfiguredAsync(Feature, FeatureMode.Disabled, "S-1-5-21-1-500", Ct);

        await settings.Received(1).SetAsync(Key, FeatureMode.Disabled, "S-1-5-21-1-500", Arg.Any<CancellationToken>());
        Assert.Equal(FeatureMode.Disabled, configuration.GetConfigured(Feature));
        Assert.Equal([Feature], raised);
    }

    [Fact]
    public async Task SetConfiguredAsync_SettingsWriteFails_MemoryUnchangedAndNoChangedEvent()
    {
        var (configuration, settings, _) = Create();
        settings.SetAsync(Key, Arg.Any<FeatureMode>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).ThrowsAsync(new IOException("disk"));
        var raised = 0;
        configuration.Changed += (_, _) => raised++;

        await Assert.ThrowsAsync<IOException>(() => configuration.SetConfiguredAsync(Feature, FeatureMode.Disabled, "S-1-5-21-1-500", Ct));

        Assert.Equal(FeatureMode.Audit, configuration.GetConfigured(Feature));
        Assert.Equal(0, raised);
    }

    [Fact]
    public async Task SetConfiguredAsync_UnregisteredFeature_ThrowsArgumentException()
    {
        var (configuration, settings, _) = Create();

        await Assert.ThrowsAsync<ArgumentException>(
            () => configuration.SetConfiguredAsync(new FeatureId("not.registered"), FeatureMode.Enforce, "S-1-5-21-1-500", Ct));

        await settings.DidNotReceiveWithAnyArgs().SetAsync(Key, FeatureMode.Audit, null, CancellationToken.None);
    }
}
