using Bulwark.Platform.Windows.Autostart;

namespace Bulwark.Platform.Windows.Tests.Autostart;

public sealed class StaWorkerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task InvokeAsync_RunsOnSingleStaThread()
    {
        using var worker = new StaWorker("test");

        var first = await worker.InvokeAsync(() => (Thread.CurrentThread.GetApartmentState(), Environment.CurrentManagedThreadId), Ct);
        var second = await worker.InvokeAsync(() => Environment.CurrentManagedThreadId, Ct);

        Assert.Equal(ApartmentState.STA, first.Item1);
        Assert.Equal(first.Item2, second);
        Assert.NotEqual(Environment.CurrentManagedThreadId, second);
    }

    [Fact]
    public async Task InvokeAsync_WorkThrows_ExceptionReachesCallerAndWorkerKeepsRunning()
    {
        using var worker = new StaWorker("test");

        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.InvokeAsync<int>(() => throw new InvalidOperationException("boom"), Ct));

        Assert.Equal(42, await worker.InvokeAsync(() => 42, Ct));
    }

    [Fact]
    public async Task InvokeAsync_AlreadyCanceled_DoesNotRunWork()
    {
        using var worker = new StaWorker("test");
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        var ran = false;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => worker.InvokeAsync(() => ran = true, canceled.Token));
        await worker.InvokeAsync(() => 0, Ct);

        Assert.False(ran);
    }

    [Fact]
    public void InvokeAsync_AfterDispose_Throws()
    {
        using var worker = new StaWorker("test");
        worker.Dispose();
        worker.Dispose();

        Assert.Throws<ObjectDisposedException>(() => { _ = worker.InvokeAsync(() => 0, Ct); });
    }
}
