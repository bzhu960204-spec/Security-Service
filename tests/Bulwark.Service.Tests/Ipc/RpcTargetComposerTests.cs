using Bulwark.Contracts;
using Bulwark.Ipc;
using Bulwark.Service.Ipc;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using NSubstitute;

using StreamJsonRpc;

namespace Bulwark.Service.Tests.Ipc;

public sealed class RpcTargetComposerTests
{
    private static ServiceProvider CreateServices()
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(Environments.Development);
        return new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<ServiceClock>()
            .AddSingleton(environment)
            // 组合器只构造目标对象，不调用安全相关方法：未初始化的 SafetyRuntime 即可
            .AddSingleton<Service.Safety.SafetyRuntime>()
            .AddSingleton(Service.Safety.DataRootStatus.Trusted)
            .AddSingleton(Substitute.For<Core.Events.IEventStore>())
            .AddSingleton(Substitute.For<Core.Safety.IMutationStore>())
            .AddSingleton(Substitute.For<Core.Features.IFeatureModeConfiguration>())
            .AddSingleton(new Service.Features.FeatureRegistry([], []))
            .AddSingleton<Service.Features.FeatureSupervisor>()
            .AddSingleton<INotificationPublisher>(new RecordingNotificationPublisher())
            .AddSingleton<Core.Diagnostics.ICorrelationContext>(new RpcCallContext())
            .AddSingleton(Substitute.For<Core.Compliance.IComplianceFactSource>())
            .AddSingleton(Substitute.For<Core.Events.IEventPublisher>())
            .AddSingleton(Substitute.For<Core.Settings.ISettingsStore>())
            .AddSingleton<Service.Compliance.ComplianceService>()
            .AddSingleton(Substitute.For<Core.Defender.IDefenderClient>())
            .AddSingleton(Substitute.For<Core.Defender.IDefenderOperationRunner>())
            .AddSingleton(Substitute.For<Core.Safety.IMutationGate>())
            .AddSingleton(Substitute.For<Platform.Windows.FileSystem.ILocalDirectoryInspector>())
            .AddSingleton<Service.Defender.DefenderApi>()
            .AddSingleton(Substitute.For<Core.Autostart.IAutostartCollector>())
            .AddSingleton<Service.Autostart.AutostartQueryService>()
            .AddSingleton(Substitute.For<Core.Boot.IBootPerformanceReader>())
            .AddSingleton<Service.Boot.BootQueryService>()
            .AddSingleton(Substitute.For<Core.Activity.IActivityStore>())
            .AddSingleton(Substitute.For<Core.Activity.ISysmonDetector>())
            .AddSingleton<Service.Activity.ActivityQueryService>()
            .AddLogging()
            .BuildServiceProvider();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Compose_UserChannel_NeverIncludesAdminTarget(bool elevated, bool system)
    {
        using var services = CreateServices();
        var caller = TestCallers.Create(PipeChannel.User, elevated, system);

        var targets = RpcTargetComposer.Compose(caller, services);

        var target = Assert.Single(targets);
        Assert.IsType<UserApiTarget>(target.Target);
        Assert.Equal(RpcMethodNames.UserPrefix, target.MethodNamePrefix);
        Assert.Equal(typeof(IUserApi), target.ContractType);
        Assert.DoesNotContain(targets, t => t.Target is IAdminApi);
    }

    [Fact]
    public void Compose_AdminChannelNonAdmin_Throws()
    {
        using var services = CreateServices();
        var caller = TestCallers.Create(PipeChannel.Admin);

        var ex = Assert.Throws<LocalRpcException>(() => RpcTargetComposer.Compose(caller, services));

        Assert.Equal(RpcErrorCodes.AccessDenied, ex.ErrorCode);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Compose_AdminChannelAdministrator_IncludesUserAndAdminTargets(bool elevated, bool system)
    {
        using var services = CreateServices();
        var caller = TestCallers.Create(PipeChannel.Admin, elevated, system);

        var targets = RpcTargetComposer.Compose(caller, services);

        Assert.Equal(2, targets.Count);
        Assert.IsType<UserApiTarget>(targets[0].Target);
        Assert.Equal(RpcMethodNames.UserPrefix, targets[0].MethodNamePrefix);
        Assert.Equal(typeof(IUserApi), targets[0].ContractType);
        var admin = Assert.IsType<AdminApiTarget>(targets[1].Target);
        Assert.Equal(RpcMethodNames.AdminPrefix, targets[1].MethodNamePrefix);
        Assert.Equal(typeof(IAdminApi), targets[1].ContractType);
        Assert.Same(caller, admin.Caller.Context);
    }

    [Fact]
    public async Task UserApiTarget_WhoAmI_MapsCallerContext()
    {
        using var services = CreateServices();
        var caller = TestCallers.Create(PipeChannel.Admin, elevated: true);
        var target = Assert.IsType<UserApiTarget>(RpcTargetComposer.Compose(caller, services)[0].Target);

        var info = await target.WhoAmIAsync(TestContext.Current.CancellationToken);

        Assert.Equal(caller.UserSid, info.UserSid);
        Assert.Equal(caller.UserName, info.UserName);
        Assert.Equal(caller.ProcessId, info.ProcessId);
        Assert.True(info.IsElevatedAdministrator);
        Assert.False(info.IsLocalSystem);
        Assert.Equal("Admin", info.Channel);
    }
}
