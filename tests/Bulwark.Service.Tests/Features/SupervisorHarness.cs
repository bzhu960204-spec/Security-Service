using Bulwark.Core.Events;
using Bulwark.Core.Features;
using Bulwark.Core.Safety;
using Bulwark.Core.Settings;
using Bulwark.Service.Features;
using Bulwark.Service.Safety;
using Bulwark.Service.Tests.Ipc;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

using NSubstitute;

namespace Bulwark.Service.Tests.Features;

/// <summary>真实的 FeatureSupervisor + FeatureModeConfiguration + SafetyState，时间由 FakeTimeProvider 控制。</summary>
internal sealed class SupervisorHarness : IAsyncDisposable
{
    public SupervisorHarness(params FakeFeature[] runners)
        : this([.. runners.Select(r => Descriptor(r.Id.Value))], runners)
    {
    }

    public SupervisorHarness(IReadOnlyList<FeatureDescriptor> descriptors, IReadOnlyList<IFeature> runners)
    {
        var registry = new FeatureRegistry(descriptors, runners);
        Settings = Substitute.For<ISettingsStore>();
        Configuration = new FeatureModeConfiguration(registry, Settings, NullLogger<FeatureModeConfiguration>.Instance);
        State = new SafetyState(SafetyCeilingResolver.Resolve(new SafetyInputs()));

        var gate = Substitute.For<IMutationGate>();
        var panic = new PanicCoordinator(
            Substitute.For<IPanicFlagStore>(),
            State,
            Substitute.For<IMutationStore>(),
            gate,
            [],
            Substitute.For<IEventStore>(),
            Time,
            NullLogger<PanicCoordinator>.Instance,
            CancellationToken.None);
        var runtime = new SafetyRuntime();
        runtime.Initialize(State, new FeatureModeProvider(Configuration, State), gate, panic);

        Supervisor = new FeatureSupervisor(registry, Configuration, runtime, Notifications, Time, NullLogger<FeatureSupervisor>.Instance);
    }

    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero));

    public ISettingsStore Settings { get; }

    public FeatureModeConfiguration Configuration { get; }

    public SafetyState State { get; }

    public RecordingNotificationPublisher Notifications { get; } = new();

    public FeatureSupervisor Supervisor { get; }

    public static FeatureDescriptor Descriptor(string id) => new(new FeatureId(id), $"功能 {id}", "测试用");

    public Task StartAsync() => Supervisor.StartAsync(TestContext.Current.CancellationToken);

    public FeatureStatus Status(FeatureId feature) => Supervisor.GetStatuses().Single(s => s.Id == feature);

    public Task SetModeAsync(FeatureId feature, FeatureMode mode) =>
        Configuration.SetConfiguredAsync(feature, mode, "S-1-5-21-1-500", TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync()
    {
        await Supervisor.StopAsync(CancellationToken.None);
        Supervisor.Dispose();
    }
}
