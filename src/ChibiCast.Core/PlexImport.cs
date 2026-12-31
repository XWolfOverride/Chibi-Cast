using System.Globalization;

namespace ChibiCast;

// Datos leídos de otro servidor multimedia (formato neutro): lo que hace falta para llevarse lo visto, las notas y las listas.

public sealed record ImportFile(string Path, long Size);

/// <param name="ViewCount">Veces vista; 0 = sin ver.</param>
/// <param name="Ids">Identificadores en fuentes externas, como <c>tmdb:603</c>, <c>tvdb:12</c> o <c>imdb:tt0133093</c> (los que dé el origen).</param>
public sealed record ImportMovie(string Title, int? Year, int ViewCount, DateTime? LastViewedUtc, IReadOnlyList<ImportFile> Files,
    IReadOnlyList<string>? Ids = null);

/// <param name="ShowIds">Identificadores externos de la <b>serie</b> a la que pertenece el episodio.</param>
public sealed record ImportEpisode(string Show, int Season, int Number, int ViewCount, DateTime? LastViewedUtc, IReadOnlyList<ImportFile> Files,
    IReadOnlyList<string>? ShowIds = null);

/// <param name="UserRating">Nota de 0 a 10 (0 = sin nota); 10 son cinco estrellas.</param>
public sealed record ImportTrack(string Artist, string Album, string Title, double UserRating, IReadOnlyList<ImportFile> Files);

/// <param name="Content">En las inteligentes, el filtro tal como lo guarda el origen.</param>
public sealed record ImportPlaylist(string Key, string Title, bool Smart, string? Content, IReadOnlyList<ImportTrack> Items);

public sealed record ImportData(IReadOnlyList<ImportMovie> Movies, IReadOnlyList<ImportEpisode> Episodes,
    IReadOnlyList<ImportTrack> Tracks, IReadOnlyList<ImportPlaylist> Playlists)
{
    public static ImportData Empty { get; } = new([], [], [], []);
}

public sealed record ImportOptions(bool Watched = true, bool Ratings = true, bool Playlists = true);

/// <param name="Total">Los que traía el origen (vistos, con nota...); <paramref name="Matched"/> los que se encontraron aquí.</param>
public sealed record ImportCounts(int Total, int Matched, int Applied);

/// <param name="Mode"><c>smart</c> (se convirtió a reglas y se comprobó), <c>fixed</c> (lista fija; también las inteligentes que no se pudieron convertir) o <c>empty</c> (no se creó).</param>
public sealed record PlaylistResult(string Name, string Mode, int Items, int Matched, bool Created);

public sealed record ImportReport(ImportCounts Movies, ImportCounts Episodes, ImportCounts Ratings,
    IReadOnlyList<PlaylistResult> Playlists, IReadOnlyList<string> Unmatched);

/// <summary>
/// Lleva a los datos de un usuario lo visto, las notas y las playlists de otro servidor multimedia. Solo añade: no quita
/// nada visto ni pisa una nota que el usuario ya tenga. Empareja por fichero (tamaño y nombre, que es lo más fiable) y, si no
/// hay fichero, por título y año (película), serie, temporada y número (episodio) o artista, álbum y título (pista).
/// </summary>
public sealed class ExternalImporter
{
    public const int MaxUnmatched = 25;

    private readonly Snapshot s;
    private readonly UserStore users;
    private readonly string userId;
    private readonly string sourceName;
    private readonly int maxUnmatched;
    private readonly Func<string, IEnumerable<string>> movieGroup;
    private readonly Func<Movie, IEnumerable<string>> movieTitles;
    private readonly Func<Series, IEnumerable<string>> showTitles;
    private readonly Func<Movie, IEnumerable<string>> movieIds;
    private readonly Func<Series, IEnumerable<string>> showIds;
    private Dictionary<string, List<Movie>>? moviesById;
    private Dictionary<string, List<Series>>? showsById;

    private readonly Dictionary<(long, string), List<MediaFile>> byFile = [];
    private Dictionary<string, List<Movie>>? moviesByTitle;
    private Dictionary<string, List<Series>>? showsByTitle;
    private Dictionary<string, List<Track>>? tracksByKey;

