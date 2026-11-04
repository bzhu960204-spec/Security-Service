using Bulwark.Desktop.Services;

namespace Bulwark.Desktop.Tests.Services;

public sealed class ReconnectScheduleTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 5)]
    [InlineData(3, 10)]
    [InlineData(4, 10)]
    [InlineData(100, 10)]
    public void GetDelay_FailureCount_FollowsAdr0008Schedule(int failureCount, int expectedSeconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), ReconnectSchedule.GetDelay(failureCount));
    }

    [Fact]
    public void GetDelay_NegativeFailureCount_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ReconnectSchedule.GetDelay(-1));
    }
}
