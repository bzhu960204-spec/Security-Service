using System.Collections.Concurrent;

namespace Bulwark.Platform.Windows.Autostart;

/// <summary>
/// 在一个专用的 STA 线程上依次执行工作（外壳 COM 对象需要 STA）。Dispose 后不再接受新工作；
/// 线程是后台线程，正在执行的工作不会阻止进程退出。
/// </summary>
internal sealed class StaWorker : IDisposable
{
    private readonly BlockingCollection<Action> _queue = [];
    private readonly Lock _sync = new();
    private bool _disposed;

    public StaWorker(string name)
    {
        var thread = new Thread(Run) { IsBackground = true, Name = name };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    public Task<T> InvokeAsync<T>(Func<T> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _queue.Add(() =>
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    completion.TrySetCanceled(cancellationToken);
                    return;
                }

                try
                {
                    completion.TrySetResult(work());
                }
                catch (Exception ex)
                {
                    // 异常交给调用方处理，不在 STA 线程上丢失
                    completion.TrySetException(ex);
                }
            }, CancellationToken.None);
        }

        return completion.Task.WaitAsync(cancellationToken);
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _queue.CompleteAdding();
        }
    }

    private void Run()
    {
        try
        {
            foreach (var work in _queue.GetConsumingEnumerable())
            {
                work();
            }
        }
        finally
        {
            _queue.Dispose();
        }
    }
}