    /// <param name="movieGroup">Dado un identificador de película, todas las que comparten ficha con ella (versiones); por defecto, ella sola.</param>
    /// <param name="sourceName">Prefijo de las playlists importadas (<c>plex</c>).</param>
    public ExternalImporter(Snapshot snapshot, UserStore users, string userId, string sourceName = "plex",
        Func<string, IEnumerable<string>>? movieGroup = null, Func<Movie, IEnumerable<string>>? movieTitles = null,
        Func<Series, IEnumerable<string>>? showTitles = null, int maxUnmatched = MaxUnmatched,
        Func<Movie, IEnumerable<string>>? movieIds = null, Func<Series, IEnumerable<string>>? showIds = null)
    {
        this.movieIds = movieIds ?? (_ => []);
        this.showIds = showIds ?? (_ => []);
        this.maxUnmatched = maxUnmatched;
        s = snapshot;
        this.users = users;
        this.userId = userId;
        this.sourceName = sourceName;
        this.movieGroup = movieGroup ?? (id => [id]);
        this.movieTitles = movieTitles ?? (m => [m.Title]);
        this.showTitles = showTitles ?? (x => [x.Title]);
        foreach (var f in s.Data.Files.Where(f => f.IsPresent))
        {
            var key = (f.Size, FileName(f.RelPath).ToLowerInvariant());
            if (!byFile.TryGetValue(key, out var list)) byFile[key] = list = [];
            list.Add(f);
        }
    }

    private static string FileName(string path)
    {
        var i = path.LastIndexOfAny(['/', '\\']);
        return i >= 0 ? path[(i + 1)..] : path;
    }

    /// <summary>
    /// Ficheros de aquí que corresponden a los del origen: mismo tamaño y nombre. Si hay varios (la misma canción en dos
    /// carpetas), se quedan los que más carpetas comparten con la ruta de origen, contando desde el final.
    /// </summary>
    private IEnumerable<MediaFile> FilesOf(IReadOnlyList<ImportFile> files)
    {
        foreach (var f in files)
        {
            if (!byFile.TryGetValue((f.Size, FileName(f.Path).ToLowerInvariant()), out var list)) continue;
            if (list.Count == 1) { yield return list[0]; continue; }
            foreach (var c in list.GroupBy(c => SharedTail(f.Path, c.RelPath)).MaxBy(g => g.Key)!) yield return c;
        }
    }

    private static int SharedTail(string a, string b)
    {
        var x = a.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        var y = b.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        var n = 0;
        while (n < x.Length && n < y.Length && string.Equals(x[^(n + 1)], y[^(n + 1)], StringComparison.OrdinalIgnoreCase)) n++;
        return n;
    }

    // ---- Emparejado ----

    private IReadOnlyList<string> MatchMovie(ImportMovie m)
    {
        var byFiles = FilesOf(m.Files).Select(f => f.WorkId).Where(id => id is not null && s.GetMovie(id) is not null).Distinct().ToList();
        if (byFiles.Count > 0) return byFiles!;
        if (m.Ids is { Count: > 0 })
        {
            if (moviesById is null) moviesById = Index(s.Movies, movieIds);
            var byId = m.Ids.SelectMany(i => moviesById.GetValueOrDefault(i) ?? []).Select(x => x.Id).Distinct().ToList();
            if (byId.Count > 0) return byId;
        }
        if (moviesByTitle is null)
        {
            moviesByTitle = [];
            foreach (var movie in s.Movies)
                foreach (var t in movieTitles(movie).Where(t => !string.IsNullOrWhiteSpace(t)).Select(TextFold.Fold).Distinct())
                {
                    if (!moviesByTitle.TryGetValue(t, out var l)) moviesByTitle[t] = l = [];
                    l.Add(movie);
                }
        }
        return moviesByTitle.GetValueOrDefault(TextFold.Fold(m.Title))?
            .Where(x => x.Year is null || m.Year is null || x.Year == m.Year).Select(x => x.Id).Distinct().ToList() ?? [];
    }

