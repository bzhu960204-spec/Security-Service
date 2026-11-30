using System.Text.Json;

using Bulwark.Core.Compliance;
using Bulwark.Core.Compliance.Facts;
using Bulwark.Core.Settings;
using Bulwark.Ipc;

namespace Bulwark.Service.Tests.Compliance;

/// <summary>可控状态的检查规则。</summary>
internal sealed class StubCheck(string id, string title) : IComplianceCheck
{
    private volatile int _status = (int)ComplianceStatus.Pass;

    public string Id => id;

    public string Title => title;

    public ComplianceCategory Category => ComplianceCategory.Antivirus;

    public ComplianceSeverity Severity => ComplianceSeverity.High;

    public ComplianceStatus Status
    {
        get => (ComplianceStatus)_status;
        set => _status = (int)value;
    }

    public ComplianceCheckResult Evaluate(ComplianceFacts facts) => new()
    {
        CheckId = id,
        Status = Status,
        Detail = Status.ToString(),
        Recommendation = Status is ComplianceStatus.Pass ? null : "建议",
    };
}

/// <summary>返回全部不可用的事实；可以用 <see cref="Gate"/> 让采集暂停，以测试并发调用。</summary>
internal sealed class FakeFactSource(TimeProvider time) : IComplianceFactSource
{
    private int _calls;

    public int Calls => Volatile.Read(ref _calls);

    public TaskCompletionSource? Gate { get; set; }

    public static ComplianceFacts Unavailable(DateTimeOffset collectedAt)
    {
        const string reason = "测试：不可用";
        return new ComplianceFacts
        {
            CollectedAt = collectedAt,
            Os = Fact<OsFacts>.Unavailable(reason),
            Defender = Fact<DefenderFacts>.Unavailable(reason),
            Firewall = Fact<FirewallFacts>.Unavailable(reason),
            Encryption = Fact<EncryptionFacts>.Unavailable(reason),
            Updates = Fact<UpdateFacts>.Unavailable(reason),
            Accounts = Fact<AccountFacts>.Unavailable(reason),
            SecureBoot = Fact<SecureBootFacts>.Unavailable(reason),
            Hardening = Fact<HardeningFacts>.Unavailable(reason),
        };
    }

    public async Task<ComplianceFacts> CollectAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        if (Gate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        return Unavailable(time.GetUtcNow());
    }
}

/// <summary>以 JSON 保存的内存 settings；可以直接写入原始文本模拟损坏的内容。</summary>
internal sealed class InMemorySettingsStore : ISettingsStore
{
    private readonly Lock _sync = new();
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

    public void SetRaw(string key, string json)
    {
        lock (_sync)
        {
            _values[key] = json;
        }
    }

    public string? GetRaw(string key)
    {
        lock (_sync)
        {
            return _values.GetValueOrDefault(key);
        }
    }

    public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken) =>
        Task.FromResult(GetRaw(key) is { } json ? JsonSerializer.Deserialize<T>(json, BulwarkJson.Options) : default);

    public Task SetAsync<T>(string key, T value, string? updatedBy, CancellationToken cancellationToken)
    {
        SetRaw(key, JsonSerializer.Serialize(value, BulwarkJson.Options));
        return Task.CompletedTask;
    }

    public Task<bool> RemoveAsync(string key, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            return Task.FromResult(_values.Remove(key));
        }
    }
}
