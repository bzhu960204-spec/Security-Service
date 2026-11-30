using System.Security.Cryptography.X509Certificates;

using Bulwark.Platform.Windows.Signing;
using Bulwark.Testing;

namespace Bulwark.Platform.Windows.Tests.Signing;

/// <summary>核对 T1.7 卡片给出的微软根证书指纹（只读打开 LocalMachine\Root）。</summary>
public sealed class MicrosoftRootsTests
{
    private const string Root2011 = "8F43288AD272F3103B6FB1428485EA3014C0BCFE";
    private const string Root2010 = "3B1EFD3A66EA28B16697394703A72CA340A05BD5";

    [Fact]
    [Trait(TestCategories.Key, TestCategories.Integration)]
    public void MicrosoftRoots_InLocalMachineRootStore_AreMicrosoftCertificates()
    {
        using var store = new X509Store(StoreName.Root, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        var certificates = store.Certificates;
        try
        {
            Assert.Equal(4, FileSignatureInspector.MicrosoftRoots.Count);
            Assert.Contains(Root2011, FileSignatureInspector.MicrosoftRoots);
            Assert.Contains(Root2010, FileSignatureInspector.MicrosoftRoots);
            foreach (var thumbprint in FileSignatureInspector.MicrosoftRoots)
            {
                var found = certificates.Find(X509FindType.FindByThumbprint, thumbprint, validOnly: false);
                if (thumbprint is Root2011 or Root2010)
                {
                    Assert.True(found.Count == 1, $"{thumbprint} is missing from LocalMachine\\Root");
                }

                foreach (var certificate in found)
                {
                    Assert.Contains("Microsoft", certificate.Subject, StringComparison.Ordinal);
                }
            }
        }
        finally
        {
            foreach (var certificate in certificates)
            {
                certificate.Dispose();
            }
        }
    }
}
