using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

using Bulwark.Core.Autostart;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security.Cryptography;
using Windows.Win32.Security.Cryptography.Catalog;
using Windows.Win32.Security.WinTrust;

namespace Bulwark.Platform.Windows.Signing;

/// <summary>
/// 文件签名检查（ADR-0011 §3.3）：先查嵌入签名，没有时查系统目录签名。不在线检查吊销，不联网。
/// 结果按（完整路径、长度、最后写入时间）缓存，最多 4,096 项，超出时清空。线程安全。
/// </summary>
public sealed class FileSignatureInspector : IFileSignatureInspector
{
    internal const int MaxCacheEntries = 4096;

    /// <summary>微软根证书的 SHA-1 指纹（T1.7 卡片给出，由 Integration 测试在本机证书存储中核对）。</summary>
    internal static readonly IReadOnlySet<string> MicrosoftRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "8F43288AD272F3103B6FB1428485EA3014C0BCFE", // Microsoft Root Certificate Authority 2011
        "3B1EFD3A66EA28B16697394703A72CA340A05BD5", // Microsoft Root Certificate Authority 2010
        "CDD4EEAE6000AC7F40C3802C171E30148030C072", // Microsoft Root Certificate Authority
        "A43489159A520F0D93D032CCAF37E7FE20A8B419", // Microsoft Root Authority
    };

    internal static readonly IReadOnlySet<string> MicrosoftPublishers = new HashSet<string>(StringComparer.Ordinal)
    {
        "Microsoft Windows",
        "Microsoft Windows Publisher",
        "Microsoft Corporation",
    };

    // INVALID_HANDLE_VALUE：没有交互用户，信任提供程序不显示任何界面
    private static readonly HWND NoInteractiveUser = (HWND)(nint)(-1);

    private static readonly SignatureInfo FileNotFound = new(SignatureStatus.FileNotFound, null, false);
    private static readonly SignatureInfo Unsigned = new(SignatureStatus.Unsigned, null, false);
    private static readonly SignatureInfo Invalid = new(SignatureStatus.Invalid, null, false);
    private static readonly SignatureInfo Unknown = new(SignatureStatus.Unknown, null, false);

    private readonly Dictionary<CacheKey, SignatureInfo> _cache = [];
    private readonly Lock _sync = new();

    public SignatureInfo Inspect(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        string fullPath;
        FileInfo file;
        try
        {
            fullPath = Path.GetFullPath(path);
            file = new FileInfo(fullPath);
            if (!file.Exists)
            {
                return FileNotFound;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            return Unknown;
        }

        var key = new CacheKey(fullPath.ToUpperInvariant(), file.Length, file.LastWriteTimeUtc);
        lock (_sync)
        {
            if (_cache.TryGetValue(key, out var cached))
            {
                return cached;
            }
        }

        SignatureInfo result;
        try
        {
            result = Verify(fullPath);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return FileNotFound;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            // 检测出错：不缓存，下次重试（ADR-0006 §1：检测出错不拦截）
            return Unknown;
        }

        lock (_sync)
        {
            if (_cache.Count >= MaxCacheEntries)
            {
                _cache.Clear();
            }

            _cache[key] = result;
        }

        return result;
    }

    /// <summary>只比较名称不够（任何人都可以申请名称相似的证书）：根证书指纹也必须属于微软（ADR-0011 §3.3）。</summary>
    internal static bool IsMicrosoftSigner(string? publisher, string? rootThumbprint) =>
        publisher is not null
        && rootThumbprint is not null
        && MicrosoftPublishers.Contains(publisher)
        && MicrosoftRoots.Contains(rootThumbprint);

    private static unsafe SignatureInfo Verify(string path)
    {
        int result;
        Signer? signer;
        fixed (char* pPath = path)
        {
            var fileInfo = new WINTRUST_FILE_INFO
            {
                cbStruct = (uint)sizeof(WINTRUST_FILE_INFO),
                pcwszFilePath = pPath,
            };
            var data = NewTrustData(WINTRUST_DATA_UNION_CHOICE.WTD_CHOICE_FILE);
            data.pFile = &fileInfo;
            result = VerifyTrust(&data, out signer);
        }

        if (result == 0)
        {
            return ToSigned(signer);
        }

        // 没有嵌入签名（包括无法识别格式的文件）→ 查目录签名
        if (result == HRESULT.TRUST_E_NOSIGNATURE.Value
            || result == HRESULT.TRUST_E_SUBJECT_FORM_UNKNOWN.Value
            || result == HRESULT.TRUST_E_PROVIDER_UNKNOWN.Value)
        {
            return VerifyCatalog(path);
        }

        return Invalid;
    }

    private static unsafe SignatureInfo VerifyCatalog(string path)
    {
        // CryptCATAdmin*2 需要 Windows 8 以上；壁垒只支持 Windows 10 / 11，这里只是满足平台分析器
        if (!OperatingSystem.IsWindowsVersionAtLeast(8))
        {
            return Unknown;
        }

        if (!PInvoke.CryptCATAdminAcquireContext2(out var catAdmin, null, PInvoke.BCRYPT_SHA256_ALGORITHM, null))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "CryptCATAdminAcquireContext2 failed");
        }

        try
        {
            byte[] hash;
            using (var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                Span<byte> buffer = stackalloc byte[64];
                var size = (uint)buffer.Length;
                if (!PInvoke.CryptCATAdminCalcHashFromFileHandle2(catAdmin, handle, ref size, buffer))
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError(), "CryptCATAdminCalcHashFromFileHandle2 failed");
                }

                hash = buffer[..(int)size].ToArray();
            }

            var catInfo = PInvoke.CryptCATAdminEnumCatalogFromHash(catAdmin, hash);
            if (catInfo == 0)
            {
                return Unsigned;
            }

            try
            {
                return VerifyCatalogMember(path, catAdmin, catInfo, hash);
            }
            finally
            {
                PInvoke.CryptCATAdminReleaseCatalogContext(catAdmin, catInfo, 0);
            }
        }
        finally
        {
            PInvoke.CryptCATAdminReleaseContext(catAdmin, 0);
        }
    }

    private static unsafe SignatureInfo VerifyCatalogMember(string path, nint catAdmin, nint catInfo, byte[] hash)
    {
        var catalog = new CATALOG_INFO { cbStruct = (uint)sizeof(CATALOG_INFO) };
        if (!PInvoke.CryptCATCatalogInfoFromContext(catInfo, ref catalog, 0))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "CryptCATCatalogInfoFromContext failed");
        }

        var memberTag = Convert.ToHexString(hash);
        int result;
        Signer? signer;
        fixed (char* pPath = path)
        fixed (char* pTag = memberTag)
        fixed (byte* pHash = hash)
        {
            var catalogInfo = new WINTRUST_CATALOG_INFO
            {
                cbStruct = (uint)sizeof(WINTRUST_CATALOG_INFO),
                // catalog 是本方法的局部变量（在栈上），取地址不需要固定
                pcwszCatalogFilePath = (char*)&catalog.wszCatalogFile,
                pcwszMemberTag = pTag,
                pcwszMemberFilePath = pPath,
                pbCalculatedFileHash = pHash,
                cbCalculatedFileHash = (uint)hash.Length,
                hCatAdmin = catAdmin,
            };
            var data = NewTrustData(WINTRUST_DATA_UNION_CHOICE.WTD_CHOICE_CATALOG);
            data.pCatalog = &catalogInfo;
            result = VerifyTrust(&data, out signer);
        }

        return result == 0 ? ToSigned(signer) : Invalid;
    }

    private static unsafe WINTRUST_DATA NewTrustData(WINTRUST_DATA_UNION_CHOICE choice) => new()
    {
        cbStruct = (uint)sizeof(WINTRUST_DATA),
        dwUIChoice = WINTRUST_DATA_UICHOICE.WTD_UI_NONE,
        fdwRevocationChecks = WINTRUST_DATA_REVOCATION_CHECKS.WTD_REVOKE_NONE,
        dwUnionChoice = choice,
        dwStateAction = WINTRUST_DATA_STATE_ACTION.WTD_STATEACTION_VERIFY,
        dwProvFlags = WINTRUST_DATA_PROVIDER_FLAGS.WTD_CACHE_ONLY_URL_RETRIEVAL,
    };

    // 验证后读取签名者；最后一定以 WTD_STATEACTION_CLOSE 释放状态
    private static unsafe int VerifyTrust(WINTRUST_DATA* data, out Signer? signer)
    {
        signer = null;
        var action = PInvoke.WINTRUST_ACTION_GENERIC_VERIFY_V2;
        var result = PInvoke.WinVerifyTrust(NoInteractiveUser, ref action, data);
        try
        {
            if (result == 0)
            {
                signer = ReadSigner(data->hWVTStateData);
            }
        }
        finally
        {
            data->dwStateAction = WINTRUST_DATA_STATE_ACTION.WTD_STATEACTION_CLOSE;
            _ = PInvoke.WinVerifyTrust(NoInteractiveUser, ref action, data);
        }

        return result;
    }

    private static unsafe Signer? ReadSigner(HANDLE stateData)
    {
        var provider = PInvoke.WTHelperProvDataFromStateData(stateData);
        if (provider is null)
        {
            return null;
        }

        // CRYPT_PROVIDER_DATA 与 CRYPT_PROVIDER_DATA_unmanaged 是 CsWin32 为同一个原生结构生成的两个视图，布局完全相同
        var signerData = PInvoke.WTHelperGetProvSignerFromChain(ref *(CRYPT_PROVIDER_DATA*)provider, 0, false, 0);
        if (signerData is null || signerData->csCertChain == 0 || signerData->pasCertChain is null)
        {
            return null;
        }

        var leaf = signerData->pasCertChain[0].pCert;
        var root = signerData->pasCertChain[signerData->csCertChain - 1].pCert;
        if (leaf is null || root is null)
        {
            return null;
        }

        // X509Certificate2 复制证书上下文，不接管原句柄
        string rootThumbprint;
        using (var rootCertificate = new X509Certificate2((nint)root))
        {
            rootThumbprint = rootCertificate.Thumbprint;
        }

        return new Signer(GetSimpleDisplayName(leaf), rootThumbprint);
    }

    private static unsafe string? GetSimpleDisplayName(CERT_CONTEXT* certificate)
    {
        var length = PInvoke.CertGetNameString(certificate, PInvoke.CERT_NAME_SIMPLE_DISPLAY_TYPE, 0, null, default, 0);
        if (length <= 1)
        {
            return null;
        }

        var buffer = new char[length];
        fixed (char* pBuffer = buffer)
        {
            length = PInvoke.CertGetNameString(certificate, PInvoke.CERT_NAME_SIMPLE_DISPLAY_TYPE, 0, null, pBuffer, length);
        }

        return length <= 1 ? null : new string(buffer, 0, (int)length - 1);
    }

    private static SignatureInfo ToSigned(Signer? signer) =>
        new(SignatureStatus.Signed, signer?.Publisher, IsMicrosoftSigner(signer?.Publisher, signer?.RootThumbprint));

    private sealed record Signer(string? Publisher, string RootThumbprint);

    private readonly record struct CacheKey(string Path, long Length, DateTime LastWriteTimeUtc);
}
