namespace Bulwark.Desktop.Startup;

/// <summary>每个用户会话一个 Desktop 实例（命名互斥体）；后启动的实例通过命名事件通知已有实例激活窗口。</summary>
internal sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _activate;
    private readonly RegisteredWaitHandle _registration;

    private SingleInstance(Mutex mutex, EventWaitHandle activate, Action onActivate)
    {
        _mutex = mutex;
        _activate = activate;
        _registration = ThreadPool.RegisterWaitForSingleObject(
            activate,
            (_, _) => onActivate(),
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);
    }

    /// <summary>成为第一个实例返回实例对象；已有实例时返回 null，并通知它激活窗口（<paramref name="signaledExisting"/> 表示通知是否成功）。</summary>
    public static SingleInstance? TryAcquire(string mutexName, string activateEventName, Action onActivate, out bool signaledExisting)
    {
        ArgumentNullException.ThrowIfNull(onActivate);

        var mutex = new Mutex(initiallyOwned: true, mutexName, out var createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            signaledExisting = SignalExisting(activateEventName);
            return null;
        }

        signaledExisting = false;
        var activate = new EventWaitHandle(initialState: false, EventResetMode.AutoReset, activateEventName);
        return new SingleInstance(mutex, activate, onActivate);
    }

    public void Dispose()
    {
        _registration.Unregister(null);
        _activate.Dispose();

        // 不调用 ReleaseMutex：它必须在获得互斥体的线程上调用；关闭句柄即释放
        _mutex.Dispose();
    }

    private static bool SignalExisting(string activateEventName)
    {
        try
        {
            using var existing = EventWaitHandle.OpenExisting(activateEventName);
            return existing.Set();
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            // 第一个实例刚好在退出，事件已不存在
            return false;
        }
    }
}
