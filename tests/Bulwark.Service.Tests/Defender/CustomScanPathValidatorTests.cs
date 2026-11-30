using Bulwark.Contracts;
using Bulwark.Platform.Windows.FileSystem;
using Bulwark.Service.Defender;

using NSubstitute;

using StreamJsonRpc;

namespace Bulwark.Service.Tests.Defender;

public sealed class CustomScanPathValidatorTests
{
    private readonly ILocalDirectoryInspector _inspector = Substitute.For<ILocalDirectoryInspector>();

    public CustomScanPathValidatorTests()
    {
        _inspector.Inspect(Arg.Any<string>()).Returns(LocalDirectoryStatus.Local);
    }

    public static TheoryData<string> BadFormats => new()
    {
        @"\\server\share\folder",                      // UNC
        @"\\?\C:\Windows",                             // 扩展长度路径
        @"\\.\C:\Windows",                             // 设备路径
        @"\??\C:\Windows",                             // 对象命名空间：GetFullPath 原样保留，且不以 \\ 开头
        @"\??\UNC\server\share",
        @"\\?\UNC\server\share",
        "Windows",                                     // 相对路径
        @"C:Windows",                                  // 盘符相对路径
        @"\Windows",                                   // 当前盘根目录相对路径
        "C:/Windows",                                  // 需要规范化
        @"C:\Windows\..\Users",
        @"C:\Windows\.\System32",
        @"C:\Windows\\System32",
        @"C:\Windows.",
        "C:\\Windows\n",
        @"C:\Win*",                                    // Defender 会当作通配符
        @"C:\Windows?",
        @"C:\Data:stream",                             // 备用数据流
        @"1:\Windows",
        @"中:\Windows",
        "",
        @"C:\" + new string('a', CustomScanRequest.MaxPathLength),   // 超长
    };

    [Theory]
    [MemberData(nameof(BadFormats))]
    public void Validate_BadFormat_ThrowsInvalidArgumentWithoutInspecting(string path)
    {
        var ex = Assert.Throws<LocalRpcException>(() => CustomScanPathValidator.Validate(path, _inspector));

        Assert.Equal(RpcErrorCodes.InvalidArgument, ex.ErrorCode);
        Assert.Empty(_inspector.ReceivedCalls());
    }

    [Fact]
    public void Validate_Null_ThrowsInvalidArgument()
    {
        var ex = Assert.Throws<LocalRpcException>(() => CustomScanPathValidator.Validate(null, _inspector));

        Assert.Equal(RpcErrorCodes.InvalidArgument, ex.ErrorCode);
    }

    [Theory]
    [InlineData(LocalDirectoryStatus.NotFound)]
    [InlineData(LocalDirectoryStatus.NotDirectory)]
    [InlineData(LocalDirectoryStatus.ReparsePoint)]
    [InlineData(LocalDirectoryStatus.NetworkLocation)]
    [InlineData(LocalDirectoryStatus.Redirected)]
    [InlineData(LocalDirectoryStatus.Unsupported)]
    public void Validate_NotALocalDirectoryInServiceView_ThrowsInvalidArgument(LocalDirectoryStatus status)
    {
        _inspector.Inspect(@"D:\Data").Returns(status);

        var ex = Assert.Throws<LocalRpcException>(() => CustomScanPathValidator.Validate(@"D:\Data", _inspector));

        Assert.Equal(RpcErrorCodes.InvalidArgument, ex.ErrorCode);
    }

    [Theory]
    [InlineData(@"D:\Data")]
    [InlineData(@"C:\")]
    [InlineData(@"c:\Users\Public")]
    [InlineData(@"C:\带 空格\中文")]
    public void Validate_LocalDirectory_ReturnsPathUnchanged(string path)
    {
        Assert.Equal(path, CustomScanPathValidator.Validate(path, _inspector));
        _inspector.Received(1).Inspect(path);
    }

    [Fact]
    public void Validate_DirectoryDoesNotExist_ThrowsInvalidArgument()
    {
        var missing = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "bulwark-missing-" + Guid.NewGuid().ToString("N"));

        var ex = Assert.Throws<LocalRpcException>(() => CustomScanPathValidator.Validate(missing, new LocalDirectoryInspector()));

        Assert.Equal(RpcErrorCodes.InvalidArgument, ex.ErrorCode);
    }
}
