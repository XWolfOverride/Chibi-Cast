using System.Security.Cryptography;

namespace ChibiCast.Server;

/// <summary>
/// Los ficheros del cliente web y su versión: un resumen de sus nombres y contenido. Los clientes abiertos la comparan
/// con la que tenían al cargar (<c>/api/status</c>) para saber que hay una aplicación nueva y recargarse solos.
/// </summary>
public sealed class WebAssets
{
    public string Directory { get; }
    public string Version { get; }

    public WebAssets(string directory)
    {
        Directory = directory;
        Version = Compute(directory);
    }

    private static string Compute(string directory)
    {
        if (!System.IO.Directory.Exists(directory)) return "none";
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        foreach (var file in System.IO.Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                     .OrderBy(f => f, StringComparer.Ordinal))
        {
            hash.AppendData(System.Text.Encoding.UTF8.GetBytes(Path.GetRelativePath(directory, file).Replace('\\', '/') + "\0"));
            hash.AppendData(System.IO.File.ReadAllBytes(file));
        }
        return Convert.ToHexString(hash.GetHashAndReset())[..12].ToLowerInvariant();
    }
}
