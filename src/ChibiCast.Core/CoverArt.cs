namespace ChibiCast;

/// <summary>
/// Carátula de un álbum: una imagen suelta en la carpeta de la pista (<c>cover</c>, <c>folder</c>, <c>front</c>...) o,
/// si no hay, la incrustada en las etiquetas del fichero. Solo se devuelven JPEG, PNG y WebP reconocidos por su cabecera.
/// </summary>
public static class CoverArt
{
    public const int MaxBytes = 8 * 1024 * 1024;

    private static readonly string[] Names = ["cover", "folder", "front", "album", "albumart", "albumartsmall", "artwork", "carátula", "caratula"];
    private static readonly string[] Extensions = [".jpg", ".jpeg", ".png", ".webp"];

    public sealed record Found(byte[] Bytes, string ContentType);

    /// <summary>Carátula de la pista (por su carpeta o por sus etiquetas) o <c>null</c> si no tiene.</summary>
    public static Found? Find(string audioPath)
    {
        return FromFolder(audioPath) ?? Embedded(audioPath);
    }

    private static Found? FromFolder(string audioPath)
    {
        var dir = Path.GetDirectoryName(audioPath);
        if (dir is null || !Directory.Exists(dir)) return null;
        try
        {
            var files = Directory.EnumerateFiles(dir).ToList();
            foreach (var name in Names)
                foreach (var ext in Extensions)
                    if (files.FirstOrDefault(f => string.Equals(Path.GetFileName(f), name + ext, StringComparison.OrdinalIgnoreCase)) is { } hit
                        && new FileInfo(hit).Length is > 0 and <= MaxBytes
                        && Check(File.ReadAllBytes(hit)) is { } found)
                        return found;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return null;
    }

    /// <summary>La imagen incrustada en las etiquetas de este fichero (la de tipo «portada» primero), o <c>null</c>.</summary>
    public static Found? Embedded(string audioPath)
    {
        try
        {
            var track = new ATL.Track(audioPath);
            // La de tipo «portada» primero; si no hay, la primera imagen que sea válida.
            var pictures = track.EmbeddedPictures.OrderBy(p => p.PicType == ATL.PictureInfo.PIC_TYPE.Front ? 0 : 1);
            foreach (var p in pictures)
                if (p.PictureData is { Length: > 0 and <= MaxBytes } data && Check(data) is { } found) return found;
        }
        catch (Exception) { }   // formato no reconocido o fichero ilegible: sin carátula
        return null;
    }

    public static Found? Check(byte[] bytes) =>
        bytes.Length is > 0 and <= MaxBytes && ImageType(bytes) is { } type ? new Found(bytes, type) : null;

    public static string? ImageType(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "image/jpeg";
        if (b.Length >= 8 && b[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "image/png";
        if (b.Length >= 12 && b[..4].SequenceEqual("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        return null;
    }
}
