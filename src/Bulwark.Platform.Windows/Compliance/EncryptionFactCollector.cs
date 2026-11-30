using System.Management;

using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Platform.Windows.Compliance;

/// <summary>WMI root\CIMV2\Security\MicrosoftVolumeEncryption：系统盘的 Win32_EncryptableVolume.ProtectionStatus。</summary>
internal sealed class EncryptionFactCollector : IFactCollector<EncryptionFacts>
{
    private const string Scope = @"root\CIMV2\Security\MicrosoftVolumeEncryption";

    public string FailureReason => "无法读取加密状态";

    public Task<Fact<EncryptionFacts>> CollectAsync(CancellationToken cancellationToken)
    {
        var drive = SystemDriveLetter();
        IReadOnlyList<IReadOnlyDictionary<string, object?>> rows;
        try
        {
            // drive 已校验为“字母 + 冒号”，不含引号
            rows = WmiReader.Query(
                Scope,
                $"SELECT DriveLetter, ProtectionStatus FROM Win32_EncryptableVolume WHERE DriveLetter = '{drive}'",
                cancellationToken);
        }
        catch (ManagementException ex) when (WmiReader.IsMissing(ex))
        {
            return Task.FromResult(Fact<EncryptionFacts>.Unavailable("此系统不支持 BitLocker / 设备加密"));
        }
        catch (ManagementException ex) when (WmiReader.IsAccessDenied(ex))
        {
            return Task.FromResult(Fact<EncryptionFacts>.Unavailable("读取加密状态需要管理员权限"));
        }
        catch (UnauthorizedAccessException)
        {
            return Task.FromResult(Fact<EncryptionFacts>.Unavailable("读取加密状态需要管理员权限"));
        }

        if (rows.Count == 0)
        {
            return Task.FromResult(Fact<EncryptionFacts>.Unavailable("找不到系统盘的加密信息"));
        }

        var protection = WmiValues.Int(rows[0], "ProtectionStatus") switch
        {
            1 => EncryptionProtection.On,
            0 => EncryptionProtection.Off,
            _ => EncryptionProtection.Unknown,
        };
        return Task.FromResult(Fact<EncryptionFacts>.Of(new EncryptionFacts { SystemDriveProtection = protection }));
    }

    internal static string SystemDriveLetter()
    {
        var root = Path.GetPathRoot(Environment.SystemDirectory) ?? string.Empty;
        var drive = root.TrimEnd(Path.DirectorySeparatorChar);
        if (drive.Length != 2 || !char.IsAsciiLetter(drive[0]) || drive[1] != ':')
        {
            throw new InvalidDataException("The system drive is not a lettered volume.");
        }

        return drive;
    }
}
