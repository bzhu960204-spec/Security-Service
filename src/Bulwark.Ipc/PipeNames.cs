using System.Globalization;

using Bulwark.Contracts;

namespace Bulwark.Ipc;

/// <summary>管道名的唯一来源（ADR-0002 §2），任何地方不得硬编码管道名。</summary>
public static class PipeNames
{
    public static string Get(PipeChannel channel, bool development, string? suffixOverride = null)
    {
        var channelName = channel switch
        {
            PipeChannel.User => "User",
            PipeChannel.Admin => "Admin",
            _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, "Unknown pipe channel"),
        };
        var version = string.Create(CultureInfo.InvariantCulture, $"v{ApiInfo.Version}");

        if (!string.IsNullOrEmpty(suffixOverride))
        {
            EnsureValidSuffix(suffixOverride);
            return $"Bulwark.Test.{suffixOverride}.{channelName}.{version}";
        }

        return development
            ? $"Bulwark.Dev.{channelName}.{version}"
            : $"Bulwark.{channelName}.{version}";
    }

    // 后缀会拼进管道路径，必须排除路径分隔符等字符
    private static void EnsureValidSuffix(string suffix)
    {
        foreach (var c in suffix)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_')
            {
                throw new ArgumentException("Pipe name suffix may only contain ASCII letters, digits, '-' and '_'.", nameof(suffix));
            }
        }
    }
}
