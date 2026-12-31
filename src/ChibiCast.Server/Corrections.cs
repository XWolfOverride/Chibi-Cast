using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.Features;

namespace ChibiCast.Server;

/// <summary>
/// Carátulas y fondos subidos a mano (en <c>&lt;datos&gt;/manual</c>). Solo se aceptan JPEG, PNG y WebP reconocidos por
/// su cabecera y de hasta 8 MiB: nada de SVG ni de lo que el navegador pudiera interpretar como página.
/// </summary>
public sealed class ManualImages(string dir)
{
    public const long MaxBytes = 8 * 1024 * 1024;

    /// <summary>Valor de <c>PosterPath</c>/<c>BackdropPath</c> en las fichas hechas a mano que tienen esa imagen.</summary>
    public const string Marker = "manual";

    public sealed record Found(string Path, string ContentType);

    private static bool ValidId(string id) =>
        id.Length is > 0 and <= 64 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    private static bool ValidKind(string kind) => kind is "poster" or "backdrop";

    public static string? ContentType(ReadOnlySpan<byte> b) => CoverArt.ImageType(b);

    /// <summary>Guarda la imagen; <c>false</c> si no es una imagen admitida o es demasiado grande.</summary>
    public bool Save(string id, string kind, byte[] bytes)
    {
        if (!ValidId(id) || !ValidKind(kind) || bytes.Length == 0 || bytes.Length > MaxBytes || ContentType(bytes) is null) return false;
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"{id}.{kind}");
        var tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllBytes(tmp, bytes);
        File.Move(tmp, file, overwrite: true);
        return true;
    }

    public Found? Get(string id, string kind)
    {
        if (!ValidId(id) || !ValidKind(kind)) return null;
        var file = Path.Combine(dir, $"{id}.{kind}");
        if (!File.Exists(file)) return null;
        using var stream = File.OpenRead(file);
        var head = new byte[12];
        var n = stream.Read(head, 0, head.Length);
        return ContentType(head.AsSpan(0, n)) is { } type ? new Found(file, type) : null;
    }

    public void Delete(string id, string? kind = null)
    {
        if (!ValidId(id) || !Directory.Exists(dir)) return;
        foreach (var k in kind is null ? new[] { "poster", "backdrop" } : [kind])
            if (ValidKind(k)) File.Delete(Path.Combine(dir, $"{id}.{k}"));
    }
}

/// <summary>Despierta la pasada de metadatos tras una corrección, sin esperar a la siguiente.</summary>
public sealed class MetadataTrigger
{
    private readonly SemaphoreSlim signal = new(0);

    public void Signal() => signal.Release();

    /// <summary>Espera una señal o <paramref name="timeout"/>; descarta las señales acumuladas.</summary>
    public async Task WaitAsync(TimeSpan timeout, CancellationToken ct)
    {
        await signal.WaitAsync(timeout, ct).ConfigureAwait(false);
        while (signal.Wait(0)) { }
    }
}

public sealed record CandidateDto(string Id, string Title, string? OriginalTitle, int? Year, string? Poster);

/// <summary>Lo que necesita el editor de fichas: el estado actual y con qué texto buscar.</summary>
public sealed record EditorDto(string Kind, string SuggestedQuery, int? SuggestedYear, bool CanSearch, string? Source,
    string? Title, string? OriginalTitle, int? Year, string? Overview, IReadOnlyList<string> Genres, int? Runtime,
    bool HasPoster, bool HasBackdrop);

public sealed record TmdbChoice(string? SourceId);

/// <summary>Corrección de fichas: buscar otra en la fuente o escribirla a mano (con carátula y fondo).</summary>
public static partial class CorrectionApi
{
    [GeneratedRegex(@"^\d{1,10}$")]
    private static partial Regex NumericId();

