namespace Bulwark.Contracts;

/// <summary>用户管道和管理员管道都暴露。只读，或只提交受限请求（ADR-0002 §3）。</summary>
public interface IUserApi
{
    Task<ServerInfo> GetServerInfoAsync(CancellationToken cancellationToken);

    Task<CallerInfo> WhoAmIAsync(CancellationToken cancellationToken);
}
