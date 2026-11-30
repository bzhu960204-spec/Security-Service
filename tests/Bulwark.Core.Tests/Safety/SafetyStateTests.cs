using Bulwark.Core.Safety;

namespace Bulwark.Core.Tests.Safety;

public sealed class SafetyStateTests
{
    private static SafetyState Create(SafetyCeiling? file) =>
        new(SafetyCeilingResolver.Resolve(new SafetyInputs { TrustedFileCeiling = file }));

    [Fact]
    public void Lower_ToLowerValue_ChangesCeilingAndRaisesChanged()
    {
        var state = Create(SafetyCeiling.Full);
        SafetyResolution? raised = null;
        state.Changed += (_, resolution) => raised = resolution;

        var changed = state.Lower(SafetyCeiling.Off, SafetySourceNames.RuntimePanic, "测试");

        Assert.True(changed);
        Assert.Equal(SafetyCeiling.Off, state.Current.Ceiling);
        Assert.Same(state.Current, raised);
        var source = state.Current.Sources.Single(s => s.Name == SafetySourceNames.RuntimePanic);
        Assert.Equal(SafetyCeiling.Off, source.Ceiling);
        Assert.Equal("测试", source.Detail);
        Assert.Equal(7, state.Current.Sources.Count);
    }

    [Theory]
    [InlineData(SafetyCeiling.ObserveOnly)]
    [InlineData(SafetyCeiling.Full)]
    public void Lower_SameOrHigherValue_DoesNothing(SafetyCeiling value)
    {
        var state = Create(null);
        var before = state.Current;
        var raised = false;
        state.Changed += (_, _) => raised = true;

        var changed = state.Lower(value, SafetySourceNames.RuntimePanic, "x");

        Assert.False(changed);
        Assert.False(raised);
        Assert.Same(before, state.Current);
    }

    [Theory]
    [InlineData(SafetySourceNames.Baseline)]
    [InlineData(SafetySourceNames.TrustedFile)]
    public void Lower_StartingSourceName_Throws(string name) =>
        Assert.Throws<ArgumentException>(() => Create(SafetyCeiling.Full).Lower(SafetyCeiling.Off, name, "x"));

    [Fact]
    public void Lower_NewSourceName_IsAppended()
    {
        var state = Create(SafetyCeiling.Full);

        state.Lower(SafetyCeiling.ObserveOnly, "Other", "x");

        Assert.Equal(SafetyCeiling.ObserveOnly, state.Current.Ceiling);
        Assert.Equal(8, state.Current.Sources.Count);
    }

    [Fact]
    public void Lower_SubscriberThrows_CeilingLoweredAllSubscribersNotifiedThenThrows()
    {
        // T0.11 R3
        var state = Create(SafetyCeiling.Full);
        var notified = new List<string>();
        state.Changed += (_, _) => notified.Add("first");
        state.Changed += (_, _) => throw new InvalidOperationException("boom");
        state.Changed += (_, _) => notified.Add("third");

        var exception = Assert.Throws<AggregateException>(() => state.Lower(SafetyCeiling.Off, SafetySourceNames.RuntimePanic, "x"));

        Assert.IsType<InvalidOperationException>(Assert.Single(exception.InnerExceptions));
        Assert.Equal(["first", "third"], notified);
        Assert.Equal(SafetyCeiling.Off, state.Current.Ceiling);
    }
}
