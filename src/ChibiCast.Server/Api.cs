using Microsoft.AspNetCore.StaticFiles;

namespace ChibiCast.Server;

// ---- DTOs: la forma pública de la API. Nunca llevan rutas del servidor, solo nombres de fichero. ----

public sealed record StatusDto(string Name, string Version, bool AuthRequired, bool Authorized, DateTime ScannedUtc, bool Hls,
    string AuthMode, string? User, bool Admin, string? WebVersion = null);
public sealed record HlsDto(string Url);
public sealed record LoginRequest(string? Token, string? User = null, string? Password = null);
public sealed record ScanDto(int Movies, int Shows, int Artists, IReadOnlyList<string> Problems);

/// <summary><c>Name</c> es el formato (MKV, MP4...), no el nombre del fichero: la interfaz no muestra nombres de fichero.</summary>
public sealed record VariantDto(string FileId, string Name, long Size, int Height, bool IsDefault);

/// <summary>Ficha de la obra (si se ha encontrado en la fuente de metadatos).</summary>
public sealed record MetaDto(string? OriginalTitle, string? Overview, IReadOnlyList<string> Genres, int? Runtime, double? Rating,
    bool HasPoster, bool HasBackdrop, bool Doubtful = false, CreditsDto? Credits = null);

/// <summary><c>Photo</c> es el nombre de fichero para <c>/api/people/{foto}</c>.</summary>
public sealed record PersonDto(string Name, string? Role, string? Photo);
public sealed record CreditsDto(IReadOnlyList<PersonDto> Cast, IReadOnlyList<PersonDto> Directors,
    IReadOnlyList<PersonDto> Producers, IReadOnlyList<PersonDto> Creators);

public sealed record MovieDto(string Id, string Title, int? Year, int Variants, bool HasPoster, double? Rating, bool Watched = false);
public sealed record MovieDetailDto(string Id, string Title, int? Year, IReadOnlyList<VariantDto> Variants, MetaDto? Meta, bool Watched = false);

/// <summary><c>Unwatched</c>: episodios que el usuario aún no ha visto (la marca de la esquina del cartel).</summary>
public sealed record ShowDto(string Id, string Title, int? Year, int Episodes, bool HasPoster, double? Rating, int Unwatched = 0);
/// <summary><c>Title</c> vacío = sin ficha: el cliente muestra «Episodio N».</summary>
public sealed record EpisodeDto(string Id, int Season, int Number, string Title, int Variants, bool Watched = false);
public sealed record ShowDetailDto(string Id, string Title, int? Year, IReadOnlyList<EpisodeDto> Episodes, MetaDto? Meta);
public sealed record EpisodeDetailDto(string Id, string ShowId, string ShowTitle, int Season, int Number, string Title,
    string? Overview, IReadOnlyList<VariantDto> Variants, bool Watched = false);

public sealed record ArtistDto(string Id, string Name, int Albums);
public sealed record AlbumDto(string Id, string Title, int? Year, int Tracks);
public sealed record ArtistDetailDto(string Id, string Name, IReadOnlyList<AlbumDto> Albums);
public sealed record TrackDto(string Id, int Disc, int Number, string Title, string Artist, string? Genre, int? Year, int Rating = 0);
public sealed record AlbumDetailDto(string Id, string Title, int? Year, string ArtistId, string ArtistName,
    IReadOnlyList<TrackDto> Tracks);

public static class Api
{
    private static readonly FileExtensionContentTypeProvider ContentTypes = Build();

    private static FileExtensionContentTypeProvider Build()
    {
        var p = new FileExtensionContentTypeProvider();
        p.Mappings[".mkv"] = "video/x-matroska";
        p.Mappings[".m4v"] = "video/mp4";
        p.Mappings[".flac"] = "audio/flac";
        p.Mappings[".opus"] = "audio/ogg";
        p.Mappings[".m4a"] = "audio/mp4";
        p.Mappings[".aac"] = "audio/aac";
        return p;
    }

    public static void MapApi(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/status", (CatalogEngine engine, AccessGate access, HlsManager hls, WebAssets web, HttpContext ctx) =>
            new StatusDto("Chibi Cast", typeof(Api).Assembly.GetName().Version?.ToString(3) ?? "0",
                access.Required, access.IsAuthorized(ctx.Request), engine.Current.ScannedUtc, hls.Available,
                access.Mode, access.UserName(ctx.Request), access.IsAdmin(ctx.Request), web.Version));

