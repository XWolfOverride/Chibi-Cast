namespace ChibiCast;

/// <summary>Opciones del escaneo; todo tiene un valor por omisión razonable (las pruebas sustituyen lo que necesitan).</summary>
public sealed class ScanOptions
{
    public IFileHasher Hasher { get; init; } = new FileHasher();

    /// <summary>Lector y escritor de etiquetas de audio.</summary>
    public ITagStore Tags { get; init; } = new AtlTagStore();

    /// <summary>Generador de identificadores nuevos.</summary>
    public Func<string> NewId { get; init; } = Ids.New;

    /// <summary>Cuánto se conserva el registro de un fichero que ya no aparece.</summary>
    public TimeSpan MissingRetention { get; init; } = TimeSpan.FromDays(30);
}

/// <summary>Fichero encontrado en disco durante un escaneo.</summary>
internal sealed record FoundFile(string LibraryId, string RelPath, string FullPath, long Size, DateTime ModifiedUtc);

/// <summary>
/// Recorre las carpetas de medios y reconcilia lo encontrado con el catálogo anterior: reconoce ficheros movidos por su
/// contenido, vincula los nuevos a una obra y deduce los datos de las pistas. Ver <c>DOC/IDENTIDAD.md</c>.
/// Estructuras reconocidas (solo se usan para ficheros nuevos; después mandan los vínculos guardados):
/// <list type="bullet">
/// <item>Películas: cualquier vídeo, en cualquier nivel. «Título (Año).ext»; si el nombre no trae año, se mira la carpeta.</item>
/// <item>Series: «Serie (Año)/[Season NN/]… SNNENN … .ext»; cada carpeta del primer nivel es una serie.</item>
/// <item>Música: «Artista/Álbum (Año)/[CD N/]NN - Título.ext»; cada carpeta del primer nivel es un artista.</item>
/// </list>
/// Se ignoran los nombres que empiezan por «.», «@» o «$».
/// </summary>
public static class LibraryScanner
{
    public static readonly IReadOnlySet<string> VideoExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".mkv", ".mp4", ".m4v", ".avi", ".mov", ".wmv", ".ts", ".m2ts", ".webm", ".mpg", ".mpeg",
    };

    public static readonly IReadOnlySet<string> AudioExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".flac", ".ogg", ".opus", ".m4a", ".aac", ".wav", ".wma", ".ape", ".aiff",
        ".mod", ".s3m", ".xm", ".it",   // formatos tracker
    };

    private const int MaxDepth = 16;

    private static readonly EnumerationOptions EnumOptions = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
    };

    public static ScanResult Scan(
        IEnumerable<Library> libraries, CatalogData? previous, DateTime nowUtc, ScanOptions? options = null)
    {
        options ??= new ScanOptions();
        previous ??= CatalogData.Empty;
        var problems = new List<string>();
        var libs = new List<Library>();
        var seen = new HashSet<string>();
        var scanned = new HashSet<string>();
        var found = new List<FoundFile>();

        foreach (var lib in libraries)
        {
            if (!Ids.IsValidLibraryId(lib.Id))
            {
                problems.Add($"Identificador de biblioteca no válido: '{lib.Id}'.");
                continue;
            }
            if (!seen.Add(lib.Id))
            {
                problems.Add($"Identificador de biblioteca repetido: '{lib.Id}'.");
                continue;
            }

            libs.Add(lib);
            if (!Directory.Exists(lib.Path))
            {
                problems.Add($"La carpeta de la biblioteca '{lib.Id}' no existe (se conservan sus datos): {lib.Path}");
                continue;
            }

            try
            {
                found.AddRange(Enumerate(lib));
                scanned.Add(lib.Id);
            }
            catch (IOException e)
            {
                problems.Add($"Error al leer la biblioteca '{lib.Id}' (se conservan sus datos): {e.Message}");
            }
        }

        var kept = libs.Select(l => l.Id).ToHashSet();
        var prevFiles = previous.Files.Where(f => kept.Contains(f.LibraryId)).ToList();
        var carried = prevFiles.Where(f => !scanned.Contains(f.LibraryId)).ToList();
        var toReconcile = prevFiles.Where(f => scanned.Contains(f.LibraryId)).ToList();

        var (reconciled, touched) = Reconcile(toReconcile, found, options, nowUtc, problems);
        var files = reconciled.Concat(carried).OrderBy(f => f.Id, StringComparer.Ordinal).ToList();

        var builder = new Builder(libs, previous, kept, files, options);
        builder.Bind(touched);
        var data = builder.ToData(nowUtc);
        return new ScanResult(data, problems);
    }

    // ---- Reconciliación de ficheros por ruta y por contenido ----

    private static (List<MediaFile> Files, HashSet<string> Touched) Reconcile(
        List<MediaFile> previous, List<FoundFile> found, ScanOptions o, DateTime now, List<string> problems)
    {
        var result = new List<MediaFile>();
        var touched = new HashSet<string>();
        var claimed = new HashSet<string>();
        var byPath = new Dictionary<(string, string), MediaFile>();
        foreach (var p in previous.OrderBy(p => p.MissingSinceUtc is not null).ThenBy(p => p.Id, StringComparer.Ordinal))
            byPath.TryAdd((p.LibraryId, p.RelPath), p);

        var unmatched = new List<FoundFile>();
        foreach (var f in found)
        {
            if (!byPath.TryGetValue((f.LibraryId, f.RelPath), out var p) || !claimed.Add(p.Id))
            {
                unmatched.Add(f);
                continue;
            }

            if (p.Size == f.Size && p.ModifiedUtc == f.ModifiedUtc)
            {
                result.Add(p with { MissingSinceUtc = null });
                continue;
            }

            string quick;
            try { quick = o.Hasher.Quick(f.FullPath); }
            catch (IOException e)
            {
                problems.Add($"No se pudo leer {f.FullPath}: {e.Message}");
                result.Add(p);
                continue;
            }

            var sameContent = quick == p.QuickHash && f.Size == p.Size;
            result.Add(p with
            {
                Size = f.Size, ModifiedUtc = f.ModifiedUtc, QuickHash = quick,
                Sha1 = sameContent ? p.Sha1 : null, MissingSinceUtc = null,
            });
            if (!sameContent) touched.Add(p.Id);
        }

        // Los registros cuya ruta ya no tiene fichero son candidatos a «movido» para las rutas nuevas.
        var pool = previous.Where(p => !claimed.Contains(p.Id)).OrderBy(p => p.Id, StringComparer.Ordinal).ToList();
        foreach (var f in unmatched.OrderBy(f => f.LibraryId, StringComparer.Ordinal)
                     .ThenBy(f => f.RelPath, StringComparer.Ordinal))
        {
            string quick;
            try { quick = o.Hasher.Quick(f.FullPath); }
            catch (IOException e)
            {
                problems.Add($"No se pudo leer {f.FullPath}: {e.Message}");
                continue;
            }

            var candidates = pool.Where(c => c.Size == f.Size && c.QuickHash == quick).ToList();
            MediaFile? match = null;
            string? sha = null;
            if (candidates.Count > 0)
            {
                if (candidates.Any(c => c.Sha1 is not null))
                {
                    try { sha = o.Hasher.Sha1(f.FullPath); }
                    catch (IOException e) { problems.Add($"No se pudo leer {f.FullPath}: {e.Message}"); }

                    if (sha is not null) match = candidates.FirstOrDefault(c => c.Sha1 == sha);
                    match ??= candidates.FirstOrDefault(c => c.Sha1 is null);
                }
                else
                {
                    match = candidates[0];
                }
            }

            if (match is not null)
            {
                pool.Remove(match);
                result.Add(match with
                {
                    LibraryId = f.LibraryId, RelPath = f.RelPath, Size = f.Size, ModifiedUtc = f.ModifiedUtc,
                    QuickHash = quick, Sha1 = match.Sha1 ?? sha, MissingSinceUtc = null,
                });
            }
            else
            {
                var id = o.NewId();
                result.Add(new MediaFile(id, f.LibraryId, f.RelPath, f.Size, f.ModifiedUtc, quick, sha, null, null));
                touched.Add(id);
            }
        }

        // Lo que no apareció queda como ausente hasta que pase el plazo.
        foreach (var p in pool)
        {
            var since = p.MissingSinceUtc ?? now;
            if (now - since > o.MissingRetention) continue;
            result.Add(p with { MissingSinceUtc = since });
        }

        return (result, touched);
    }

    // ---- Vínculos con obras y datos de pistas ----

    private sealed class Builder
    {
        private readonly IReadOnlyList<Library> libs;
        private readonly Dictionary<string, Library> libById;
        private readonly List<MediaFile> files;
        private readonly Func<string> newId;
        private readonly ITagStore tagStore;
        private readonly List<Movie> movies;
        private readonly List<Series> shows;
        private readonly List<Episode> episodes;
        private readonly List<Artist> artists;
        private readonly List<Album> albums;
        private readonly List<Track> tracks;
        private readonly Dictionary<string, Movie> movieByKey = [];
        private readonly Dictionary<string, Series> showByKey = [];
        private readonly Dictionary<string, Episode> episodeByKey = [];
        private readonly HashSet<string> artistIds;
        private readonly HashSet<string> albumIds;
        private readonly HashSet<string> trackIds;

        public Builder(
            IReadOnlyList<Library> libs, CatalogData previous, HashSet<string> kept, List<MediaFile> files, ScanOptions o)
        {
            this.libs = libs;
            this.files = files;
            newId = o.NewId;
            tagStore = o.Tags;
            libById = libs.ToDictionary(l => l.Id);

            movies = previous.Movies.Where(m => kept.Contains(m.LibraryId)).ToList();
            shows = previous.Shows.Where(s => kept.Contains(s.LibraryId)).ToList();
            var showIds = shows.Select(s => s.Id).ToHashSet();
            episodes = previous.Episodes.Where(e => showIds.Contains(e.SeriesId)).ToList();
            artists = previous.Artists.Where(a => kept.Contains(a.LibraryId)).ToList();
            var artistIdSet = artists.Select(a => a.Id).ToHashSet();
            albums = previous.Albums.Where(a => artistIdSet.Contains(a.ArtistId)).ToList();
            var albumIdSet = albums.Select(a => a.Id).ToHashSet();
            tracks = previous.Tracks.Where(t => albumIdSet.Contains(t.AlbumId)).ToList();

            foreach (var m in movies) foreach (var k in m.MatchKeys) movieByKey.TryAdd(k, m);
            foreach (var s in shows) foreach (var k in s.MatchKeys) showByKey.TryAdd(k, s);
            foreach (var e in episodes) foreach (var k in e.MatchKeys) episodeByKey.TryAdd(k, e);
            artistIds = artists.Select(a => a.Id).ToHashSet();
            albumIds = albums.Select(a => a.Id).ToHashSet();
            trackIds = tracks.Select(t => t.Id).ToHashSet();
        }

        public void Bind(HashSet<string> touched)
        {
            var workIds = movies.Select(m => m.Id).Concat(episodes.Select(e => e.Id)).ToHashSet();
            for (var i = 0; i < files.Count; i++)
            {
                var f = files[i];
                if (!f.IsPresent || !libById.TryGetValue(f.LibraryId, out var lib)) continue;

                switch (lib.Kind)
                {
                    case LibraryKind.Movies when f.WorkId is null || !workIds.Contains(f.WorkId):
                        files[i] = f with { WorkId = BindMovie(f).Id };
                        break;
                    case LibraryKind.Series when f.WorkId is null || !workIds.Contains(f.WorkId):
                        files[i] = f with { WorkId = BindEpisode(f).Id };
                        break;
                    case LibraryKind.Music when touched.Contains(f.Id) || !trackIds.Contains(f.Id):
                        DeriveTrack(f);
                        break;
                }
            }
        }

        public CatalogData ToData(DateTime scannedUtc)
        {
            var fileIds = files.Select(f => f.Id).ToHashSet();
            var usedWorks = files.Where(f => f.WorkId is not null).Select(f => f.WorkId!).ToHashSet();

            var keepMovies = movies.Where(m => usedWorks.Contains(m.Id)).ToList();
            var keepEpisodes = episodes.Where(e => usedWorks.Contains(e.Id)).ToList();
            var showsWithEpisodes = keepEpisodes.Select(e => e.SeriesId).ToHashSet();
            var keepShows = shows.Where(s => showsWithEpisodes.Contains(s.Id)).ToList();

            var keepTracks = tracks.Where(t => fileIds.Contains(t.Id)).ToList();
            var albumsWithTracks = keepTracks.Select(t => t.AlbumId).ToHashSet();
            var keepAlbums = albums.Where(a => albumsWithTracks.Contains(a.Id)).ToList();
            var artistsWithAlbums = keepAlbums.Select(a => a.ArtistId).ToHashSet();
            var keepArtists = artists.Where(a => artistsWithAlbums.Contains(a.Id)).ToList();

            return new CatalogData(
                CatalogData.CurrentVersion, scannedUtc, libs, files, keepMovies, keepShows, keepEpisodes,
                keepArtists, keepAlbums, keepTracks);
        }

        // -- Películas --

        private Movie BindMovie(MediaFile f)
        {
            var segments = f.RelPath.Split('/');
            var (title, year) = NameParser.ParseTitleYear(Path.GetFileNameWithoutExtension(segments[^1]));
            if (year is null && segments.Length > 1)
                year = NameParser.ParseTitleYear(segments[^2]).Year;

            var folded = TextFold.Fold(title);
            var key = $"movie|{f.LibraryId}|{folded}|{year?.ToString() ?? ""}";
            if (movieByKey.TryGetValue(key, out var existing)) return existing;

            if (year is null)
            {
                // Sin año: si hay una sola película con ese título, es esa.
                var sameTitle = movies.Where(m => m.LibraryId == f.LibraryId
                    && m.MatchKeys.Any(k => k.StartsWith($"movie|{f.LibraryId}|{folded}|", StringComparison.Ordinal))).ToList();
                if (sameTitle.Count == 1) return sameTitle[0];
            }

            var movie = new Movie(newId(), f.LibraryId, title, year, [key], ExternalIds.None, null);
            movies.Add(movie);
            movieByKey[key] = movie;
            return movie;
        }

        // -- Series y episodios --

        private Episode BindEpisode(MediaFile f)
        {
            var segments = f.RelPath.Split('/');
            var stem = Path.GetFileNameWithoutExtension(segments[^1]);
            var show = FindOrCreateShow(f.LibraryId, segments.Length > 1 ? segments[0] : "", NameParser.EpisodePrefix(stem));
            var parsed = NameParser.ParseEpisode(stem);

            var season = parsed?.Season;
            for (var i = segments.Length - 2; season is null && i >= 1; i--)
                season = NameParser.ParseSeasonFolder(segments[i]);
            season ??= 1;
            var number = parsed?.Number ?? 0;

            if (number > 0)
            {
                var key = $"episode|{show.Id}|{season}|{number}";
                if (episodeByKey.TryGetValue(key, out var existing)) return existing;
                var ep = new Episode(newId(), show.Id, season.Value, number, parsed!.Title, [key], ExternalIds.None, null);
                episodes.Add(ep);
                episodeByKey[key] = ep;
                return ep;
            }

            // Sin número no se puede juntar con otros: un episodio por fichero.
            var title = parsed?.Title ?? NameParser.Clean(stem);
            var loose = new Episode(newId(), show.Id, season.Value, 0, title, [$"episode|{show.Id}|file|{f.Id}"],
                ExternalIds.None, null);
            episodes.Add(loose);
            return loose;
        }

        private Series FindOrCreateShow(string libraryId, string folder, string filePrefix)
        {
            var (title, year) = NameParser.ParseTitleYear(folder);
            var folded = TextFold.Fold(title);
            // Carpeta escrita junto («TheMandalorian») y ficheros con espacios («The Mandalorian 1x01»): se muestra el
            // de los ficheros. La clave sigue saliendo de la carpeta, así que no cambia qué obra es cada cosa.
            var display = !title.Contains(' ') && filePrefix.Contains(' ')
                && TextFold.Fold(filePrefix).Replace(" ", "") == folded.Replace(" ", "") ? filePrefix : title;
            var key = $"series|{libraryId}|{folded}|{year?.ToString() ?? ""}";
            if (showByKey.TryGetValue(key, out var existing)) return existing;

            if (year is null)
            {
                var sameTitle = shows.Where(s => s.LibraryId == libraryId
                    && s.MatchKeys.Any(k => k.StartsWith($"series|{libraryId}|{folded}|", StringComparison.Ordinal))).ToList();
                if (sameTitle.Count == 1) return sameTitle[0];
            }

            var show = new Series(newId(), libraryId, display, year, [key], ExternalIds.None);
            shows.Add(show);
            showByKey[key] = show;
            return show;
        }

        // -- Música: las etiquetas del fichero mandan; lo que falte se deduce de la ruta --

        private void DeriveTrack(MediaFile f)
        {
            var segments = f.RelPath.Split('/');
            var pathArtist = segments.Length > 1 ? segments[0] : "unknown";
            var pathAlbum = "";
            int? pathYear = null;
            if (segments.Length > 2)
                (pathAlbum, pathYear) = NameParser.ParseAlbumFolder(segments[1]);

            int? pathDisc = null;
            for (var i = segments.Length - 2; pathDisc is null && i >= 2; i--)
                pathDisc = NameParser.ParseDiscFolder(segments[i]);
            var parsed = NameParser.ParseTrack(Path.GetFileNameWithoutExtension(segments[^1]));

            TrackTags? tags = null;
            if (libById.TryGetValue(f.LibraryId, out var lib))
                tags = tagStore.Read(Path.Combine(lib.Path, f.RelPath.Replace('/', Path.DirectorySeparatorChar)));

            var artistName = tags?.AlbumArtist ?? tags?.Artist ?? pathArtist;
            var albumName = tags?.Album ?? pathAlbum;
            var albumYear = tags?.Year ?? pathYear;

            var artistId = Ids.Derive("artist", f.LibraryId, TextFold.Fold(artistName));
            if (artistIds.Add(artistId)) artists.Add(new Artist(artistId, f.LibraryId, artistName));

            var albumId = Ids.Derive("album", f.LibraryId, TextFold.Fold(artistName) + "\0" + TextFold.Fold(albumName));
            if (albumIds.Add(albumId)) albums.Add(new Album(albumId, artistId, albumName, albumYear));

            tracks.RemoveAll(t => t.Id == f.Id);
            tracks.Add(new Track(
                f.Id, albumId, tags?.Disc ?? pathDisc ?? parsed.Disc ?? 1, tags?.Number ?? parsed.Number,
                tags?.Title ?? parsed.Title, tags?.Artist ?? artistName, tags?.Genre, tags?.Year));
            trackIds.Add(f.Id);
        }
    }

    // ---- Enumeración ----

    private static IEnumerable<FoundFile> Enumerate(Library lib)
    {
        var extensions = lib.Kind == LibraryKind.Music ? AudioExtensions : VideoExtensions;
        IEnumerable<string> paths = lib.Kind == LibraryKind.Movies
            ? FilesUnder(lib.Path, extensions)
            : SortedDirs(lib.Path).SelectMany(d => FilesUnder(d, extensions));

        foreach (var p in paths)
        {
            var info = new FileInfo(p);
            yield return new FoundFile(
                lib.Id, Path.GetRelativePath(lib.Path, p).Replace('\\', '/'), p, info.Length, info.LastWriteTimeUtc);
        }
    }

    private static bool Visible(string path)
    {
        var n = Path.GetFileName(path);
        return n.Length > 0 && n[0] is not ('.' or '@' or '$');
    }

    private static IEnumerable<string> SortedDirs(string dir) =>
        Directory.EnumerateDirectories(dir, "*", EnumOptions).Where(Visible)
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<string> SortedFiles(string dir, IReadOnlySet<string> extensions) =>
        Directory.EnumerateFiles(dir, "*", EnumOptions)
            .Where(p => Visible(p) && extensions.Contains(Path.GetExtension(p)))
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase);

    /// <summary>Ficheros con esas extensiones bajo una carpeta, en orden estable (primero los de la propia carpeta).</summary>
    private static IEnumerable<string> FilesUnder(string dir, IReadOnlySet<string> extensions, int depth = 0)
    {
        if (depth > MaxDepth) yield break;
        foreach (var f in SortedFiles(dir, extensions)) yield return f;
        foreach (var d in SortedDirs(dir))
            foreach (var f in FilesUnder(d, extensions, depth + 1))
                yield return f;
    }
}
