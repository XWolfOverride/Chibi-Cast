using System.Globalization;
using System.Net;
using System.Text.Json;

namespace ChibiCast.Server;

public sealed record PlexImportBody(string? Url, string? Token, bool Watched = true, bool Ratings = true, bool Playlists = true);

/// <param name="State"><c>idle</c>, <c>running</c>, <c>done</c> o <c>failed</c>.</param>
/// <param name="Error">Código: <c>connect</c>, <c>unauthorized</c>, <c>timeout</c>, <c>format</c> u <c>other</c>.</param>
public sealed record ImportJobDto(string State, string? Step, ImportReport? Report, string? Error);

/// <summary>
/// Lee de un servidor Plex (por su API HTTP, con el token de un usuario) lo visto, las notas y las playlists de ese
/// usuario. Solo lee: nunca escribe en Plex. El token va en una cabecera, no en la dirección.
/// </summary>
public sealed class PlexClient(HttpClient http)
{
    private const int PageSize = 200;

    public async Task<ImportData> ReadAsync(string baseUrl, string token, ImportOptions options, Action<string> step, CancellationToken ct)
    {
        var movies = new List<ImportMovie>();
        var episodes = new List<ImportEpisode>();
        var tracks = new List<ImportTrack>();
        var playlists = new List<ImportPlaylist>();

        step("sections");
        var sections = await All(baseUrl, token, "/library/sections", "Directory", paged: false, ct);
        foreach (var sec in sections)
        {
            var key = Str(sec, "key");
            var type = Str(sec, "type");
            var name = Str(sec, "title");
            if (key is null) continue;
            if (type == "movie" && options.Watched)
            {
                step($"movies:{name}");
                foreach (var m in await All(baseUrl, token, $"/library/sections/{key}/all?includeGuids=1", "Metadata", paged: true, ct))
                    movies.Add(new ImportMovie(Str(m, "title") ?? "", Int(m, "year"), Int(m, "viewCount") ?? 0, Date(m, "lastViewedAt"), Files(m), Ids(m)));
            }
            else if (type == "show" && options.Watched)
            {
                step($"episodes:{name}");
                // Los identificadores de la serie están en la serie, no en sus episodios: se piden aparte y se unen por clave.
                var showIds = new Dictionary<string, IReadOnlyList<string>>();
                try
                {
                    foreach (var sh in await All(baseUrl, token, $"/library/sections/{key}/all?includeGuids=1", "Metadata", paged: true, ct))
                        if (Str(sh, "ratingKey") is { } rk && Ids(sh) is { Count: > 0 } sid) showIds[rk] = sid;
                }
                catch (HttpRequestException e) when (e.StatusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)) { /* sin identificadores: se empareja por fichero y título */ }
                foreach (var e in await All(baseUrl, token, $"/library/sections/{key}/all?type=4&includeGuids=1", "Metadata", paged: true, ct))
                    episodes.Add(new ImportEpisode(Str(e, "grandparentTitle") ?? "", Int(e, "parentIndex") ?? 0, Int(e, "index") ?? 0,
                        Int(e, "viewCount") ?? 0, Date(e, "lastViewedAt"), Files(e),
                        Str(e, "grandparentRatingKey") is { } g && showIds.TryGetValue(g, out var ids) ? ids : null));
            }
            else if (type == "artist" && options.Ratings)
            {
                step($"tracks:{name}");
                foreach (var t in await All(baseUrl, token, $"/library/sections/{key}/all?type=10", "Metadata", paged: true, ct))
                    tracks.Add(Track(t, rated: true));
            }
        }

