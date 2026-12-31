using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ChibiCast;

/// <summary>Normalización de texto para ordenar y buscar sin acentos ni mayúsculas.</summary>
public static class TextFold
{
    public static string Fold(string s)
    {
        var d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var c in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }
}

public static class Ids
{
    /// <summary>Identificador nuevo y aleatorio: 16 caracteres hexadecimales.</summary>
    public static string New() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));

    /// <summary>Identificador derivado de un texto (artistas y álbumes, que se identifican por nombre).</summary>
    public static string Derive(string kind, string libraryId, string key)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{kind}\0{libraryId}\0{key}"));
        return Convert.ToHexStringLower(bytes.AsSpan(0, 8));
    }

    public static bool IsValidLibraryId(string id) =>
        id.Length is >= 1 and <= 64
        && (char.IsAsciiLetterLower(id[0]) || char.IsAsciiDigit(id[0]))
        && id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_');
}

/// <summary>Resolución aproximada de una variante de vídeo, deducida del nombre del fichero.</summary>
public static class VideoQuality
{
    /// <summary>Alto en líneas (2160, 1080, 720, 480) o 0 si el nombre no lo dice.</summary>
    public static int Height(string name)
    {
        var n = TextFold.Fold(name);
        if (Has(n, "2160p") || Has(n, "4k") || Has(n, "uhd")) return 2160;
        if (Has(n, "1080p") || Has(n, "1080i") || Has(n, "fullhd")) return 1080;
        if (Has(n, "720p")) return 720;
        if (Has(n, "576p") || Has(n, "480p")) return 480;
        return 0;
    }

    private static bool Has(string text, string token)
    {
        for (var i = text.IndexOf(token, StringComparison.Ordinal); i >= 0;
            i = text.IndexOf(token, i + 1, StringComparison.Ordinal))
        {
            var before = i == 0 || !char.IsAsciiLetterOrDigit(text[i - 1]);
            var end = i + token.Length;
            var after = end == text.Length || !char.IsAsciiLetterOrDigit(text[end]);
            if (before && after) return true;
        }
        return false;
    }
}
