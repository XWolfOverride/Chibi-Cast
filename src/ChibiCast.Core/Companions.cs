namespace ChibiCast;

/// <summary>Tipo de fichero que acompaña a la música sin ser música.</summary>
public enum CompanionKind
{
    Cover,
    Lyrics,
    CueSheet,
    Playlist,
    Other,
}

/// <summary>
/// Un acompañante de la música: ficheros que viajan con las pistas al reorganizar. Los hay **de pista** (comparten el
/// nombre de una pista: <c>01 - Canción.lrc</c>) y **de álbum** (el resto de ficheros de la carpeta: carátulas, hojas
/// CUE, listas, notas). No están en el catálogo: se descubren al planificar.
/// </summary>
public sealed record Companion(string RelPath, CompanionKind Kind, string? OwnerRelPath);

public static class Companions
{
    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp" };

    public static CompanionKind KindOf(string fileName)
    {
        var ext = Path.GetExtension(fileName);
        if (Images.Contains(ext)) return CompanionKind.Cover;
        return ext.ToLowerInvariant() switch
        {
            ".lrc" or ".srt" => CompanionKind.Lyrics,
            ".cue" => CompanionKind.CueSheet,
            ".m3u" or ".m3u8" or ".pls" => CompanionKind.Playlist,
            _ => CompanionKind.Other,
        };
    }

    /// <summary>
    /// Acompañantes de las pistas que hay en una carpeta de la biblioteca. <paramref name="trackRelPaths"/> son las
    /// rutas relativas de las pistas de esa carpeta. Se ignoran la música, el vídeo y lo oculto.
    /// </summary>
    internal static IReadOnlyList<Companion> Find(string libraryRoot, string dirRel, IReadOnlyCollection<string> trackRelPaths)
    {
        var dir = Path.Combine(libraryRoot, dirRel.Replace('/', Path.DirectorySeparatorChar));
        if (!Directory.Exists(dir)) return [];

        var stems = trackRelPaths
            .Select(p => (Rel: p, Stem: Path.GetFileNameWithoutExtension(p)))
            .ToList();

        var result = new List<Companion>();
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        foreach (var file in Directory.EnumerateFiles(dir, "*", options).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(file);
            if (name[0] is '.' or '@' or '$') continue;
            var ext = Path.GetExtension(name);
            if (LibraryScanner.AudioExtensions.Contains(ext) || LibraryScanner.VideoExtensions.Contains(ext)) continue;

            var rel = dirRel.Length == 0 ? name : dirRel + "/" + name;
            var owner = stems
                .Where(s => name.StartsWith(s.Stem + ".", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(s => s.Stem.Length)
                .Select(s => s.Rel)
                .FirstOrDefault();
            result.Add(new Companion(rel, KindOf(name), owner));
        }
        return result;
    }
}
