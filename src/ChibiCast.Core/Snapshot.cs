namespace ChibiCast;

/// <summary>
/// Catálogo inmutable en memoria con índices por identificador y búsqueda. Una vez construido no cambia:
/// quien lo tiene en la mano lo puede leer sin bloqueos mientras el motor prepara el siguiente.
/// Solo expone lo que tiene algún fichero presente en disco.
/// </summary>
public sealed class Snapshot
{
    public static Snapshot Empty { get; } = new(CatalogData.Empty);

    private readonly Dictionary<string, Library> libraryById;
    private readonly Dictionary<string, MediaFile> fileById;
    private readonly Dictionary<string, Movie> movieById;
    private readonly Dictionary<string, Series> showById;
    private readonly Dictionary<string, Episode> episodeById;
    private readonly Dictionary<string, Artist> artistById;
    private readonly Dictionary<string, Album> albumById;
    private readonly Dictionary<string, Track> trackById;
    private readonly Dictionary<string, List<MediaFile>> variantsByWork = [];
    private readonly Dictionary<string, List<Episode>> episodesByShow = [];
    private readonly Dictionary<string, List<Album>> albumsByArtist = [];
    private readonly Dictionary<string, List<Track>> tracksByAlbum = [];
    private readonly SearchEntry[] searchIndex;

    private sealed record SearchEntry(string Text, string FoldedTitle, SearchHit Hit);

    /// <summary>La misma instantánea pero solo con las bibliotecas indicadas: lo demás deja de existir para quien la use.</summary>
    public Snapshot Restricted(IReadOnlySet<string> libraryIds) =>
        new(Data with
        {
            Libraries = Data.Libraries.Where(l => libraryIds.Contains(l.Id)).ToList(),
            Files = Data.Files.Where(f => libraryIds.Contains(f.LibraryId)).ToList(),
        });

    public Snapshot(CatalogData data)
    {
        Data = data;
        libraryById = data.Libraries.ToDictionary(l => l.Id);
        fileById = data.Files.ToDictionary(f => f.Id);

        // Variantes de cada obra: solo ficheros presentes; la mejor primero.
        foreach (var f in data.Files.Where(f => f.IsPresent && f.WorkId is not null))
            Add(variantsByWork, f.WorkId!, f);
        foreach (var list in variantsByWork.Values)
            list.Sort((a, b) =>
            {
                var q = VideoQuality.Height(b.RelPath).CompareTo(VideoQuality.Height(a.RelPath));
                if (q != 0) return q;
                var s = b.Size.CompareTo(a.Size);
                return s != 0 ? s : string.CompareOrdinal(a.RelPath, b.RelPath);
            });

        var visibleMovies = data.Movies.Where(m => variantsByWork.ContainsKey(m.Id));
        var visibleEpisodes = data.Episodes.Where(e => variantsByWork.ContainsKey(e.Id)).ToList();
        var showIds = visibleEpisodes.Select(e => e.SeriesId).ToHashSet();
        var visibleShows = data.Shows.Where(s => showIds.Contains(s.Id));
        var visibleTracks = data.Tracks.Where(t => fileById.TryGetValue(t.Id, out var f) && f.IsPresent).ToList();
        var albumIds = visibleTracks.Select(t => t.AlbumId).ToHashSet();
        var visibleAlbums = data.Albums.Where(a => albumIds.Contains(a.Id)).ToList();
        var artistIds = visibleAlbums.Select(a => a.ArtistId).ToHashSet();
        var visibleArtists = data.Artists.Where(a => artistIds.Contains(a.Id));

        Movies = visibleMovies.OrderBy(m => TextFold.Fold(m.Title), StringComparer.Ordinal)
            .ThenBy(m => m.Year).ThenBy(m => m.Id, StringComparer.Ordinal).ToList();
        Shows = visibleShows.OrderBy(s => TextFold.Fold(s.Title), StringComparer.Ordinal)
            .ThenBy(s => s.Year).ThenBy(s => s.Id, StringComparer.Ordinal).ToList();
        Artists = visibleArtists.OrderBy(a => TextFold.Fold(a.Name), StringComparer.Ordinal)
            .ThenBy(a => a.Id, StringComparer.Ordinal).ToList();

        movieById = Movies.ToDictionary(m => m.Id);
        showById = Shows.ToDictionary(s => s.Id);
        episodeById = visibleEpisodes.ToDictionary(e => e.Id);
        artistById = Artists.ToDictionary(a => a.Id);
        albumById = visibleAlbums.ToDictionary(a => a.Id);
        trackById = visibleTracks.ToDictionary(t => t.Id);

        foreach (var e in visibleEpisodes) Add(episodesByShow, e.SeriesId, e);
        foreach (var a in visibleAlbums) Add(albumsByArtist, a.ArtistId, a);
        foreach (var t in visibleTracks) Add(tracksByAlbum, t.AlbumId, t);

        foreach (var list in episodesByShow.Values)
            list.Sort((a, b) => a.Season != b.Season ? a.Season.CompareTo(b.Season)
                : a.Number != b.Number ? a.Number.CompareTo(b.Number)
                : string.CompareOrdinal(a.Id, b.Id));
        foreach (var list in albumsByArtist.Values)
            list.Sort((a, b) => a.Year != b.Year ? Nullable.Compare(a.Year, b.Year)
                : string.CompareOrdinal(TextFold.Fold(a.Title), TextFold.Fold(b.Title)));
        foreach (var list in tracksByAlbum.Values)
            list.Sort((a, b) => a.Disc != b.Disc ? a.Disc.CompareTo(b.Disc)
                : a.Number != b.Number ? a.Number.CompareTo(b.Number)
                : string.CompareOrdinal(a.Id, b.Id));

        // Todas las pistas en orden de biblioteca: artista, álbum, disco y número.
        Tracks = Artists.SelectMany(a => AlbumsOf(a.Id)).SelectMany(al => TracksOf(al.Id)).ToList();

        searchIndex = BuildSearchIndex();
    }

