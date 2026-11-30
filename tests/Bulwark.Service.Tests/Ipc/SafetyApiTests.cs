using Bulwark.Contracts;
using Bulwark.Core.Hosting;
using Bulwark.Ipc;
using Bulwark.Platform.Windows.Hosting;
using Bulwark.Platform.Windows.Safety;
using Bulwark.Service.Hosting;
using Bulwark.Service.Ipc;
using Bulwark.Service.Safety;
using Bulwark.Testing;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bulwark.Service.Tests.Ipc;

public sealed class SafetyApiTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetSafetyStatus_NoEnvironment_ReturnsObserveOnlyWithSevenSources()
    {
        await using var server = await IpcTestServer.StartAsync(Ct, configureServices: UseEnvironment());
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        var status = await connection.User.GetSafetyStatusAsync(Ct);

        Assert.Equal(SafetyCeiling.ObserveOnly, status.Ceiling);
        Assert.Equal(7, status.Sources.Count);
        Assert.Equal(SafetyCeiling.ObserveOnly, status.Sources.Single(s => s.Name == "Baseline").Ceiling);
        Assert.False(status.PanicInProgress);
        Assert.False(status.DegradedMode);
    }

    [Fact]
    public async Task GetSafetyStatus_EnvironmentFull_CannotRaiseCeiling()
    {
        await using var server = await IpcTestServer.StartAsync(Ct, configureServices: UseEnvironment(("BULWARK_SAFETY_CEILING", "Full")));
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        var status = await connection.User.GetSafetyStatusAsync(Ct);

        Assert.Equal(SafetyCeiling.ObserveOnly, status.Ceiling);
    }

    [Fact]
    public async Task GetSafetyStatus_EnvironmentOff_IsOff()
    {
        await using var server = await IpcTestServer.StartAsync(Ct, configureServices: UseEnvironment(("BULWARK_SAFETY_CEILING", "Off")));
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        var status = await connection.User.GetSafetyStatusAsync(Ct);

        Assert.Equal(SafetyCeiling.Off, status.Ceiling);
        Assert.Equal(SafetyCeiling.Off, status.Sources.Single(s => s.Name == "EnvironmentVariable").Ceiling);
    }

    [Fact]
    public async Task Panic_ReasonTooLong_InvalidArgument()
    {
        await using var server = await IpcTestServer.StartAsync(Ct, configureServices: UseEnvironment());
        var target = CreateAdminTarget(server.Host.Services);

        var exception = await Assert.ThrowsAsync<StreamJsonRpc.LocalRpcException>(() =>
            target.PanicAsync(new PanicRequest { Reason = new string('x', PanicRequest.MaxReasonLength + 1) }, Ct));

        Assert.Equal(RpcErrorCodes.InvalidArgument, exception.ErrorCode);
        Assert.Equal(Core.Safety.SafetyCeiling.ObserveOnly, server.Host.Services.GetRequiredService<SafetyRuntime>().State.Current.Ceiling);
    }

    [Fact]
    public async Task Panic_ValidRequest_LowersCeilingToOffAndReportsInStatus()
    {
        await using var server = await IpcTestServer.StartAsync(Ct, configureServices: UseEnvironment());
        var target = CreateAdminTarget(server.Host.Services);

        var result = await target.PanicAsync(new PanicRequest { Reason = "测试" }, Ct);
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);
        var status = await connection.User.GetSafetyStatusAsync(Ct);

        Assert.Equal(0, result.FailedCount);
        Assert.Equal(SafetyCeiling.Off, status.Ceiling);
        Assert.Equal(SafetyCeiling.Off, status.Sources.Single(s => s.Name == "RuntimePanic").Ceiling);
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.RequiresAdmin)]
    public async Task AdminPipe_Panic_RoundTrips()
    {
        TestEnvironment.SkipUnlessElevated();
        await using var server = await IpcTestServer.StartAsync(Ct, configureServices: UseEnvironment());
        await using var admin = await server.ConnectAsync(PipeChannel.Admin, Ct);

        var result = await admin.Admin.PanicAsync(new PanicRequest { Reason = "往返" }, Ct);
        var status = await admin.User.GetSafetyStatusAsync(Ct);

        Assert.Equal(0, result.FailedCount);
        Assert.Equal(SafetyCeiling.Off, status.Ceiling);
    }

    [Fact]
    public async Task DegradedMode_NothingCreatedUnderDataRootAndCeilingOff()
    {
        using var temp = TempDirectory.Create();
        var paths = AppPaths.CreateForTest(ProcessRole.Service, temp.Path, temp.Path, Path.Combine(temp.Path, "config"));
        var suffix = IpcTestServer.NewSuffix();
        using var host = ServiceHost.CreateBuilder(
            ["--environment", Environments.Development],
            builder =>
            {
                builder.Services.AddSingleton<IAppPaths>(paths);
                builder.Services.AddSingleton(new IpcOptions { PipeNameSuffixOverride = suffix });
                UseEnvironment()(builder.Services);
            },
            new DataRootStatus(true, "测试：不受信任")).Build();

        await host.StartAsync(Ct);
        try
        {
            await using var connection = await BulwarkClient.ConnectAsync(
                new BulwarkClientOptions { Development = true, PipeNameSuffixOverride = suffix }, Ct);
            var status = await connection.User.GetSafetyStatusAsync(Ct);

            Assert.Equal(SafetyCeiling.Off, status.Ceiling);
            Assert.True(status.DegradedMode);
            Assert.Equal(SafetyCeiling.Off, status.Sources.Single(s => s.Name == "UntrustedDataRoot").Ceiling);
        }
        finally
        {
            await host.StopAsync(Ct);
        }

        Assert.False(Directory.Exists(Path.Combine(temp.Path, "data")));
        Assert.False(Directory.Exists(Path.Combine(temp.Path, "logs")));
        Assert.False(File.Exists(paths.DatabasePath));
    }

    private static AdminApiTarget CreateAdminTarget(IServiceProvider services) =>
        ActivatorUtilities.CreateInstance<AdminApiTarget>(services, new AdminCaller(TestCallers.Create(PipeChannel.Admin, elevated: true)));

    /// <summary>不读取真实环境变量（开发电脑上可能设置了 BULWARK_SAFETY_CEILING）。</summary>
    private static Action<IServiceCollection> UseEnvironment(params (string Name, string Value)[] values) =>
        services => services.AddSingleton<IEnvironmentReader>(new FixedEnvironment(values.ToDictionary(v => v.Name, v => v.Value)));

    private sealed class FixedEnvironment(Dictionary<string, string> values) : IEnvironmentReader
    {
        public string? GetVariable(string name) => values.TryGetValue(name, out var value) ? value : null;
    }
}