    private IReadOnlyList<string> MatchEpisode(ImportEpisode e)
    {
        var byFiles = FilesOf(e.Files).Select(f => f.WorkId).Where(id => id is not null && s.GetEpisode(id) is not null).Distinct().ToList();
        if (byFiles.Count > 0) return byFiles!;
        if (e.Number <= 0) return [];
        if (e.ShowIds is { Count: > 0 })
        {
            if (showsById is null) showsById = Index(s.Shows, showIds);
            var byId = e.ShowIds.SelectMany(i => showsById.GetValueOrDefault(i) ?? []).DistinctBy(x => x.Id)
                .SelectMany(show => s.EpisodesOf(show.Id)).Where(x => x.Season == e.Season && x.Number == e.Number)
                .Select(x => x.Id).Distinct().ToList();
            if (byId.Count > 0) return byId;
        }
        if (showsByTitle is null)
        {
            showsByTitle = [];
            foreach (var show in s.Shows)
                foreach (var t in showTitles(show).Where(t => !string.IsNullOrWhiteSpace(t)).Select(TextFold.Fold).Distinct())
                {
                    if (!showsByTitle.TryGetValue(t, out var l)) showsByTitle[t] = l = [];
                    l.Add(show);
                }
        }
        return (showsByTitle.GetValueOrDefault(TextFold.Fold(e.Show)) ?? [])
            .SelectMany(show => s.EpisodesOf(show.Id)).Where(x => x.Season == e.Season && x.Number == e.Number)
            .Select(x => x.Id).Distinct().ToList();
    }

    private static Dictionary<string, List<T>> Index<T>(IEnumerable<T> items, Func<T, IEnumerable<string>> ids)
    {
        var map = new Dictionary<string, List<T>>();
        foreach (var item in items)
            foreach (var id in ids(item).Where(i => !string.IsNullOrWhiteSpace(i)).Distinct())
            {
                if (!map.TryGetValue(id, out var l)) map[id] = l = [];
                l.Add(item);
            }
        return map;
    }

    private string? MatchTrack(ImportTrack t)
    {
        foreach (var f in FilesOf(t.Files))
            if (s.GetTrack(f.Id) is not null) return f.Id;
        if (tracksByKey is null)
        {
            tracksByKey = [];
            foreach (var track in s.Tracks)
            {
                if (s.GetAlbum(track.AlbumId) is not { } album || s.GetArtist(album.ArtistId) is not { } artist) continue;
                var key = TrackKey(string.IsNullOrEmpty(track.Artist) ? artist.Name : track.Artist, album.Title, track.Title);
                if (!tracksByKey.TryGetValue(key, out var l)) tracksByKey[key] = l = [];
                l.Add(track);
            }
        }
        var found = tracksByKey.GetValueOrDefault(TrackKey(t.Artist, t.Album, t.Title));
        return found?.Count == 1 ? found[0].Id : null;           // si hay varias iguales no se adivina
    }

    private static string TrackKey(string artist, string album, string title) =>
        $"{TextFold.Fold(artist)}\u0001{TextFold.Fold(album)}\u0001{TextFold.Fold(title)}";

    // ---- Aplicar ----

