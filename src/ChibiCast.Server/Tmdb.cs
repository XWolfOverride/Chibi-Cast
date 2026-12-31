using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace ChibiCast.Server;

/// <summary>
/// Metadatos de The Movie Database (película, serie, temporada). La clave puede ser la «clave de API» (v3) o el «token
/// de acceso de lectura» (v4, empieza por <c>eyJ</c>). Los textos vienen en <c>language</c>; si la sinopsis no existe
/// en ese idioma se completa con la inglesa.
/// </summary>
public sealed class TmdbProvider : IMetadataProvider
{
    private readonly HttpClient http;
    private readonly string key;
    private readonly string language;

    public TmdbProvider(HttpClient http, string key, string language = "es-ES")
    {
        this.http = http;
        this.key = key.Trim();
        this.language = string.IsNullOrWhiteSpace(language) ? "es-ES" : language;
        http.BaseAddress ??= new Uri("https://api.themoviedb.org/3/");
    }

    public string Name => "tmdb";

    public async Task<IReadOnlyList<Candidate>> SearchMovieAsync(string title, int? year, CancellationToken ct = default)
    {
        var q = new List<(string, string)> { ("query", title), ("include_adult", "false") };
        if (year is not null) q.Add(("year", year.Value.ToString(CultureInfo.InvariantCulture)));
        return await Search("search/movie", q, "title", "original_title", "release_date", ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Candidate>> SearchShowAsync(string title, int? year, CancellationToken ct = default)
    {
        var q = new List<(string, string)> { ("query", title), ("include_adult", "false") };
        if (year is not null) q.Add(("first_air_date_year", year.Value.ToString(CultureInfo.InvariantCulture)));
        return await Search("search/tv", q, "name", "original_name", "first_air_date", ct).ConfigureAwait(false);
    }

    public async Task<WorkMeta?> GetMovieAsync(string id, CancellationToken ct = default)
    {
        using var doc = await Get($"movie/{Uri.EscapeDataString(id)}", [], language, ct).ConfigureAwait(false);
        if (doc is null) return null;
        var r = doc.RootElement;
        var overview = Str(r, "overview");
        if (string.IsNullOrWhiteSpace(overview)) overview = await EnglishOverview($"movie/{Uri.EscapeDataString(id)}", ct).ConfigureAwait(false);
        return new WorkMeta("tmdb", id, Str(r, "title") ?? "", Differs(Str(r, "original_title"), Str(r, "title")),
            Year(Str(r, "release_date")), overview, Rating(r), Genres(r), Int(r, "runtime") is > 0 and var rt ? rt : null,
            Str(r, "poster_path"), Str(r, "backdrop_path"), "high", DateTime.UtcNow);
    }

    public async Task<WorkMeta?> GetShowAsync(string id, CancellationToken ct = default)
    {
        using var doc = await Get($"tv/{Uri.EscapeDataString(id)}", [], language, ct).ConfigureAwait(false);
        if (doc is null) return null;
        var r = doc.RootElement;
        var overview = Str(r, "overview");
        if (string.IsNullOrWhiteSpace(overview)) overview = await EnglishOverview($"tv/{Uri.EscapeDataString(id)}", ct).ConfigureAwait(false);
        int? runtime = null;
        if (r.TryGetProperty("episode_run_time", out var rts) && rts.ValueKind == JsonValueKind.Array && rts.GetArrayLength() > 0
            && rts[0].ValueKind == JsonValueKind.Number) runtime = rts[0].GetInt32();
        return new WorkMeta("tmdb", id, Str(r, "name") ?? "", Differs(Str(r, "original_name"), Str(r, "name")),
            Year(Str(r, "first_air_date")), overview, Rating(r), Genres(r), runtime,
            Str(r, "poster_path"), Str(r, "backdrop_path"), "high", DateTime.UtcNow);
    }

    /// <summary>Reparto (los 30 primeros), dirección, producción y, en series, creadores. Una sola petición.</summary>
    public async Task<Credits?> GetCreditsAsync(bool show, string id, CancellationToken ct = default)
    {
        using var doc = await Get($"{(show ? "tv" : "movie")}/{Uri.EscapeDataString(id)}", [("append_to_response", "credits")], language, ct)
            .ConfigureAwait(false);
        if (doc is null) return null;
        var root = doc.RootElement;
        root.TryGetProperty("credits", out var credits);

        static IEnumerable<JsonElement> Items(JsonElement parent, string name) =>
            parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array
                ? a.EnumerateArray() : [];
        static string? Photo(JsonElement e) => Str(e, "profile_path") is { } p && ImageCache.IsValidPath(p) ? p : null;

        var cast = Items(credits, "cast").Select(c => (Name: Str(c, "name"), P: new Person(Str(c, "name") ?? "", Str(c, "character"), Photo(c))))
            .Where(x => x.Name is not null).Select(x => x.P).DistinctBy(p => p.Name).Take(30).ToList();
        var crew = Items(credits, "crew").Where(c => Str(c, "name") is not null).ToList();
        Person Crew(JsonElement c) => new(Str(c, "name")!, Str(c, "job"), Photo(c));
        var directors = crew.Where(c => Str(c, "job") == "Director").Select(Crew).DistinctBy(p => p.Name).Take(8).ToList();
        var producers = crew.Where(c => Str(c, "job") is "Producer" or "Executive Producer" or "Co-Producer")
            .OrderBy(c => Str(c, "job") == "Producer" ? 0 : Str(c, "job") == "Executive Producer" ? 1 : 2)
            .Select(Crew).DistinctBy(p => p.Name).Take(8).ToList();
        var creators = show ? Items(root, "created_by").Where(c => Str(c, "name") is not null)
            .Select(c => new Person(Str(c, "name")!, null, Photo(c))).DistinctBy(p => p.Name).Take(8).ToList() : [];
        return new Credits(cast, directors, producers, creators);
    }

    public async Task<IReadOnlyList<string>> ExternalIdsAsync(bool show, string id, CancellationToken ct = default)
    {
        using var doc = await Get($"{(show ? "tv" : "movie")}/{Uri.EscapeDataString(id)}/external_ids", [], language, ct).ConfigureAwait(false);
        if (doc is null) return [];
        var ids = new List<string>();
        if (Str(doc.RootElement, "imdb_id") is { Length: > 0 } imdb) ids.Add("imdb:" + imdb);
        if (Int(doc.RootElement, "tvdb_id") is { } tvdb and > 0) ids.Add("tvdb:" + tvdb.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return ids;
    }

    public async Task<IReadOnlyList<string>> AlternativeTitlesAsync(bool show, string id, CancellationToken ct = default)
    {
        using var doc = await Get($"{(show ? "tv" : "movie")}/{Uri.EscapeDataString(id)}/alternative_titles", [], language, ct)
            .ConfigureAwait(false);
        if (doc is null || !doc.RootElement.TryGetProperty(show ? "results" : "titles", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return [];
        return arr.EnumerateArray().Select(x => Str(x, "title")).OfType<string>().Distinct().ToList();
    }

    public async Task<IReadOnlyDictionary<int, EpisodeMeta>> GetSeasonAsync(string showId, int season, CancellationToken ct = default)
    {
        var result = new Dictionary<int, EpisodeMeta>();
        using var doc = await Get($"tv/{Uri.EscapeDataString(showId)}/season/{season}", [], language, ct).ConfigureAwait(false);
        if (doc is null || !doc.RootElement.TryGetProperty("episodes", out var eps) || eps.ValueKind != JsonValueKind.Array) return result;
        foreach (var e in eps.EnumerateArray())
        {
            if (Int(e, "episode_number") is not { } n) continue;
            DateTime? aired = DateTime.TryParse(Str(e, "air_date"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var d) ? d : null;
            result[n] = new EpisodeMeta(Str(e, "name") ?? "", Str(e, "overview") is { Length: > 0 } o ? o : null,
                Int(e, "runtime") is > 0 and var rt ? rt : null, aired);
        }
        return result;
    }

    // ---- HTTP ----

    private async Task<IReadOnlyList<Candidate>> Search(string path, List<(string, string)> query, string titleField,
        string originalField, string dateField, CancellationToken ct)
    {
        using var doc = await Get(path, query, language, ct).ConfigureAwait(false);
        var list = new List<Candidate>();
        if (doc is null || !doc.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
            return list;
        foreach (var r in results.EnumerateArray().Take(10))
        {
            var id = r.TryGetProperty("id", out var i) && i.ValueKind == JsonValueKind.Number ? i.GetInt64().ToString(CultureInfo.InvariantCulture) : null;
            if (id is null) continue;
            var animation = r.TryGetProperty("genre_ids", out var g) && g.ValueKind == JsonValueKind.Array
                && g.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.Number && x.GetInt32() == 16);
            list.Add(new Candidate(id, Str(r, titleField) ?? "", Str(r, originalField), Year(Str(r, dateField)), animation,
                Int(r, "vote_count") ?? 0, Str(r, "poster_path")));
        }
        return list;
    }

    private async Task<string?> EnglishOverview(string path, CancellationToken ct)
    {
        if (language.StartsWith("en", StringComparison.OrdinalIgnoreCase)) return null;
        using var doc = await Get(path, [], "en-US", ct).ConfigureAwait(false);
        return doc is null ? null : Str(doc.RootElement, "overview");
    }

    private async Task<JsonDocument?> Get(string path, List<(string, string)> query, string lang, CancellationToken ct)
    {
        var parts = new List<string> { "language=" + Uri.EscapeDataString(lang) };
        parts.AddRange(query.Select(p => $"{p.Item1}={Uri.EscapeDataString(p.Item2)}"));
        var bearer = key.StartsWith("eyJ", StringComparison.Ordinal);
        if (!bearer) parts.Add("api_key=" + Uri.EscapeDataString(key));
        var uri = $"{path}?{string.Join('&', parts)}";

        for (var attempt = 0; ; attempt++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, uri);
            if (bearer) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var resp = await http.SendAsync(req, ct).ConfigureAwait(false);
            if (resp.StatusCode == HttpStatusCode.NotFound) return null;
            if (resp.StatusCode == HttpStatusCode.TooManyRequests && attempt < 3)
            {
                var wait = resp.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2 * (attempt + 1));
                await Task.Delay(wait > TimeSpan.FromSeconds(30) ? TimeSpan.FromSeconds(30) : wait, ct).ConfigureAwait(false);
                continue;
            }
            resp.EnsureSuccessStatusCode();
            await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            return await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        }
    }

    // ---- JSON ----

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;

    private static int? Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;

    private static double? Rating(JsonElement e) =>
        e.TryGetProperty("vote_average", out var v) && v.ValueKind == JsonValueKind.Number && v.GetDouble() > 0
            ? Math.Round(v.GetDouble(), 1) : null;

    private static int? Year(string? date) =>
        date is { Length: >= 4 } && int.TryParse(date.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var y) && y > 1800 ? y : null;

    private static string? Differs(string? original, string? title) =>
        original is not null && !string.Equals(original, title, StringComparison.OrdinalIgnoreCase) ? original : null;

    private static IReadOnlyList<string> Genres(JsonElement e) =>
        e.TryGetProperty("genres", out var g) && g.ValueKind == JsonValueKind.Array
            ? g.EnumerateArray().Select(x => Str(x, "name")).OfType<string>().ToList() : [];
}

/// <summary>Imágenes de TMDB (carátulas y fondos) descargadas una vez a la carpeta de datos y servidas desde ahí.</summary>
public sealed class ImageCache(string dir, Func<string, CancellationToken, Task<byte[]?>>? download = null)
{
    public const string Base = "https://image.tmdb.org/t/p/";
    private static readonly HttpClient Shared = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly Func<string, CancellationToken, Task<byte[]?>> download = download ?? DefaultDownload;

    /// <summary>Solo rutas con la forma de TMDB: nada que permita salir de la carpeta ni pedir otra dirección.</summary>
    public static bool IsValidPath(string? path) =>
        path is { Length: > 3 and < 64 } && path[0] == '/' && path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
        && path.Skip(1).Take(path.Length - 5).All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    public static bool IsValidSize(string size) => size is "w185" or "w342" or "w500" or "w780" or "w1280";

    /// <summary>Ruta del fichero en caché (lo descarga si hace falta) o <c>null</c> si no existe o falla.</summary>
    public async Task<string?> GetAsync(string tmdbPath, string size, CancellationToken ct)
    {
        if (!IsValidPath(tmdbPath) || !IsValidSize(size)) return null;
        var file = Path.Combine(dir, $"{size}_{tmdbPath[1..]}");
        if (File.Exists(file)) return file;
        byte[]? bytes;
        try { bytes = await download($"{Base}{size}{tmdbPath}", ct).ConfigureAwait(false); }
        catch (HttpRequestException) { return null; }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return null; }
        if (bytes is null || bytes.Length == 0) return null;
        Directory.CreateDirectory(dir);
        var tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        await File.WriteAllBytesAsync(tmp, bytes, ct).ConfigureAwait(false);
        File.Move(tmp, file, overwrite: true);
        return file;
    }

    private static async Task<byte[]?> DefaultDownload(string url, CancellationToken ct)
    {
        using var resp = await Shared.GetAsync(url, ct).ConfigureAwait(false);
        return resp.IsSuccessStatusCode ? await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false) : null;
    }
}
