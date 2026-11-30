using Bulwark.Core.Compliance.Facts;
using Bulwark.Platform.Windows.Compliance;
using Bulwark.Testing;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Bulwark.Platform.Windows.Tests.Compliance;

public sealed class WindowsComplianceFactSourceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ComplianceFactCollectors Collectors(
        IFactCollector<DefenderFacts>? defender = null,
        IFactCollector<FirewallFacts>? firewall = null,
        IFactCollector<OsFacts>? os = null) => new(
        os ?? Stub.Of(new OsFacts { EditionId = "Professional", BuildNumber = 26100 }),
        defender ?? Stub.Of(new DefenderFacts
        {
            AmRunningMode = "Normal",
            AntivirusEnabled = true,
            RealTimeProtectionEnabled = true,
            BehaviorMonitorEnabled = true,
            IoavProtectionEnabled = true,
            OnAccessProtectionEnabled = true,
        }),
        firewall ?? Stub.Of(new FirewallFacts { Profiles = [new FirewallProfileFact("Public", true, "Block")] }),
        Stub.Of(new EncryptionFacts { SystemDriveProtection = EncryptionProtection.On }),
        Stub.Of(new UpdateFacts { UpdateServiceStartType = "Manual" }),
        Stub.Of(new AccountFacts { AdministratorMemberCount = 1, BuiltinAdministratorEnabled = false, GuestEnabled = false }),
        Stub.Of(new SecureBootFacts { UefiSecureBootEnabled = true }),
        Stub.Of(new HardeningFacts
        {
            UacEnabled = true,
            ConsentPromptBehaviorAdmin = 5,
            PromptOnSecureDesktop = true,
            AutoRunDisabledForAllDrives = true,
            RemoteDesktopEnabled = false,
        }));

    [Fact]
    public async Task CollectAsync_OneCollectorThrows_OnlyThatGroupUnavailable()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero));
        var failing = Stub.Throwing<DefenderFacts>(new InvalidOperationException("secret wmi detail"), "无法读取 Defender 状态");
        var source = new WindowsComplianceFactSource(Collectors(defender: failing), time, NullLogger<WindowsComplianceFactSource>.Instance);

        var facts = await source.CollectAsync(Ct);

        Assert.False(facts.Defender.IsAvailable);
        Assert.Equal("无法读取 Defender 状态", facts.Defender.UnavailableReason);
        Assert.True(facts.Os.IsAvailable);
        Assert.True(facts.Firewall.IsAvailable);
        Assert.True(facts.Encryption.IsAvailable);
        Assert.True(facts.Updates.IsAvailable);
        Assert.True(facts.Accounts.IsAvailable);
        Assert.True(facts.SecureBoot.IsAvailable);
        Assert.True(facts.Hardening.IsAvailable);
        Assert.Equal(time.GetUtcNow(), facts.CollectedAt);
    }

    [Fact]
    public async Task CollectAsync_CollectorReturnsUnavailable_KeepsItsReason()
    {
        var unsupported = new Stub<FirewallFacts>(_ => Fact<FirewallFacts>.Unavailable("测试原因"), "不应使用");
        var source = new WindowsComplianceFactSource(Collectors(firewall: unsupported), TimeProvider.System, NullLogger<WindowsComplianceFactSource>.Instance);

        var facts = await source.CollectAsync(Ct);

        Assert.Equal("测试原因", facts.Firewall.UnavailableReason);
    }

    [Fact]
    public async Task CollectAsync_CollectorHangs_TimesOutAsUnavailable()
    {
        var time = new FakeTimeProvider();
        var hanging = new Stub<DefenderFacts>(
            async token =>
            {
                await Task.Delay(Timeout.Infinite, token);
                throw new InvalidOperationException("unreachable");
            },
            "无法读取 Defender 状态");
        var os = Stub.Of(new OsFacts { EditionId = "Professional", BuildNumber = 26100 });
        var source = new WindowsComplianceFactSource(Collectors(defender: hanging, os: os), time, NullLogger<WindowsComplianceFactSource>.Instance);

        var collecting = source.CollectAsync(Ct);
        // 推进时间会让所有尚未完成的组一起超时：先等其他组在线程池上读完
        await WaitUntilAsync(() => os.Calls == 1);
        await Task.Delay(200, Ct);
        time.Advance(WindowsComplianceFactSource.CollectorTimeout);
        var facts = await collecting.WaitAsync(TimeSpan.FromSeconds(10), Ct);

        Assert.Equal(WindowsComplianceFactSource.TimeoutReason, facts.Defender.UnavailableReason);
        Assert.True(facts.Os.IsAvailable);
    }

    [Fact]
    public async Task CollectAsync_CallerCancels_Throws()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var source = new WindowsComplianceFactSource(Collectors(), TimeProvider.System, NullLogger<WindowsComplianceFactSource>.Instance);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => source.CollectAsync(cts.Token));
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.Integration)]
    public async Task CollectAsync_ThisMachine_DoesNotThrowAndOsIsAvailable()
    {
        var source = new WindowsComplianceFactSource(TimeProvider.System, NullLogger<WindowsComplianceFactSource>.Instance);
        var started = TimeProvider.System.GetTimestamp();

        var facts = await source.CollectAsync(Ct);

        var elapsed = TimeProvider.System.GetElapsedTime(started);
        TestContext.Current.TestOutputHelper?.WriteLine($"Full compliance collection took {elapsed.TotalMilliseconds:F0} ms");
        Assert.True(facts.Os.IsAvailable, facts.Os.UnavailableReason);
        AssertAvailableOrExplained(facts.Defender);
        AssertAvailableOrExplained(facts.Firewall);
        AssertAvailableOrExplained(facts.Encryption);
        AssertAvailableOrExplained(facts.Updates);
        AssertAvailableOrExplained(facts.Accounts);
        AssertAvailableOrExplained(facts.SecureBoot);
        AssertAvailableOrExplained(facts.Hardening);
        // 每组限时 15 秒且并行，整体不会超过太多
        Assert.True(elapsed < TimeSpan.FromSeconds(30), $"Collection took {elapsed}");
    }

    private static void AssertAvailableOrExplained<T>(Fact<T> fact)
        where T : class =>
        Assert.True(fact.IsAvailable || !string.IsNullOrWhiteSpace(fact.UnavailableReason));

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var started = TimeProvider.System.GetTimestamp();
        while (!condition())
        {
            Assert.True(TimeProvider.System.GetElapsedTime(started) < TimeSpan.FromSeconds(10), "Timed out waiting for the collector.");
            await Task.Delay(10, Ct);
        }
    }

    private static class Stub
    {
        public static Stub<T> Of<T>(T value)
            where T : class => new(_ => Fact<T>.Of(value), "不应使用");

        public static Stub<T> Throwing<T>(Exception exception, string failureReason)
            where T : class => new(new Func<CancellationToken, Fact<T>>(_ => throw exception), failureReason);
    }

    private sealed class Stub<T>(Func<CancellationToken, Task<Fact<T>>> collect, string failureReason) : IFactCollector<T>
        where T : class
    {
        private int _calls;

        public Stub(Func<CancellationToken, Fact<T>> collect, string failureReason)
            : this(token => Task.FromResult(collect(token)), failureReason)
        {
        }

        public string FailureReason { get; } = failureReason;

        public int Calls => Volatile.Read(ref _calls);

        public Task<Fact<T>> CollectAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            return collect(cancellationToken);
        }
    }
}