    public ImportReport Apply(ImportData data, ImportOptions options)
    {
        var unmatched = new List<string>();
        void Miss(string what) { if (unmatched.Count < maxUnmatched) unmatched.Add(what); }

        var movies = new ImportCounts(0, 0, 0);
        var episodes = new ImportCounts(0, 0, 0);
        if (options.Watched)
        {
            var seenMovies = new Dictionary<string, DateTime?>();
            var total = 0;
            var matched = 0;
            foreach (var m in data.Movies.Where(m => m.ViewCount > 0))
            {
                total++;
                var ids = MatchMovie(m);
                if (ids.Count == 0) { Miss(m.Year is { } y ? $"{m.Title} ({y})" : m.Title); continue; }
                matched++;
                foreach (var id in ids.SelectMany(movieGroup).Distinct()) seenMovies.TryAdd(id, m.LastViewedUtc);
            }
            movies = new ImportCounts(total, matched, users.AddWatched(userId, seenMovies));

            var seenEpisodes = new Dictionary<string, DateTime?>();
            total = 0;
            matched = 0;
            foreach (var e in data.Episodes.Where(e => e.ViewCount > 0))
            {
                total++;
                var ids = MatchEpisode(e);
                if (ids.Count == 0) { Miss($"{e.Show} {e.Season}x{e.Number:00}"); continue; }
                matched++;
                foreach (var id in ids) seenEpisodes.TryAdd(id, e.LastViewedUtc);
            }
            episodes = new ImportCounts(total, matched, users.AddWatched(userId, seenEpisodes));
        }

        var ratings = new ImportCounts(0, 0, 0);
        if (options.Ratings)
        {
            var stars = new Dictionary<string, int>();
            var total = 0;
            foreach (var t in data.Tracks.Where(t => t.UserRating > 0))
            {
                total++;
                if (MatchTrack(t) is not { } id) { Miss($"{t.Artist} - {t.Title}"); continue; }
                stars[id] = Stars(t.UserRating);
            }
            ratings = new ImportCounts(total, stars.Count, users.AddRatings(userId, stars));
        }

        var playlists = new List<PlaylistResult>();
        if (options.Playlists)
            foreach (var p in data.Playlists) playlists.Add(ImportPlaylistOf(p));

        return new ImportReport(movies, episodes, ratings, playlists, unmatched);
    }

    /// <summary>De la nota de 0 a 10 a estrellas de 1 a 5 (media estrella sube).</summary>
    public static int Stars(double rating) => Math.Clamp((int)Math.Round(rating / 2, MidpointRounding.AwayFromZero), 1, 5);

    private PlaylistResult ImportPlaylistOf(ImportPlaylist p)
    {
        var ids = new List<string>();
        foreach (var item in p.Items)
            if (MatchTrack(item) is { } id) ids.Add(id);
        var name = string.IsNullOrWhiteSpace(p.Title) ? p.Key : p.Title.Trim();
        if (name.Length > UserApi_MaxName) name = name[..UserApi_MaxName];
        if (ids.Count == 0 && !p.Smart) return new PlaylistResult(name, "empty", p.Items.Count, 0, false);

        SmartRules? rules = null;
        if (p.Smart && ConvertSmart(p.Content) is { } converted && converted.Limit is null)
        {
            // Solo se queda como inteligente si, evaluada aquí, da justo lo mismo que el origen (comprobado, no supuesto).
            var ours = SmartPlaylist.Evaluate(s, converted, id => users.Rating(userId, id)).Select(t => t.Id).ToHashSet();
            if (ours.SetEquals(ids)) rules = converted;
        }
        if (rules is null && ids.Count == 0) return new PlaylistResult(name, "empty", p.Items.Count, 0, false);
        var (_, created) = users.UpsertImported(userId, $"{sourceName}:{p.Key}", name, rules, ids.Distinct());
        return new PlaylistResult(name, rules is null ? "fixed" : "smart", p.Items.Count, ids.Count, created);
    }

    private const int UserApi_MaxName = 100;

    // ---- Listas inteligentes ----

