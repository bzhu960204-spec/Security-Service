using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Tests.Compliance;

public sealed class FactTests
{
    [Fact]
    public void Of_Value_IsAvailable()
    {
        var value = new SecureBootFacts { UefiSecureBootEnabled = true };

        var fact = Fact<SecureBootFacts>.Of(value);

        Assert.True(fact.IsAvailable);
        Assert.Same(value, fact.Value);
        Assert.Null(fact.UnavailableReason);
    }

    [Fact]
    public void Of_Null_ThrowsArgumentNullException()
    {
        // null! 故意违反可空注解，验证运行时检查
        Assert.Throws<ArgumentNullException>(() => Fact<SecureBootFacts>.Of(null!));
    }

    [Fact]
    public void Unavailable_Reason_IsNotAvailable()
    {
        var fact = Fact<SecureBootFacts>.Unavailable("此系统不支持");

        Assert.False(fact.IsAvailable);
        Assert.Null(fact.Value);
        Assert.Equal("此系统不支持", fact.UnavailableReason);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Unavailable_EmptyReason_ThrowsArgumentException(string reason)
    {
        Assert.Throws<ArgumentException>(() => Fact<SecureBootFacts>.Unavailable(reason));
    }

    [Theory]
    [InlineData("Core", true)]
    [InlineData("CoreSingleLanguage", true)]
    [InlineData("CoreCountrySpecific", true)]
    [InlineData("Professional", false)]
    [InlineData("Enterprise", false)]
    public void OsFacts_EditionId_DerivesIsHomeEdition(string editionId, bool expected)
    {
        var os = new OsFacts { EditionId = editionId, BuildNumber = 19045 };

        Assert.Equal(expected, os.IsHomeEdition);
    }

    [Theory]
    [InlineData(19045, false)]
    [InlineData(21999, false)]
    [InlineData(22000, true)]
    [InlineData(26100, true)]
    public void OsFacts_BuildNumber_DerivesIsWindows11(int build, bool expected)
    {
        var os = new OsFacts { EditionId = "Professional", BuildNumber = build };

        Assert.Equal(expected, os.IsWindows11);
    }
}
