using System.ComponentModel;
using System.Runtime.InteropServices;

using Microsoft.Win32.SafeHandles;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;

namespace Bulwark.Platform.Windows.Security;

/// <summary>在当前进程令牌中临时启用一个特权，释放时恢复原状态。令牌中没有该特权时什么也不做。</summary>
internal sealed class TokenPrivilegeScope : IDisposable
{
    private const int ErrorNotAllAssigned = 1300;

    private readonly SafeFileHandle? _token;
    private readonly LUID _luid;

    private TokenPrivilegeScope(SafeFileHandle? token, LUID luid)
    {
        _token = token;
        _luid = luid;
    }

    public static unsafe TokenPrivilegeScope Enable(string privilegeName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(privilegeName);

        if (!PInvoke.OpenProcessToken(
            PInvoke.GetCurrentProcess_SafeHandle(),
            TOKEN_ACCESS_MASK.TOKEN_ADJUST_PRIVILEGES | TOKEN_ACCESS_MASK.TOKEN_QUERY,
            out var token))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "OpenProcessToken failed");
        }

        try
        {
            if (!PInvoke.LookupPrivilegeValue(null, privilegeName, out var luid))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "LookupPrivilegeValue failed");
            }

            Span<byte> previous = stackalloc byte[sizeof(TOKEN_PRIVILEGES)];
            var assigned = Adjust(token, luid, enable: true, previous);

            // PreviousState 只包含被本次调用改变的特权：计数为 0 表示原本就已启用，不需要恢复
            if (!assigned || MemoryMarshal.Read<TOKEN_PRIVILEGES>(previous).PrivilegeCount == 0)
            {
                token.Dispose();
                return new TokenPrivilegeScope(null, luid);
            }

            return new TokenPrivilegeScope(token, luid);
        }
        catch
        {
            token.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (_token is null)
        {
            return;
        }

        try
        {
            Adjust(_token, _luid, enable: false, []);
        }
        catch (Win32Exception)
        {
            // 尽力恢复：特权只在本进程令牌中启用，恢复失败不影响其他进程
        }
        finally
        {
            _token.Dispose();
        }
    }

    // 返回 false 表示令牌中没有该特权（ERROR_NOT_ALL_ASSIGNED）
    private static unsafe bool Adjust(SafeFileHandle token, LUID luid, bool enable, Span<byte> previous)
    {
        var privileges = new TOKEN_PRIVILEGES { PrivilegeCount = 1 };
        privileges.Privileges[0] = new LUID_AND_ATTRIBUTES
        {
            Luid = luid,
            Attributes = enable ? TOKEN_PRIVILEGES_ATTRIBUTES.SE_PRIVILEGE_ENABLED : 0,
        };

        if (!PInvoke.AdjustTokenPrivileges(token, false, &privileges, previous, out _))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "AdjustTokenPrivileges failed");
        }

        // 函数成功时也可能没有分配特权，必须再检查最后错误
        return Marshal.GetLastPInvokeError() != ErrorNotAllAssigned;
    }
}
