using System.Diagnostics.CodeAnalysis;

namespace Bulwark.Core.Compliance.Facts;

/// <summary>一组事实：要么有值，要么带着不可用的原因（中文）（ADR-0010 §2）。</summary>
public sealed record Fact<T>
    where T : class
{
    private Fact(T? value, string? unavailableReason)
    {
        Value = value;
        UnavailableReason = unavailableReason;
    }

    public T? Value { get; }

    public string? UnavailableReason { get; }

    [MemberNotNullWhen(true, nameof(Value))]
    [MemberNotNullWhen(false, nameof(UnavailableReason))]
    public bool IsAvailable => Value is not null;

    // ADR-0010 §2 规定的工厂方法；调用处总是写明类型参数（Fact<OsFacts>.Of(...)），不存在 CA1000 担心的推断问题
#pragma warning disable CA1000
    public static Fact<T> Of(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new Fact<T>(value, null);
    }

    public static Fact<T> Unavailable(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new Fact<T>(null, reason);
    }
#pragma warning restore CA1000
}
