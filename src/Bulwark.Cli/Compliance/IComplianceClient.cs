using Bulwark.Contracts;

namespace Bulwark.Cli.Compliance;

/// <summary>通过用户管道读取 / 运行合规检查。连接或调用失败时抛出 BulwarkRpcException / ServerIdentityException。</summary>
internal interface IComplianceClient
{
    Task<ComplianceReportInfo?> GetReportAsync(bool development, CancellationToken cancellationToken);

    Task<ComplianceReportInfo> RunAsync(bool development, CancellationToken cancellationToken);
}
