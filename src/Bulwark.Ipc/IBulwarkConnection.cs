using Bulwark.Contracts;

namespace Bulwark.Ipc;

public interface IBulwarkConnection : IAsyncDisposable
{
    IUserApi User { get; }

    /// <summary>Channel 为 User 时访问会抛 <see cref="InvalidOperationException"/>。</summary>
    IAdminApi Admin { get; }

    /// <summary>连接断开时完成。</summary>
    Task Completion { get; }
}