    /// <summary>Datos serializables de los que sale esta instantánea.</summary>
    public CatalogData Data { get; }

    public DateTime ScannedUtc => Data.ScannedUtc;
    public IReadOnlyList<Library> Libraries => Data.Libraries;
    public IReadOnlyList<Movie> Movies { get; }
    public IReadOnlyList<Series> Shows { get; }
    public IReadOnlyList<Artist> Artists { get; }

    /// <summary>Todas las pistas presentes, por artista, álbum, disco y número.</summary>
    public IReadOnlyList<Track> Tracks { get; }

    public Library? GetLibrary(string id) => libraryById.GetValueOrDefault(id);
    public MediaFile? GetFile(string id) => fileById.GetValueOrDefault(id);
    public Movie? GetMovie(string id) => movieById.GetValueOrDefault(id);
    public Series? GetShow(string id) => showById.GetValueOrDefault(id);
    public Episode? GetEpisode(string id) => episodeById.GetValueOrDefault(id);
    public Artist? GetArtist(string id) => artistById.GetValueOrDefault(id);
    public Album? GetAlbum(string id) => albumById.GetValueOrDefault(id);
    public Track? GetTrack(string id) => trackById.GetValueOrDefault(id);

    /// <summary>Episodios de una serie ordenados por temporada y número.</summary>
    public IReadOnlyList<Episode> EpisodesOf(string showId) => Of(episodesByShow, showId);

    /// <summary>Álbumes de un artista ordenados por año y título.</summary>
    public IReadOnlyList<Album> AlbumsOf(string artistId) => Of(albumsByArtist, artistId);

    /// <summary>Pistas de un álbum ordenadas por disco y número.</summary>
    public IReadOnlyList<Track> TracksOf(string albumId) => Of(tracksByAlbum, albumId);

    /// <summary>Ficheros presentes de una película o episodio, de mejor a peor (resolución y tamaño).</summary>
    public IReadOnlyList<MediaFile> VariantsOf(string workId) => Of(variantsByWork, workId);

    /// <summary>La variante que se reproduce si el usuario no elige otra: la preferida si está presente, si no la mejor.</summary>
    public MediaFile? DefaultVariant(string workId)
    {
        var variants = VariantsOf(workId);
        if (variants.Count == 0) return null;

        var preferred = movieById.TryGetValue(workId, out var m) ? m.PreferredFileId
            : episodeById.TryGetValue(workId, out var e) ? e.PreferredFileId : null;
        return variants.FirstOrDefault(v => v.Id == preferred) ?? variants[0];
    }

