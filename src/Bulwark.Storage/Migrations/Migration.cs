using System.Security.Cryptography;
using System.Text;

namespace Bulwark.Storage.Migrations;

public sealed record Migration(int Version, string Name, string Sql)
{
    /// <summary>脚本的 SHA-256（小写十六进制）。先把换行统一为 \n，避免 Git 换行转换导致不同电脑结果不同。</summary>
    public string Checksum => ComputeChecksum(Sql);

    public static string ComputeChecksum(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var bytes = Encoding.UTF8.GetBytes(sql.Replace("\r\n", "\n", StringComparison.Ordinal));
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }
}