        if (options.Playlists)
        {
            step("playlists");
            foreach (var p in await All(baseUrl, token, "/playlists?playlistType=audio", "Metadata", paged: false, ct))
            {
                var key = Str(p, "ratingKey");
                if (key is null) continue;
                var items = (await All(baseUrl, token, $"/playlists/{Uri.EscapeDataString(key)}/items", "Metadata", paged: true, ct))
                    .Select(t => Track(t, rated: false)).ToList();
                var smart = Bool(p, "smart");
                var content = Str(p, "content");
                // La lista no trae las reglas de las inteligentes: solo vienen al pedir la playlist por separado.
                if (smart && string.IsNullOrEmpty(content))
                {
                    var detail = await All(baseUrl, token, $"/playlists/{Uri.EscapeDataString(key)}", "Metadata", paged: false, ct);
                    content = detail.Count > 0 ? Str(detail[0], "content") : null;
                }
                playlists.Add(new ImportPlaylist(key, Str(p, "title") ?? key, smart, content, items));
            }
        }
        return new ImportData(movies, episodes, tracks, playlists);
    }

    private async Task<List<JsonElement>> All(string baseUrl, string token, string path, string property, bool paged, CancellationToken ct)
    {
        var result = new List<JsonElement>();
        for (var start = 0; ; start += PageSize)
        {
            var url = baseUrl.TrimEnd('/') + path;
            if (paged) url += (path.Contains('?') ? "&" : "?") + $"X-Plex-Container-Start={start}&X-Plex-Container-Size={PageSize}";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
            if (token.Length > 0) request.Headers.TryAddWithoutValidation("X-Plex-Token", token);   // sin token si Plex permite esa red
            request.Headers.TryAddWithoutValidation("X-Plex-Product", "Chibi Cast");
            request.Headers.TryAddWithoutValidation("X-Plex-Client-Identifier", "chibicast-import");
            using var response = await http.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();
            // Como texto y no como flujo: Plex puede devolver etiquetas antiguas con bytes que no son UTF-8 válido, y
            // el lector de JSON estricto rechazaría toda la respuesta; así solo se sustituye el carácter dañado.
            var text = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(text);
            if (!doc.RootElement.TryGetProperty("MediaContainer", out var container)) throw new JsonException("MediaContainer");
            var count = 0;
            if (container.TryGetProperty(property, out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var item in list.EnumerateArray()) { result.Add(item.Clone()); count++; }
            if (!paged || count < PageSize) return result;
            if (container.TryGetProperty("totalSize", out var total) && total.TryGetInt32(out var all) && start + PageSize >= all) return result;
        }
    }

    private static ImportTrack Track(JsonElement t, bool rated) =>
        new(Str(t, "grandparentTitle") ?? "", Str(t, "parentTitle") ?? "", Str(t, "title") ?? "", rated ? Dbl(t, "userRating") : 0, Files(t));

    /// <summary>
    /// Identificadores externos de una obra: la lista <c>Guid</c> (<c>tmdb://603</c>) y, en bibliotecas con el agente antiguo, el
    /// propio <c>guid</c> (<c>com.plexapp.agents.thetvdb://79755?lang=es</c>). Todo como <c>fuente:id</c> en minúsculas.
    /// </summary>
    internal static IReadOnlyList<string> Ids(JsonElement item)
    {
        var ids = new List<string>();
        void Add(string source, string? id) { if (!string.IsNullOrWhiteSpace(id)) ids.Add(source + ":" + id.Trim()); }
        if (item.TryGetProperty("Guid", out var guids) && guids.ValueKind == JsonValueKind.Array)
            foreach (var g in guids.EnumerateArray())
                if (Str(g, "id") is { } raw && raw.IndexOf("://", StringComparison.Ordinal) is var i and > 0)
                    Add(raw[..i].ToLowerInvariant(), raw[(i + 3)..]);
        if (Str(item, "guid") is { } legacy && legacy.StartsWith("com.plexapp.agents.", StringComparison.Ordinal) && legacy.IndexOf("://", StringComparison.Ordinal) is var j and > 0)
        {
            var source = legacy[19..j] switch { "themoviedb" => "tmdb", "thetvdb" => "tvdb", "imdb" => "imdb", _ => null };
            var id = legacy[(j + 3)..];
            var cut = id.IndexOfAny(['?', '/']);
            if (source is not null) Add(source, cut >= 0 ? id[..cut] : id);
        }
        return ids.Where(i => i.StartsWith("tmdb:", StringComparison.Ordinal) || i.StartsWith("tvdb:", StringComparison.Ordinal)
            || i.StartsWith("imdb:", StringComparison.Ordinal)).Distinct().ToList();
    }

    private static List<ImportFile> Files(JsonElement item)
    {
        var files = new List<ImportFile>();
        if (item.TryGetProperty("Media", out var media) && media.ValueKind == JsonValueKind.Array)
            foreach (var m in media.EnumerateArray())
                if (m.TryGetProperty("Part", out var parts) && parts.ValueKind == JsonValueKind.Array)
                    foreach (var part in parts.EnumerateArray())
                        if (Str(part, "file") is { Length: > 0 } file && Long(part, "size") is { } size) files.Add(new ImportFile(file, size));
        return files;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            _ => null,
        } : null;

    private static int? Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;

    private static long? Long(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : null;

    private static double Dbl(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var n) ? n : 0;

    private static DateTime? Date(JsonElement e, string name) =>
        Long(e, name) is { } s and > 0 ? DateTimeOffset.FromUnixTimeSeconds(s).UtcDateTime : null;

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.Number => v.TryGetInt32(out var n) && n != 0,
            JsonValueKind.String => v.GetString() is "1" or "true",
            _ => false,
        };
}

/// <summary>Una importación a la vez, en segundo plano (una biblioteca grande tarda más de lo que aguanta una petición).</summary>
public sealed class PlexImportService(Func<HttpClient> httpFactory, ILogger<PlexImportService> log, IMetadataProvider? provider = null)
{
    // Identificadores externos de nuestras fichas (imdb, tvdb) que TMDB conoce; se piden una vez y se recuerdan hasta reiniciar.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyList<string>> extra = new();

    private readonly object gate = new();
    private ImportJobDto state = new("idle", null, null, null);

    public ImportJobDto State { get { lock (gate) return state; } }

    private void Set(ImportJobDto next) { lock (gate) state = next; }

