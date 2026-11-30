namespace Bulwark.Core.Autostart;

/// <summary>检查文件的签名（ADR-0011 §3.3）。实现在 Platform.Windows；只读、不联网。</summary>
public interface IFileSignatureInspector
{
    SignatureInfo Inspect(string path);
}