    /// <summary>
    /// Pasa el filtro de una playlist inteligente del origen a reglas propias, solo si todo lo que lleva se entiende
    /// (notas, año, título, artista y álbum, todas a la vez); si no, <c>null</c>. Quien llama debe comprobar el resultado.
    /// </summary>
    public static SmartRules? ConvertSmart(string? content)
    {
        if (string.IsNullOrWhiteSpace(content)) return null;
        // Forma real: library://x/directory/<ruta y filtros codificados>, y los valores vuelven a ir codificados dentro.
        var dir = content.IndexOf("/directory/", StringComparison.Ordinal);
        if (content.StartsWith("library://", StringComparison.Ordinal) && dir >= 0) content = Uri.UnescapeDataString(content[(dir + "/directory/".Length)..]);
        var q = content.IndexOf('?');
        if (q < 0) return null;
        var rules = new List<Rule>();
        var sort = "artist";
        int? limit = null;
        var tracksOnly = false;
        foreach (var raw in content[(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = Uri.UnescapeDataString(raw.Replace('+', ' '));
            var (key, op, value) = SplitFilter(pair);
            if (key is null) return null;
            switch (key)
            {
                case "type": if (value != "10") return null; tracksOnly = true; break;          // solo pistas
                case "sort": sort = ConvertSort(value); break;
                case "limit": if (!int.TryParse(value, out var n) || n < 1) return null; limit = n; break;
                case "userRating" or "track.userRating":
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)) return null;
                    if (RatingRule(op, v) is not { } rr) return null;
                    rules.Add(rr);
                    break;
                case "year" or "track.year" or "album.year":
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var y)) return null;
                    if (NumberOp(op) is not { } yop) return null;
                    rules.Add(new Rule("year", yop, y.ToString(CultureInfo.InvariantCulture)));
                    break;
                case "title" or "track.title" or "artist.title" or "album.title":
                    if (TextOp(op) is not { } top) return null;
                    rules.Add(new Rule(key.EndsWith("artist.title", StringComparison.Ordinal) ? "artist" : key.EndsWith("album.title", StringComparison.Ordinal) ? "album" : "title", top, value));
                    break;
                default: return null;                                         // grupos «o», géneros por código, etc.
            }
        }
        if (!tracksOnly) return null;
        if (rules.Count == 0) rules.Add(new Rule("rating", "ge", "0"));      // «todas las pistas»
        var smart = new SmartRules("all", rules, sort, limit);
        return SmartPlaylist.Validate(smart) is null ? smart : null;
    }

    /// <summary>
    /// El origen puntúa de 1 a 10 (medias estrellas; -1 = sin nota) y aquí es de 1 a 5: la nota x vale ceil(x/2) estrellas, así que
    /// «mayor que x» es «al menos ceil((x+1)/2)». Lo que no se puede decir con estrellas enteras devuelve null.
    /// </summary>
    private static Rule? RatingRule(string op, int v)
    {
        static string S(int n) => Math.Clamp(n, 0, 5).ToString(CultureInfo.InvariantCulture);
        static int Up(int x) => (x + 1) / 2;
        return op switch
        {
            "=" or "==" => new Rule("rating", "eq", v < 0 ? "0" : S(Up(v))),
            "!=" => new Rule("rating", "ne", v < 0 ? "0" : S(Up(v))),
            ">>" or ">>=" => v >= 10 ? null : new Rule("rating", "ge", S(Up(Math.Max(v, -1) + 1))),
            "<<" or "<<=" => v <= 1 ? null : new Rule("rating", "le", S(Up(v - 1))),
            _ => null,
        };
    }

    private static (string? Key, string Op, string Value) SplitFilter(string pair)
    {
        string[] ops = ["!=", ">>=", "<<=", ">>", "<<", "=="];
        // Primero el primer operador de comparación más largo que aparezca; si no, «=».
        var best = -1;
        var bestOp = "";
        foreach (var op in ops)
        {
            var i = pair.IndexOf(op, StringComparison.Ordinal);
            if (i > 0 && (best < 0 || i < best || (i == best && op.Length > bestOp.Length))) { best = i; bestOp = op; }
        }
        var eq = pair.IndexOf('=');
        if (eq > 0 && (best < 0 || eq < best)) { best = eq; bestOp = "="; }
        if (best <= 0) return (null, "", "");
        var key = pair[..best];
        return key.All(c => char.IsLetterOrDigit(c) || c == '.') ? (key, bestOp, pair[(best + bestOp.Length)..]) : (null, "", "");
    }

    // En el origen el operador es parte de la clave y «=» el separador: `year>>=2000` es «año mayor que 2000».
    private static string? NumberOp(string op) => op switch
    {
        "=" or "==" => "eq", "!=" => "ne", ">>" or ">>=" => "gt", "<<" or "<<=" => "lt", _ => null,
    };

    // «=» en el origen es «contiene»; «==» es «es exactamente»; «!=» es «no contiene».
    private static string? TextOp(string op) => op switch { "=" => "contains", "==" => "equals", "!=" => "notcontains", _ => null };

    private static string ConvertSort(string sort) => sort.Split(':')[0] switch
    {
        "random" => "random",
        "titleSort" or "title" or "track.titleSort" => "title",
        "userRating" or "track.userRating" => "rating",
        "album.titleSort" => "album",
        "year" or "track.year" => "year",
        _ => "artist",
    };
}