    /// <summary>
    /// Fichero a reproducir para un identificador: de película o episodio (la variante pedida si es suya, si no la
    /// por defecto), de pista o de fichero. <c>null</c> si no existe o no está presente.
    /// </summary>
    public MediaFile? ResolveFile(string id, string? variantFileId = null)
    {
        if (movieById.ContainsKey(id) || episodeById.ContainsKey(id))
        {
            var variants = VariantsOf(id);
            return variants.FirstOrDefault(v => v.Id == variantFileId) ?? DefaultVariant(id);
        }
        return fileById.TryGetValue(id, out var f) && f.IsPresent ? f : null;
    }

    /// <summary>
    /// Ruta absoluta del fichero a reproducir (ver <see cref="ResolveFile"/>), o <c>null</c> si no existe o la ruta
    /// se saldría de la carpeta de su biblioteca.
    /// </summary>
    public string? ResolvePath(string id, string? variantFileId = null)
    {
        var file = ResolveFile(id, variantFileId);
        if (file is null || !libraryById.TryGetValue(file.LibraryId, out var lib)) return null;

        var root = Path.GetFullPath(lib.Path);
        var full = Path.GetFullPath(Path.Combine(root, file.RelPath.Replace('/', Path.DirectorySeparatorChar)));
        var prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        return full.StartsWith(prefix, StringComparison.Ordinal) ? full : null;
    }

    /// <summary>
    /// Busca por texto sin acentos ni mayúsculas: todas las palabras deben aparecer. Primero los resultados cuyo
    /// título empieza por la primera palabra.
    /// </summary>
    public IReadOnlyList<SearchHit> Search(string text, int limit = 50)
    {
        var tokens = TextFold.Fold(text).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0 || limit <= 0) return [];

        return searchIndex
            .Where(e => tokens.All(t => e.Text.Contains(t, StringComparison.Ordinal)))
            .OrderBy(e => e.FoldedTitle.StartsWith(tokens[0], StringComparison.Ordinal) ? 0 : 1)
            .ThenBy(e => e.Hit.Kind)
            .ThenBy(e => e.FoldedTitle, StringComparer.Ordinal)
            .Take(limit)
            .Select(e => e.Hit)
            .ToList();
    }

    private SearchEntry[] BuildSearchIndex()
    {
        var list = new List<SearchEntry>();

        void Add(HitKind kind, string id, string title, string? subtitle, string extra = "")
        {
            var folded = TextFold.Fold(title);
            var text = TextFold.Fold(string.Join(' ', [title, subtitle ?? "", extra]));
            list.Add(new SearchEntry(text, folded, new SearchHit(kind, id, title, subtitle)));
        }

        foreach (var m in Movies) Add(HitKind.Movie, m.Id, m.Title, null, m.Year?.ToString() ?? "");
        foreach (var s in Shows) Add(HitKind.Series, s.Id, s.Title, null, s.Year?.ToString() ?? "");
        foreach (var e in episodeById.Values)
        {
            var show = showById.GetValueOrDefault(e.SeriesId);
            Add(HitKind.Episode, e.Id, e.Title, show?.Title, $"s{e.Season:00}e{e.Number:00}");
        }
        foreach (var a in Artists) Add(HitKind.Artist, a.Id, a.Name, null);
        foreach (var al in albumById.Values)
        {
            var artist = artistById.GetValueOrDefault(al.ArtistId);
            Add(HitKind.Album, al.Id, al.Title, artist?.Name);
        }
        foreach (var t in trackById.Values)
        {
            var album = albumById.GetValueOrDefault(t.AlbumId);
            var artist = album is null ? null : artistById.GetValueOrDefault(album.ArtistId);
            Add(HitKind.Track, t.Id, t.Title, artist?.Name, album?.Title ?? "");
        }

        return [.. list];
    }

    private static void Add<T>(Dictionary<string, List<T>> map, string key, T item)
    {
        if (!map.TryGetValue(key, out var list)) map[key] = list = [];
        list.Add(item);
    }

    private static IReadOnlyList<T> Of<T>(Dictionary<string, List<T>> map, string key) =>
        map.TryGetValue(key, out var list) ? list : [];
}
