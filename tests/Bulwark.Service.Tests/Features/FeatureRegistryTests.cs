using Bulwark.Core.Features;
using Bulwark.Service.Features;

namespace Bulwark.Service.Tests.Features;

public sealed class FeatureRegistryTests
{
    [Fact]
    public void Constructor_DuplicateDescriptorId_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new FeatureRegistry(
            [SupervisorHarness.Descriptor("test.alpha"), SupervisorHarness.Descriptor("test.alpha")],
            []));

        Assert.Contains("test.alpha", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Constructor_RunnerWithoutDescriptor_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => new FeatureRegistry(
            [SupervisorHarness.Descriptor("test.alpha")],
            [new FakeFeature("test.other")]));
    }

    [Fact]
    public void Constructor_TwoRunnersForOneFeature_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => new FeatureRegistry(
            [SupervisorHarness.Descriptor("test.alpha")],
            [new FakeFeature("test.alpha"), new FakeFeature("test.alpha")]));
    }

    [Fact]
    public void Constructor_Valid_KeepsOrderAndFindsRunners()
    {
        var runner = new FakeFeature("test.beta");
        var registry = new FeatureRegistry(
            [SupervisorHarness.Descriptor("test.beta"), SupervisorHarness.Descriptor("test.alpha")],
            [runner]);

        Assert.Equal(["test.beta", "test.alpha"], registry.Descriptors.Select(d => d.Id.Value));
        Assert.Same(runner, registry.FindRunner(runner.Id));
        Assert.Null(registry.FindRunner(new("test.alpha")));
        Assert.True(registry.IsRegistered(new("test.alpha")));
        Assert.False(registry.IsRegistered(new("test.gamma")));
    }

    [Fact]
    public async Task Host_DuplicateDescriptor_FailsToStart()
    {
        using var temp = Bulwark.Testing.TempDirectory.Create();
        using var host = Ipc.IpcTestServer.Build(
            temp,
            Ipc.IpcTestServer.NewSuffix(),
            configureServices: services =>
            {
                Ipc.FixedEnvironmentReader.Use()(services);
                services.AddFeatureDescriptor(SupervisorHarness.Descriptor("test.alpha"));
                services.AddFeatureDescriptor(SupervisorHarness.Descriptor("test.alpha"));
            });

        await Assert.ThrowsAsync<InvalidOperationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
    }
}
