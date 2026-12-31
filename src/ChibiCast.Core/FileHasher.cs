using System.Security.Cryptography;

namespace ChibiCast;

/// <summary>Huellas de un fichero. Es una interfaz para poder sustituirla en las pruebas.</summary>
public interface IFileHasher
{
    /// <summary>MD5 (hex) del primer MiB, o de todo el fichero si es menor.</summary>
    string Quick(string path);

    /// <summary>SHA-1 (hex) del fichero entero.</summary>
    string Sha1(string path);
}

public sealed class FileHasher : IFileHasher
{
    public const int QuickBytes = 1 << 20;

    public string Quick(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var buffer = new byte[QuickBytes];
        var total = 0;
        while (total < buffer.Length)
        {
            var n = stream.Read(buffer, total, buffer.Length - total);
            if (n == 0) break;
            total += n;
        }
        return Convert.ToHexStringLower(MD5.HashData(buffer.AsSpan(0, total)));
    }

    public string Sha1(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexStringLower(SHA1.HashData(stream));
    }
}
