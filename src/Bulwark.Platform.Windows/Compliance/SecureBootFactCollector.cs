using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Platform.Windows.Compliance;

/// <summary>HKLM\SYSTEM\CurrentControlSet\Control\SecureBoot\State UEFISecureBootEnabled；键不存在表示传统 BIOS 启动。</summary>
internal sealed class SecureBootFactCollector : IFactCollector<SecureBootFacts>
{
    private const string KeyPath = @"SYSTEM\CurrentControlSet\Control\SecureBoot\State";

    public string FailureReason => "无法读取安全启动状态";

    public Task<Fact<SecureBootFacts>> CollectAsync(CancellationToken cancellationToken)
    {
        var value = LocalMachineRegistry.GetDword(KeyPath, "UEFISecureBootEnabled");
        return Task.FromResult(Fact<SecureBootFacts>.Of(new SecureBootFacts { UefiSecureBootEnabled = value is { } v ? v != 0 : null }));
    }
}
