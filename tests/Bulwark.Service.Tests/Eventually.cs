namespace Bulwark.Service.Tests;

/// <summary>等待后台任务（线程池上）达到某个状态；超时则测试失败。</summary>
internal static class Eventually
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    public static async Task AssertAsync(Func<bool> condition, string because, TimeSpan? timeout = null)
    {
        var started = TimeProvider.System.GetTimestamp();
        var limit = timeout ?? DefaultTimeout;
        while (!condition())
        {
            if (TimeProvider.System.GetElapsedTime(started) > limit)
            {
                Assert.Fail($"Timed out waiting: {because}");
            }

            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>给后台任务一点时间，用于断言“某件事没有发生”。</summary>
    public static Task SettleAsync() => Task.Delay(200, TestContext.Current.CancellationToken);
}
