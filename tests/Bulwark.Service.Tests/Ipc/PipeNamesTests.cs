using Bulwark.Ipc;

namespace Bulwark.Service.Tests.Ipc;

public sealed class PipeNamesTests
{
    [Theory]
    [InlineData(PipeChannel.User, "Bulwark.User.v1")]
    [InlineData(PipeChannel.Admin, "Bulwark.Admin.v1")]
    public void Get_Production_ReturnsProductionName(PipeChannel channel, string expected) =>
        Assert.Equal(expected, PipeNames.Get(channel, development: false));

    [Theory]
    [InlineData(PipeChannel.User, "Bulwark.Dev.User.v1")]
    [InlineData(PipeChannel.Admin, "Bulwark.Dev.Admin.v1")]
    public void Get_Development_ReturnsDevName(PipeChannel channel, string expected) =>
        Assert.Equal(expected, PipeNames.Get(channel, development: true));

    [Theory]
    [InlineData(PipeChannel.User, false, "Bulwark.Test.abc123.User.v1")]
    [InlineData(PipeChannel.Admin, false, "Bulwark.Test.abc123.Admin.v1")]
    [InlineData(PipeChannel.User, true, "Bulwark.Test.abc123.User.v1")]
    [InlineData(PipeChannel.Admin, true, "Bulwark.Test.abc123.Admin.v1")]
    public void Get_SuffixOverride_ReturnsTestName(PipeChannel channel, bool development, string expected) =>
        Assert.Equal(expected, PipeNames.Get(channel, development, "abc123"));

    [Theory]
    [InlineData(@"..\evil")]
    [InlineData("a/b")]
    [InlineData("a b")]
    public void Get_SuffixWithInvalidCharacters_Throws(string suffix) =>
        Assert.Throws<ArgumentException>(() => PipeNames.Get(PipeChannel.User, development: true, suffix));
}