        api.MapPost("/login", async (LoginRequest body, AccessGate access, LocalAccounts accounts, LoginThrottle throttle, HttpContext ctx) =>
        {
            if (access.Inner is LocalAccess)
            {
                if (throttle.Blocked(body.User, out var wait))
                {
                    ctx.Response.Headers.RetryAfter = ((int)Math.Ceiling(wait.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    return Results.StatusCode(StatusCodes.Status429TooManyRequests);
                }
                if (accounts.Verify(body.User, body.Password) is not { } account) { throttle.Failed(body.User); return Results.Unauthorized(); }
                throttle.Succeeded(body.User);
                await LocalAccess.SignInAsync(ctx, account);
                return Results.NoContent();
            }
            if (access.Inner is not TokenAccess token || !token.IsValid(body.Token)) return Results.Unauthorized();
            ctx.Response.Cookies.Append(TokenAccess.CookieName, body.Token ?? "", new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Strict,
                Secure = ctx.Request.IsHttps,
                Expires = DateTimeOffset.UtcNow.AddDays(90),
            });
            return Results.NoContent();
        });


        api.MapPost("/scan", async (CatalogEngine engine, ServerConfig config, AccessGate access, HttpContext ctx, CancellationToken ct) =>
        {
            if (!access.IsAdmin(ctx.Request)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var result = await engine.RescanAsync(config.ToLibraries(), ct);
            var s = engine.Current;
            return Results.Ok(new ScanDto(s.Movies.Count, s.Shows.Count, s.Artists.Count, result.Problems));
        });

        // Búsqueda: por los títulos deducidos y también por los de la ficha (título y título original).
        api.MapGet("/search", (UserCatalog catalog, MetaView view, string? q) =>
        {
            var s = catalog.Current;
            var text = q ?? "";
            var hits = s.Search(text).Select(h => h.Kind switch
            {
                HitKind.Movie when s.GetMovie(h.Id) is { } m => h with { Title = view.Title(m), Subtitle = view.Year(m)?.ToString() },
                HitKind.Series when s.GetShow(h.Id) is { } sh => h with { Title = view.Title(sh), Subtitle = view.Year(sh)?.ToString() },
                HitKind.Episode when s.GetEpisode(h.Id) is { } e && s.GetShow(e.SeriesId) is { } sh =>
                    h with { Title = EpisodeLabel(view, e), Subtitle = view.Title(sh) },
                _ => h,
            }).ToList();

            var needle = TextFold.Fold(text.Trim());
            if (needle.Length > 0)
                foreach (var (id, meta) in view.Store.AllWorks())
                {
                    if (hits.Any(h => h.Id == id)) continue;
                    if (!TextFold.Fold(meta.Title).Contains(needle)
                        && !(meta.OriginalTitle is not null && TextFold.Fold(meta.OriginalTitle).Contains(needle))) continue;
                    if (s.GetMovie(id) is { } m) hits.Add(new SearchHit(HitKind.Movie, id, view.Title(m), view.Year(m)?.ToString()));
                    else if (s.GetShow(id) is { } sh) hits.Add(new SearchHit(HitKind.Series, id, view.Title(sh), view.Year(sh)?.ToString()));
                }
            // Las versiones de una misma película salen como una sola.
            var groups = view.Groups(s);
            return hits.Select(h => h.Kind == HitKind.Movie ? h with { Id = groups.Leader(h.Id) } : h).DistinctBy(h => (h.Kind, h.Id)).ToList();
        });

        // Carátulas y fondos de la ficha: se descargan una vez de la fuente y se sirven desde la carpeta de datos.
        api.MapGet("/images/{id}/{kind}", async (UserCatalog catalog, MetadataStore store, ImageCache images, ManualImages manual, string id, string kind, CancellationToken ct) =>
        {
            // Solo las obras de bibliotecas que el usuario puede ver.
            var visible = catalog.Current;
            if (visible.GetMovie(id) is null && visible.GetShow(id) is null) return Results.NotFound();
            var meta = store.Work(id);
            if (meta?.Source == "manual")
            {
                var mine = manual.Get(id, kind);
                return mine is null ? Results.NotFound()
                    : Results.File(mine.Path, mine.ContentType, lastModified: File.GetLastWriteTimeUtc(mine.Path), enableRangeProcessing: false);
            }
            var (path, size) = kind switch
            {
                "poster" => (meta?.PosterPath, "w342"),
                "backdrop" => (meta?.BackdropPath, "w780"),
                _ => (null, ""),
            };
            if (path is null) return Results.NotFound();
            var file = await images.GetAsync(path, size, ct);
            if (file is null) return Results.NotFound();
            return Results.File(file, "image/jpeg", lastModified: File.GetLastWriteTimeUtc(file), enableRangeProcessing: false);
        });

        // Fotos de reparto y equipo (de la fuente, guardadas una vez en la carpeta de datos). Solo nombres con la forma de la fuente.
        api.MapGet("/people/{file}", async (HttpContext ctx, ImageCache images, string file, CancellationToken ct) =>
        {
            var path = await images.GetAsync("/" + file, "w185", ct);
            if (path is null) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, max-age=604800";
            return Results.File(path, "image/jpeg", enableRangeProcessing: false);
        });

        // Películas
        // Las películas que comparten ficha (versiones de una misma película) salen unidas, con todas sus versiones.
        api.MapGet("/movies", (UserCatalog catalog, MetaView view, UserStore users, string? library) =>
        {
            var s = catalog.Scope(library);
            var groups = view.Groups(s);
            var seen = users.WatchedIds(catalog.UserId);
            return s.Movies.Where(m => groups.IsLeader(m.Id))
                .Select(m => new MovieDto(m.Id, view.Title(m), view.Year(m),
                    groups.Members(m.Id).Sum(x => s.VariantsOf(x).Count), view.HasPoster(m.Id), view.Rating(m.Id),
                    groups.Members(m.Id).Any(seen.Contains)))
                .OrderBy(m => TextFold.Fold(m.Title), StringComparer.Ordinal);
        });

        api.MapGet("/movies/{id}", (UserCatalog catalog, MetaView view, UserStore users, string id) =>
        {
            var s = catalog.Current;
            var m = s.GetMovie(id);
            if (m is null) return Results.NotFound();
            var groups = view.Groups(s);
            var leader = s.GetMovie(groups.Leader(id)) ?? m;
            var variants = groups.Members(id).SelectMany(x => Variants(s, x)).ToList();
            // Un solo «por defecto»: el de la película que representa al grupo.
            var def = s.DefaultVariant(leader.Id)?.Id;
            variants = variants.Select(v => v with { IsDefault = v.FileId == def }).ToList();
            var seen = users.WatchedIds(catalog.UserId);
            return Results.Ok(new MovieDetailDto(leader.Id, view.Title(leader), view.Year(leader), variants, view.Meta(leader.Id),
                groups.Members(id).Any(seen.Contains)));
        });

        // Series
        api.MapGet("/shows", (UserCatalog catalog, MetaView view, UserStore users, string? library) =>
        {
            var s = catalog.Scope(library);
            var seen = users.WatchedIds(catalog.UserId);
            return s.Shows.Select(x => new ShowDto(x.Id, view.Title(x), view.Year(x), s.EpisodesOf(x.Id).Count,
                    view.HasPoster(x.Id), view.Rating(x.Id), s.EpisodesOf(x.Id).Count(e => !seen.Contains(e.Id))))
                .OrderBy(x => TextFold.Fold(x.Title), StringComparer.Ordinal);
        });

        api.MapGet("/shows/{id}", (UserCatalog catalog, MetaView view, UserStore users, string id) =>
        {
            var s = catalog.Current;
            var show = s.GetShow(id);
            if (show is null) return Results.NotFound();
            var seen = users.WatchedIds(catalog.UserId);
            var episodes = s.EpisodesOf(id)
                .Select(e => new EpisodeDto(e.Id, e.Season, e.Number, view.Title(e), s.VariantsOf(e.Id).Count, seen.Contains(e.Id))).ToList();
            return Results.Ok(new ShowDetailDto(show.Id, view.Title(show), view.Year(show), episodes, view.Meta(show.Id)));
        });

        api.MapGet("/episodes/{id}", (UserCatalog catalog, MetaView view, UserStore users, string id) =>
        {
            var s = catalog.Current;
            var e = s.GetEpisode(id);
            var show = e is null ? null : s.GetShow(e.SeriesId);
            return e is null || show is null ? Results.NotFound()
                : Results.Ok(new EpisodeDetailDto(e.Id, show.Id, view.Title(show), e.Season, e.Number, view.Title(e),
                    view.Store.Episode(e.Id)?.Overview, Variants(s, e.Id), users.WatchedIds(catalog.UserId).Contains(e.Id)));
        });

        // Música
        api.MapGet("/artists", (UserCatalog catalog, string? library) =>
        {
            var s = catalog.Scope(library);
            return s.Artists.Select(a => new ArtistDto(a.Id, a.Name, s.AlbumsOf(a.Id).Count));
        });

        api.MapGet("/artists/{id}", (UserCatalog catalog, string id) =>
        {
            var s = catalog.Current;
            var a = s.GetArtist(id);
            if (a is null) return Results.NotFound();
            var albums = s.AlbumsOf(id).Select(al => new AlbumDto(al.Id, al.Title, al.Year, s.TracksOf(al.Id).Count)).ToList();
            return Results.Ok(new ArtistDetailDto(a.Id, a.Name, albums));
        });

        api.MapGet("/albums/{id}", (HttpContext ctx, UserCatalog catalog, UserStore users, AccessGate access, string id) =>
        {
            var s = catalog.Current;
            var al = s.GetAlbum(id);
            var ar = al is null ? null : s.GetArtist(al.ArtistId);
            if (al is null || ar is null) return Results.NotFound();
            var me = access.UserId(ctx.Request) ?? "local";
            var tracks = s.TracksOf(id)
                .Select(t => new TrackDto(t.Id, t.Disc, t.Number, t.Title, t.Artist, t.Genre, t.Year, users.Rating(me, t.Id))).ToList();
            return Results.Ok(new AlbumDetailDto(al.Id, al.Title, al.Year, ar.Id, ar.Name, tracks));
        });

        MapHls(api);
        api.MapCorrections();
        api.MapCovers();
        api.MapUserApi();
        api.MapLibraries();
        api.MapImport();
        api.MapAccounts();

        // Reproducción directa del fichero original, con soporte de rangos (avanzar, retroceder, reanudar).
        api.MapGet("/stream/{id}", (UserCatalog catalog, MetaView view, string id, string? variant) =>
        {
            var s = catalog.Current;
            id = view.Groups(s).Owner(s, id, variant);
            var path = s.ResolvePath(id, variant);
            if (path is null || !File.Exists(path)) return Results.NotFound();
            if (!ContentTypes.TryGetContentType(path, out var type)) type = "application/octet-stream";
            return Results.File(path, type, enableRangeProcessing: true);
        });
    }

    private static void MapHls(RouteGroupBuilder api)
    {
        // Inicia (o reutiliza) una transcodificación y devuelve la dirección de su lista. height: 0/omitido = la original.
        api.MapPost("/hls/{id}", async (UserCatalog catalog, MetaView view, HlsManager hls, string id, string? variant, int? height, CancellationToken ct) =>
        {
            if (!hls.Available) return Results.StatusCode(StatusCodes.Status501NotImplemented);
            var s = catalog.Current;
            id = view.Groups(s).Owner(s, id, variant);
            var file = s.ResolveFile(id, variant);
            var path = s.ResolvePath(id, variant);
            if (file is null || path is null || !File.Exists(path)) return Results.NotFound();
            var token = await hls.StartAsync(file.Id, path, height, ct);
            return token is null ? Results.StatusCode(StatusCodes.Status502BadGateway)
                : Results.Ok(new HlsDto($"/api/hls/{token}/index.m3u8"));
        });

        api.MapGet("/hls/{token}/{file}", (HlsManager hls, string token, string file) =>
        {
            var path = hls.Resolve(token, file);
            if (path is null) return Results.NotFound();
            var type = file.EndsWith(".m3u8", StringComparison.Ordinal) ? "application/vnd.apple.mpegurl" : "video/mp2t";
            return Results.File(path, type, enableRangeProcessing: false);
        });
    }

    private static List<VariantDto> Variants(Snapshot s, string workId)
    {
        var def = s.DefaultVariant(workId);
        return s.VariantsOf(workId)
            .Select(f => new VariantDto(f.Id, Path.GetExtension(f.RelPath).TrimStart('.').ToUpperInvariant(), f.Size,
                VideoQuality.Height(f.RelPath), f.Id == def?.Id))
            .ToList();
    }

    private static string EpisodeLabel(MetaView view, Episode e) =>
        view.Title(e) is { Length: > 0 } t ? t : e.Number > 0 ? $"{e.Season}x{e.Number:00}" : "";
}
