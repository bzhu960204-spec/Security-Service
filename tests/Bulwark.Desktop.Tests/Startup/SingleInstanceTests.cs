using Bulwark.Desktop.Startup;

namespace Bulwark.Desktop.Tests.Startup;

public sealed class SingleInstanceTests
{
    // 互斥体持有线程相关，所以这里的测试都是同步的
    private static (string Mutex, string Event) UniqueNames()
    {
        var suffix = Guid.NewGuid().ToString("N");
        return ($@"Local\Bulwark.Tests.{suffix}", $@"Local\Bulwark.Tests.Activate.{suffix}");
    }

    [Fact]
    public void TryAcquire_FirstInstance_ReturnsInstance()
    {
        var (mutex, activate) = UniqueNames();

        using var instance = SingleInstance.TryAcquire(mutex, activate, () => { }, out var signaled);

        Assert.NotNull(instance);
        Assert.False(signaled);
    }

    [Fact]
    public void TryAcquire_SecondInstance_ReturnsNullAndActivatesFirst()
    {
        var (mutex, activate) = UniqueNames();
        using var activated = new ManualResetEventSlim();
        using var first = SingleInstance.TryAcquire(mutex, activate, activated.Set, out _);

        var second = SingleInstance.TryAcquire(mutex, activate, () => { }, out var signaled);

        Assert.NotNull(first);
        Assert.Null(second);
        Assert.True(signaled);
        Assert.True(activated.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void TryAcquire_AfterFirstInstanceDisposed_CanBeAcquiredAgain()
    {
        var (mutex, activate) = UniqueNames();
        SingleInstance.TryAcquire(mutex, activate, () => { }, out _)?.Dispose();

        using var again = SingleInstance.TryAcquire(mutex, activate, () => { }, out _);

        Assert.NotNull(again);
    }

    [Fact]
    public void TryAcquire_MutexHeldButNoActivateEvent_ReturnsNullWithoutSignal()
    {
        var (mutex, activate) = UniqueNames();
        using var holder = new Mutex(initiallyOwned: false, mutex);

        // 互斥体存在但没有对应的激活事件：通知失败，但仍然不会成为第二个实例
        var instance = SingleInstance.TryAcquire(mutex, activate, () => { }, out var signaled);

        Assert.Null(instance);
        Assert.False(signaled);
    }
}