    public static void MapCorrections(this RouteGroupBuilder api)
    {
        static bool Admin(HttpContext ctx) => ctx.RequestServices.GetRequiredService<AccessGate>().IsAdmin(ctx.Request);

        api.MapGet("/meta/{id}/editor", (HttpContext ctx, UserCatalog catalog, MetaView view, string id) =>
        {
            if (!Admin(ctx)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            return Editor(ctx, catalog.Current, view, id) is { } dto ? Results.Ok(dto) : Results.NotFound();
        });

        api.MapGet("/meta/{id}/search", async (HttpContext ctx, UserCatalog catalog, string id, string q, int? year, CancellationToken ct) =>
        {
            if (!Admin(ctx)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var provider = ctx.RequestServices.GetService<IMetadataProvider>();
            if (provider is null) return Results.StatusCode(StatusCodes.Status501NotImplemented);
            var s = catalog.Current;
            var isMovie = s.GetMovie(id) is not null;
            if (!isMovie && s.GetShow(id) is null) return Results.NotFound();
            q = q.Trim();
            if (q.Length is 0 or > 200) return Results.BadRequest();
            var list = isMovie ? await provider.SearchMovieAsync(q, year, ct) : await provider.SearchShowAsync(q, year, ct);
            return Results.Ok(list.Select(c => new CandidateDto(c.Id, c.Title, c.OriginalTitle, c.Year,
                ImageCache.IsValidPath(c.Poster) ? c.Poster![1..] : null)));
        });

        // Miniatura de un resultado de búsqueda (aún sin elegir): misma caché y mismas comprobaciones que las carátulas.
        api.MapGet("/tmdb-image/{file}", async (ImageCache images, string file, CancellationToken ct) =>
        {
            var path = "/" + file;
            if (!ImageCache.IsValidPath(path)) return Results.NotFound();
            var found = await images.GetAsync(path, "w185", ct);
            return found is null ? Results.NotFound()
                : Results.File(found, "image/jpeg", lastModified: File.GetLastWriteTimeUtc(found), enableRangeProcessing: false);
        });

        // Elegir la ficha de la fuente que corresponde a la obra.
        api.MapPut("/meta/{id}/tmdb", async (HttpContext ctx, UserCatalog catalog, MetadataStore store, MetaView view,
            MetadataTrigger trigger, ManualImages manual, TmdbChoice body, string id, CancellationToken ct) =>
        {
            if (!Admin(ctx)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var provider = ctx.RequestServices.GetService<IMetadataProvider>();
            if (provider is null) return Results.StatusCode(StatusCodes.Status501NotImplemented);
            var s = catalog.Current;
            var isMovie = s.GetMovie(id) is not null;
            if (!isMovie && s.GetShow(id) is null) return Results.NotFound();
            if (body.SourceId is null || !NumericId().IsMatch(body.SourceId)) return Results.BadRequest();

            var meta = isMovie ? await provider.GetMovieAsync(body.SourceId, ct) : await provider.GetShowAsync(body.SourceId, ct);
            if (meta is null) return Results.NotFound();
            store.SetWork(id, meta with { Confidence = "manual" });
            if (!isMovie) store.ForgetEpisodes(id, s.EpisodesOf(id).Select(e => e.Id));
            manual.Delete(id);
            store.Save();
            trigger.Signal();
            return Results.Ok(Editor(ctx, s, view, id));
        });

        // Ficha escrita a mano: título, descripción... y carátula y fondo arrastrados (multipart/form-data).
        api.MapPut("/meta/{id}/manual", async (HttpContext ctx, UserCatalog catalog, MetadataStore store, MetaView view,
            ManualImages manual, string id, CancellationToken ct) =>
        {
            if (!Admin(ctx)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var s = catalog.Current;
            var isMovie = s.GetMovie(id) is not null;
            if (!isMovie && s.GetShow(id) is null) return Results.NotFound();
            if (!ctx.Request.HasFormContentType) return Results.BadRequest();
            if (ctx.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
                limit.MaxRequestBodySize = 2 * ManualImages.MaxBytes + 1024 * 1024;

            var form = await ctx.Request.ReadFormAsync(ct);
            string Field(string name) => form[name].ToString().Trim();
            var title = Field("title");
            if (title.Length is 0 or > 200) return Results.BadRequest();
            var original = Field("originalTitle");
            var overview = Field("overview");
            if (original.Length > 200 || overview.Length > 5000) return Results.BadRequest();
            int? year = null, runtime = null;
            if (Field("year") is { Length: > 0 } y)
            {
                if (!int.TryParse(y, NumberStyles.None, CultureInfo.InvariantCulture, out var yy) || yy is < 1800 or > 2200) return Results.BadRequest();
                year = yy;
            }
            if (Field("runtime") is { Length: > 0 } r)
            {
                if (!int.TryParse(r, NumberStyles.None, CultureInfo.InvariantCulture, out var rr) || rr is < 1 or > 10000) return Results.BadRequest();
                runtime = rr;
            }
            var genres = Field("genres").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(g => g.Length <= 40).Distinct(StringComparer.OrdinalIgnoreCase).Take(12).ToList();

            var previous = store.Work(id);
            var wasManual = previous?.Source == "manual";
            string? Image(string kind, string? current)
            {
                if (form.Files.GetFile(kind) is { Length: > 0 } file)
                {
                    if (file.Length > ManualImages.MaxBytes) throw new BadHttpRequestException("image too large", 413);
                    using var ms = new MemoryStream();
                    file.CopyTo(ms);
                    return manual.Save(id, kind, ms.ToArray()) ? ManualImages.Marker
                        : throw new BadHttpRequestException("unsupported image", 415);
                }
                if (Field("remove" + kind) == "1") { manual.Delete(id, kind); return null; }
                return wasManual ? current : null;
            }

            string? poster, backdrop;
            try
            {
                poster = Image("poster", previous?.PosterPath);
                backdrop = Image("backdrop", previous?.BackdropPath);
            }
            catch (BadHttpRequestException e) { return Results.StatusCode(e.StatusCode); }
            if (!wasManual) { if (poster is null) manual.Delete(id, "poster"); if (backdrop is null) manual.Delete(id, "backdrop"); }

            store.SetWork(id, new WorkMeta("manual", "", title, original.Length > 0 ? original : null, year,
                overview.Length > 0 ? overview : null, null, genres, runtime, poster, backdrop, "manual", DateTime.UtcNow));
            store.Save();
            return Results.Ok(Editor(ctx, s, view, id));
        });

        // «Es correcta»: da por buena una ficha dudosa para que no se vuelva a marcar ni a tocar.
        api.MapPost("/meta/{id}/confirm", (HttpContext ctx, MetadataStore store, string id) =>
        {
            if (!Admin(ctx)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (store.Work(id) is not { } w) return Results.NotFound();
            store.SetWork(id, w with { Confidence = "manual" });
            store.Save();
            return Results.NoContent();
        });

        // Volver a la detección automática.
        api.MapDelete("/meta/{id}", (HttpContext ctx, UserCatalog catalog, MetadataStore store, MetadataTrigger trigger,
            ManualImages manual, string id) =>
        {
            if (!Admin(ctx)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var s = catalog.Current;
            var isMovie = s.GetMovie(id) is not null;
            if (!isMovie && s.GetShow(id) is null) return Results.NotFound();
            store.RemoveWork(id);
            if (!isMovie) store.ForgetEpisodes(id, s.EpisodesOf(id).Select(e => e.Id));
            manual.Delete(id);
            store.Save();
            trigger.Signal();
            return Results.NoContent();
        });
    }

    private static EditorDto? Editor(HttpContext ctx, Snapshot s, MetaView view, string id)
    {
        var movie = s.GetMovie(id);
        var show = movie is null ? s.GetShow(id) : null;
        if (movie is null && show is null) return null;
        var raw = movie?.Title ?? show!.Title;
        var year = movie?.Year ?? show?.Year;
        var w = view.Store.Work(id);
        return new EditorDto(movie is not null ? "movie" : "show", NameGuess.Clean(raw), year,
            ctx.RequestServices.GetService<IMetadataProvider>() is not null, w?.Source,
            w?.Title ?? NameGuess.Clean(raw), w?.OriginalTitle, w?.Year ?? year, w?.Overview, w?.Genres ?? [], w?.RuntimeMinutes,
            view.HasImage(w?.PosterPath), view.HasImage(w?.BackdropPath));
    }
}
