using Bulwark.Cli.Admin;
using Bulwark.Contracts;
using Bulwark.Ipc;
using Bulwark.Platform.Windows.Security;

using Microsoft.Extensions.Logging.Abstractions;

using NSubstitute;

namespace Bulwark.Cli.Tests.Admin;

/// <summary>管理员命令测试共用的替身：已提权、连接工厂总是返回同一个连接。</summary>
internal sealed class AdminHarness : IDisposable
{
    public AdminHarness(bool development = true)
    {
        Elevation.IsElevated.Returns(true);
        Connection.Admin.Returns(Admin);
        Connection.User.Returns(User);
        Connections.ConnectAsync(Arg.Any<PipeChannel>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Connection);
        Context = new AdminCommandContext
        {
            Elevation = Elevation,
            Connections = Connections,
            Output = Output,
            Error = Error,
            Development = development,
            Logger = NullLogger.Instance,
        };
    }

    public IElevationInfo Elevation { get; } = Substitute.For<IElevationInfo>();

    public ICliConnectionFactory Connections { get; } = Substitute.For<ICliConnectionFactory>();

    public IBulwarkConnection Connection { get; } = Substitute.For<IBulwarkConnection>();

    public IAdminApi Admin { get; } = Substitute.For<IAdminApi>();

    public IUserApi User { get; } = Substitute.For<IUserApi>();

    public StringWriter Output { get; } = new();

    public StringWriter Error { get; } = new();

    public AdminCommandContext Context { get; }

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        Output.Dispose();
        Error.Dispose();
    }
}
