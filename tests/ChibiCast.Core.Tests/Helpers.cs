namespace ChibiCast;

/// <summary>Identificadores predecibles para las pruebas.</summary>
public sealed class Counter
{
    private int n;
    public string Next() => $"{Interlocked.Increment(ref n):x16}";
}

internal static class T
{
    public static readonly DateTime Now = new(2026, 12, 27, 10, 0, 0, DateTimeKind.Utc);

    // Un contador común a toda la ejecución: dos escaneos de una misma prueba no repiten identificadores.
    private static readonly Counter Shared = new();

    public static ScanOptions Options(
        Counter? counter = null, IFileHasher? hasher = null, TimeSpan? retention = null, ITagStore? tags = null) =>
        new()
        {
            Tags = tags ?? new NoTags(),
            NewId = (counter ?? Shared).Next,
            Hasher = hasher ?? new FileHasher(),
            MissingRetention = retention ?? TimeSpan.FromDays(30),
        };

    public static Library Lib(TempDir t, string sub, LibraryKind kind, string? id = null) =>
        new(id ?? sub, id ?? sub, kind, System.IO.Path.Combine(t.Path, sub));

    public static CatalogData Scan(
        TempDir t, Library[] libs, CatalogData? previous = null, ScanOptions? options = null, DateTime? now = null)
    {
        var r = LibraryScanner.Scan(libs, previous, now ?? Now, options ?? Options());
        Assert.Empty(r.Problems);
        return r.Data;
    }

    public static void Move(TempDir t, string from, string to)
    {
        var src = System.IO.Path.Combine(t.Path, from);
        var dst = System.IO.Path.Combine(t.Path, to);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(dst)!);
        File.Move(src, dst);
    }

    public static void Delete(TempDir t, string rel) => File.Delete(System.IO.Path.Combine(t.Path, rel));
}

/// <summary>Sin etiquetas: obliga a deducir los datos de la ruta.</summary>
public sealed class NoTags : ITagStore
{
    public TrackTags? Read(string path) => null;
    public bool Write(string path, TrackTags tags) => false;
}

/// <summary>
/// Etiquetas de mentira que viajan con el contenido del fichero (como las reales): se buscan por el texto del fichero,
/// así que mover o renombrar un fichero no las pierde.
/// </summary>
public sealed class FakeTags : ITagStore
{
    public Dictionary<string, TrackTags> ByContent { get; } = [];

    public TrackTags? Read(string path) => ByContent.GetValueOrDefault(File.ReadAllText(path));

    public bool Write(string path, TrackTags tags)
    {
        var key = File.ReadAllText(path);
        var old = ByContent.GetValueOrDefault(key) ?? new TrackTags();
        ByContent[key] = new TrackTags(
            tags.Title ?? old.Title, tags.Artist ?? old.Artist, tags.AlbumArtist ?? old.AlbumArtist,
            tags.Album ?? old.Album, tags.Year ?? old.Year, tags.Genre ?? old.Genre,
            tags.Disc ?? old.Disc, tags.Number ?? old.Number);
        return true;
    }
}
