using System.Security.Cryptography;
using System.Text;

namespace ChibiCast.Server;

/// <summary>
/// Carátulas de álbum sacadas de la carpeta o de las etiquetas (<see cref="CoverArt"/>) y guardadas en
/// <c>&lt;datos&gt;/cache/cover</c>, también cuando no hay ninguna (para no abrir los ficheros en cada petición). El
/// nombre lleva una huella de la primera pista: si se cambia el fichero, se vuelve a buscar.
/// </summary>
public sealed class CoverCache(string dir)
{
    public sealed record Hit(string Path, string ContentType);

    private static bool ValidId(string id) => id.Length is > 0 and <= 64 && id.All(char.IsAsciiLetterOrDigit);

    /// <param name="trackPaths">Rutas de las primeras pistas del álbum; sirve la primera que tenga carátula.</param>
    public Hit? Get(string albumId, IReadOnlyList<string> trackPaths)
    {
        if (!ValidId(albumId) || trackPaths.Count == 0) return null;
        var first = new FileInfo(trackPaths[0]);
        var print = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(
            $"{string.Join('|', trackPaths)}|{first.Length}|{first.LastWriteTimeUtc.Ticks}")))[..10].ToLowerInvariant();
        var img = System.IO.Path.Combine(dir, $"{albumId}-{print}.img");
        var none = System.IO.Path.Combine(dir, $"{albumId}-{print}.none");
        if (File.Exists(none)) return null;
        if (File.Exists(img) && Read(img) is { } cached) return cached;

        foreach (var p in trackPaths)
        {
            if (CoverArt.Find(p) is not { } found) continue;
            Directory.CreateDirectory(dir);
            var tmp = img + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllBytes(tmp, found.Bytes);
            File.Move(tmp, img, overwrite: true);
            return new Hit(img, found.ContentType);
        }
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(none, []);
        return null;
    }

    private static bool ValidHash(string h) => h.Length == 40 && h.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    /// <summary>
    /// Huella de la imagen incrustada en el propio fichero de la pista (<c>null</c> si no tiene). Las imágenes se guardan
    /// una vez por contenido: las pistas de un álbum suelen llevar la misma, y así el navegador la baja una sola vez.
    /// </summary>
    public string? TrackImage(string trackId, string path)
    {
        if (!ValidId(trackId) || !File.Exists(path)) return null;
        var info = new FileInfo(path);
        var print = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes($"{path}|{info.Length}|{info.LastWriteTimeUtc.Ticks}")))[..10].ToLowerInvariant();
        var tracks = System.IO.Path.Combine(dir, "track");
        var reference = System.IO.Path.Combine(tracks, $"{trackId}-{print}.ref");
        var none = System.IO.Path.Combine(tracks, $"{trackId}-{print}.none");
        if (File.Exists(none)) return null;
        if (File.Exists(reference) && File.ReadAllText(reference).Trim() is { } known && ValidHash(known)
            && File.Exists(System.IO.Path.Combine(dir, "blob", known + ".img"))) return known;

        Directory.CreateDirectory(tracks);
        if (CoverArt.Embedded(path) is not { } found) { File.WriteAllBytes(none, []); return null; }
        var hash = Convert.ToHexString(SHA1.HashData(found.Bytes)).ToLowerInvariant();
        var blob = System.IO.Path.Combine(dir, "blob", hash + ".img");
        if (!File.Exists(blob))
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(blob)!);
            var tmp = blob + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllBytes(tmp, found.Bytes);
            File.Move(tmp, blob, overwrite: true);
        }
        File.WriteAllText(reference, hash);
        return hash;
    }

    public Hit? Blob(string hash) => ValidHash(hash) ? Read(System.IO.Path.Combine(dir, "blob", hash + ".img")) : null;

    private static Hit? Read(string path)
    {
        if (!File.Exists(path)) return null;
        var head = new byte[12];
        using var stream = File.OpenRead(path);
        var n = stream.Read(head, 0, head.Length);
        return CoverArt.ImageType(head.AsSpan(0, n)) is { } type ? new Hit(path, type) : null;
    }
}

public static class CoverApi
{
    public static void MapCovers(this RouteGroupBuilder api)
    {
        api.MapGet("/covers/{id}", async (HttpContext ctx, UserCatalog catalog, CoverCache covers, string id) =>
        {
            var s = catalog.Current;
            if (s.GetAlbum(id) is null) return Results.NotFound();
            var paths = s.TracksOf(id).Take(4).Select(t => s.ResolvePath(t.Id)).OfType<string>().Where(File.Exists).ToList();
            var hit = await Task.Run(() => covers.Get(id, paths));
            if (hit is null) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.File(hit.Path, hit.ContentType, lastModified: File.GetLastWriteTimeUtc(hit.Path), enableRangeProcessing: false);
        });

        // La imagen del ID3 de cada pista: redirige a la imagen por contenido, que el navegador guarda para siempre.
        api.MapGet("/track-covers/{id}", async (UserCatalog catalog, CoverCache covers, string id) =>
        {
            var s = catalog.Current;
            if (s.GetTrack(id) is null || s.ResolvePath(id) is not { } path) return Results.NotFound();
            var hash = await Task.Run(() => covers.TrackImage(id, path));
            return hash is null ? Results.NotFound() : Results.Redirect($"/api/cover-blobs/{hash}");
        });

        api.MapGet("/cover-blobs/{hash}", (HttpContext ctx, CoverCache covers, string hash) =>
        {
            if (covers.Blob(hash) is not { } hit) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
            return Results.File(hit.Path, hit.ContentType, enableRangeProcessing: false);
        });
    }
}