    /// <summary>Empieza si no hay otra en marcha. El token solo vive durante la importación: no se guarda.</summary>
    public bool Start(string url, string token, ImportOptions options, Snapshot snapshot, UserStore users, string userId, MetaView view)
    {
        lock (gate)
        {
            if (state.State == "running") return false;
            state = new ImportJobDto("running", "sections", null, null);
        }
        _ = Task.Run(async () =>
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(30));
                using var http = httpFactory();
                var data = await new PlexClient(http).ReadAsync(url, token, options, step => Set(new ImportJobDto("running", step, null, null)), cts.Token);
                var wanted = data.Movies.Any(m => m.Ids?.Any(i => !i.StartsWith("tmdb:", StringComparison.Ordinal)) == true)
                    || data.Episodes.Any(e => e.ShowIds?.Any(i => !i.StartsWith("tmdb:", StringComparison.Ordinal)) == true);
                if (wanted && provider is not null)
                {
                    Set(new ImportJobDto("running", "ids", null, null));
                    await ResolveIds(snapshot, view, cts.Token);
                }
                Set(new ImportJobDto("running", "matching", null, null));
                var groups = view.Groups(snapshot);
                var importer = new ExternalImporter(snapshot, users, userId, "plex", id => groups.Members(id),
                    m => Titles(view, m.Id, view.Title(m), m.Title), x => Titles(view, x.Id, view.Title(x), x.Title),
                    movieIds: m => IdsOf(view, m.Id, show: false), showIds: x => IdsOf(view, x.Id, show: true));
                Set(new ImportJobDto("done", null, importer.Apply(data, options), null));
            }
            catch (Exception e)
            {
                var code = e switch
                {
                    HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } => "unauthorized",
                    HttpRequestException { StatusCode: not null } => "other",
                    HttpRequestException => "connect",
                    OperationCanceledException => "timeout",
                    JsonException => "format",
                    _ => "other",
                };
                log.LogWarning("Importación de Plex fallida ({Code}): {Type}", code, e.GetType().Name);
                Set(new ImportJobDto("failed", null, null, code));
            }
        });
        return true;
    }

    private IEnumerable<string> IdsOf(MetaView view, string workId, bool show)
    {
        if (view.Store.Work(workId) is not { Source: "tmdb", SourceId.Length: > 0 } w) yield break;
        yield return "tmdb:" + w.SourceId;
        if (extra.TryGetValue(Key(show, w.SourceId), out var more)) foreach (var i in more) yield return i;
    }

    private static string Key(bool show, string id) => (show ? "tv|" : "movie|") + id;

    /// <summary>Pide a la fuente los identificadores externos de nuestras fichas que aún no se conocen (pocas a la vez).</summary>
    private async Task ResolveIds(Snapshot snapshot, MetaView view, CancellationToken ct)
    {
        var todo = snapshot.Movies.Select(m => (Show: false, W: view.Store.Work(m.Id)))
            .Concat(snapshot.Shows.Select(x => (Show: true, W: view.Store.Work(x.Id))))
            .Where(x => x.W is { Source: "tmdb", SourceId.Length: > 0 } && !extra.ContainsKey(Key(x.Show, x.W.SourceId)))
            .Select(x => (x.Show, Id: x.W!.SourceId)).Distinct().ToList();
        using var gate = new SemaphoreSlim(6);
        await Task.WhenAll(todo.Select(async x =>
        {
            await gate.WaitAsync(ct);
            try { extra[Key(x.Show, x.Id)] = await provider!.ExternalIdsAsync(x.Show, x.Id, ct); }
            catch (Exception e) when (e is HttpRequestException or JsonException) { /* esa obra se empareja solo por TMDB, fichero o título */ }
            finally { gate.Release(); }
        }));
    }

    private static IEnumerable<string> Titles(MetaView view, string id, string shown, string deduced)
    {
        yield return shown;
        yield return deduced;
        if (view.Store.Work(id)?.OriginalTitle is { Length: > 0 } original) yield return original;
    }
}

public static class ImportApi
{
    public static void MapImport(this RouteGroupBuilder api)
    {
        // Solo administradores: el servidor hace la petición a la dirección que se le da, así que no se deja a cualquiera.
        api.MapPost("/import/plex", (UserCatalog catalog, UserStore users, MetaView view, PlexImportService service, PlexImportBody body) =>
        {
            if (!catalog.IsAdmin) return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (!Uri.TryCreate(body.Url?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")
                || uri.UserInfo.Length > 0 || (body.Token?.Length ?? 0) > 200
                || !(body.Watched || body.Ratings || body.Playlists)) return Results.BadRequest();
            var options = new ImportOptions(body.Watched, body.Ratings, body.Playlists);
            return service.Start(uri.GetLeftPart(UriPartial.Path), (body.Token ?? "").Trim(), options, catalog.Current, users, catalog.UserId, view)
                ? Results.Accepted("/api/import/plex", service.State)
                : Results.StatusCode(StatusCodes.Status409Conflict);
        });

        api.MapGet("/import/plex", (UserCatalog catalog, PlexImportService service) =>
            catalog.IsAdmin ? Results.Ok(service.State) : Results.StatusCode(StatusCodes.Status403Forbidden));
    }
}
