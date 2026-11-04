using Bulwark.Core;

namespace Bulwark.Core.Tests;

public sealed class ProductInfoTests
{
    [Fact]
    public void Version_Always_DoesNotContainCommitSuffix()
    {
        Assert.DoesNotContain('+', ProductInfo.Version);
    }

    [Fact]
    public void Version_Always_MatchesProductVersion()
    {
        Assert.Equal("0.1.0", ProductInfo.Version);
    }

    [Fact]
    public void Names_Always_AreFixed()
    {
        Assert.Equal("Bulwark", ProductInfo.Name);
        Assert.Equal("壁垒", ProductInfo.DisplayName);
    }
}
