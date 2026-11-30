namespace Bulwark.Core.Safety;

/// <summary>线程安全的 <see cref="ISafetyState"/>。运行时只能降低上限。</summary>
public sealed class SafetyState : ISafetyState
{
    private readonly Lock _sync = new();
    private SafetyResolution _current;

    public SafetyState(SafetyResolution initial)
    {
        ArgumentNullException.ThrowIfNull(initial);
        _current = initial;
    }

    public event EventHandler<SafetyResolution>? Changed;

    public SafetyResolution Current
    {
        get
        {
            lock (_sync)
            {
                return _current;
            }
        }
    }

    public bool Lower(SafetyCeiling ceiling, string sourceName, string detail)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceName);
        ArgumentNullException.ThrowIfNull(detail);
        // 起点来源不能经由 Lower 写入：它们会被 Compute 当作提高上限的依据
        if (sourceName is SafetySourceNames.Baseline or SafetySourceNames.TrustedFile)
        {
            throw new ArgumentException("Baseline and TrustedFile cannot be set at runtime.", nameof(sourceName));
        }

        SafetyResolution updated;
        lock (_sync)
        {
            if (ceiling >= _current.Ceiling)
            {
                return false;
            }

            var sources = _current.Sources.ToList();
            var index = sources.FindIndex(s => s.Name == sourceName);
            if (index >= 0)
            {
                sources[index] = new CeilingSourceResult(sourceName, ceiling, detail);
            }
            else
            {
                sources.Add(new CeilingSourceResult(sourceName, ceiling, detail));
            }

            // 新值严格低于当前值，按规则重新计算的结果必然不高于当前值
            var recomputed = SafetyCeilingResolver.Compute(sources);
            updated = new SafetyResolution(recomputed < _current.Ceiling ? recomputed : _current.Ceiling, sources);
            _current = updated;
        }

        NotifyAll(updated);
        return true;
    }

    // 逐个通知：一个订阅者失败不能让后面的订阅者（例如要停止监听的功能）收不到通知。
    // 新的上限此时已经生效；失败汇总后抛给调用方处理
    private void NotifyAll(SafetyResolution updated)
    {
        if (Changed is not { } handlers)
        {
            return;
        }

        List<Exception>? failures = null;
        foreach (var handler in handlers.GetInvocationList().Cast<EventHandler<SafetyResolution>>())
        {
            try
            {
                handler(this, updated);
            }
            catch (Exception ex)
            {
                (failures ??= []).Add(ex);
            }
        }

        if (failures is not null)
        {
            throw new AggregateException("One or more safety ceiling subscribers failed.", failures);
        }
    }
}
