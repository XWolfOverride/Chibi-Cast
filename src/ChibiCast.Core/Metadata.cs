using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChibiCast;

/// <summary>Ficha de una película o serie traída de una fuente externa.</summary>
/// <param name="Confidence"><c>high</c> si el título coincide, <c>low</c> si se aceptó el primer resultado sin que coincida.</param>
public sealed record WorkMeta(
    string Source, string SourceId, string Title, string? OriginalTitle, int? Year, string? Overview, double? Rating,
    IReadOnlyList<string> Genres, int? RuntimeMinutes, string? PosterPath, string? BackdropPath, string Confidence,
    DateTime FetchedUtc, Credits? Credits = null);

/// <summary>Una persona de la ficha. <c>Role</c>: el personaje (reparto) o el cargo (equipo); <c>Photo</c>, ruta de la fuente.</summary>
public sealed record Person(string Name, string? Role = null, string? Photo = null);

/// <summary>Reparto y equipo de una obra. Listas vacías = se pidió y no hay datos (no se vuelve a pedir).</summary>
public sealed record Credits(
    IReadOnlyList<Person> Cast, IReadOnlyList<Person> Directors, IReadOnlyList<Person> Producers, IReadOnlyList<Person> Creators);

public sealed record EpisodeMeta(string Title, string? Overview, int? RuntimeMinutes, DateTime? AirDate);

/// <summary>Resultado de una búsqueda en la fuente.</summary>
public sealed record Candidate(string Id, string Title, string? OriginalTitle, int? Year, bool IsAnimation = false, int Votes = 0,
    string? Poster = null);

/// <summary>Fuente de metadatos (TMDB, TVDB...). Las implementaciones no guardan nada: eso lo hace <see cref="MetadataStore"/>.</summary>
public interface IMetadataProvider
{
    string Name { get; }
    Task<IReadOnlyList<Candidate>> SearchMovieAsync(string title, int? year, CancellationToken ct = default);
    Task<WorkMeta?> GetMovieAsync(string id, CancellationToken ct = default);
    Task<IReadOnlyList<Candidate>> SearchShowAsync(string title, int? year, CancellationToken ct = default);
    Task<WorkMeta?> GetShowAsync(string id, CancellationToken ct = default);

    /// <summary>Títulos alternativos (otros idiomas, romanización...) de una película o serie.</summary>
    Task<IReadOnlyList<string>> AlternativeTitlesAsync(bool show, string id, CancellationToken ct = default);

    /// <summary>Identificadores de la obra en otras fuentes (<c>imdb:tt…</c>, <c>tvdb:123</c>), para reconocerla entre aplicaciones.</summary>
    Task<IReadOnlyList<string>> ExternalIdsAsync(bool show, string id, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);

    /// <summary>Reparto y equipo de una película o serie; <c>null</c> si la fuente no lo ofrece o no la conoce.</summary>
    Task<Credits?> GetCreditsAsync(bool show, string id, CancellationToken ct = default) => Task.FromResult<Credits?>(null);

    /// <summary>Episodios de una temporada por número.</summary>
    Task<IReadOnlyDictionary<int, EpisodeMeta>> GetSeasonAsync(string showId, int season, CancellationToken ct = default);
}

/// <summary>Elige el resultado de una búsqueda que más se parece al título y año buscados.</summary>
public static class MetadataMatcher
{
    public sealed record Pick(Candidate Candidate, string Confidence);

    /// <param name="preferAnimation">La carpeta o la biblioteca dicen que es animación (anime): desempata entre homónimos.</param>
    public static Pick? Choose(string query, int? year, IReadOnlyList<Candidate> candidates, bool preferAnimation = false)
    {
        if (candidates.Count == 0) return null;
        var q = Words(query);
        Candidate? best = null;
        var bestScore = -1.0;
        foreach (var c in candidates)
        {
            var score = Math.Max(Similarity(q, Words(c.Title)),
                c.OriginalTitle is null ? 0 : Similarity(q, Words(c.OriginalTitle)));
            if (year is not null && c.Year is not null)
                score += c.Year == year ? 0.2 : Math.Abs(c.Year.Value - year.Value) <= 1 ? 0 : -0.3;
            if (preferAnimation) score += c.IsAnimation ? 0.15 : -0.15;
            if (score > bestScore) { bestScore = score; best = c; }
        }
        if (best is null) return null;
        // El propio buscador ya ordena por relevancia y conoce títulos alternativos: si nada se parece, se acepta el
        // primero marcado como poco fiable (así se puede revisar).
        if (bestScore >= 0.6) return new Pick(best, "high");
        // Con año conocido, entre los de ese año el más votado (un título traducido no se parece al buscado, pero la
        // película famosa de ese año es casi siempre la que se busca); sin año, el primero.
        var sameYear = year is null ? [] : candidates.Where(c => c.Year == year).ToList();
        return new Pick(sameYear.Count > 0 ? sameYear.OrderByDescending(c => c.Votes).First() : candidates[0], "low");
    }

    private static HashSet<string> Words(string s) =>
        TextFold.Fold(s).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => new string(w.Where(char.IsLetterOrDigit).ToArray())).Where(w => w.Length > 0).ToHashSet();

    private static double Similarity(HashSet<string> a, HashSet<string> b)
    {
        if (a.Count == 0 || b.Count == 0) return 0;
        var common = a.Intersect(b).Count();
        return (double)common / Math.Max(a.Count, b.Count);
    }
}

/// <summary>
/// Metadatos guardados en un JSON propio (<c>metadatos.json</c>), por identificador de obra. Se pueden volver a traer,
/// así que no son un dato del usuario como el catálogo; la escritura es atómica.
/// </summary>
public sealed class MetadataStore(string? path = null)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private sealed class Data
    {
        public Dictionary<string, WorkMeta> Works { get; set; } = [];
        public Dictionary<string, EpisodeMeta> Episodes { get; set; } = [];
        public Dictionary<string, DateTime> Tried { get; set; } = [];
    }

    private readonly object gate = new();
    private Data data = new();

    public void Load()
    {
        if (path is null || !File.Exists(path)) return;
        try
        {
            using var stream = File.OpenRead(path);
            var loaded = JsonSerializer.Deserialize<Data>(stream, Json);
            if (loaded is not null) lock (gate) data = loaded;
        }
        catch (JsonException) { }
    }

    public WorkMeta? Work(string id) { lock (gate) return data.Works.GetValueOrDefault(id); }
    public EpisodeMeta? Episode(string id) { lock (gate) return data.Episodes.GetValueOrDefault(id); }

    public IReadOnlyList<(string Id, WorkMeta Meta)> AllWorks()
    {
        lock (gate) return data.Works.Select(kv => (kv.Key, kv.Value)).ToList();
    }

    public void SetWork(string id, WorkMeta meta) { lock (gate) { data.Works[id] = meta; data.Tried.Remove(id); } }

    /// <summary>
    /// Guarda el reparto de una ficha sin tocar nada más, y solo si sigue siendo la misma obra de la misma fuente
    /// (por si el administrador la corrigió mientras se pedía).
    /// </summary>
    public bool SetCredits(string id, string source, string sourceId, Credits credits)
    {
        lock (gate)
        {
            if (!data.Works.TryGetValue(id, out var w) || w.Source != source || w.SourceId != sourceId) return false;
            data.Works[id] = w with { Credits = credits };
            return true;
        }
    }

    /// <summary>Quita la ficha de la obra para que la detección automática la vuelva a buscar.</summary>
    public void RemoveWork(string id) { lock (gate) { data.Works.Remove(id); data.Tried.Remove(id); } }

    /// <summary>Olvida los títulos de episodio y los intentos de temporada de una serie (al cambiar su ficha).</summary>
    public void ForgetEpisodes(string showId, IEnumerable<string> episodeIds)
    {
        lock (gate)
        {
            foreach (var e in episodeIds) data.Episodes.Remove(e);
            foreach (var k in data.Tried.Keys.Where(k => k.StartsWith($"season|{showId}|", StringComparison.Ordinal)).ToList())
                data.Tried.Remove(k);
        }
    }
    public void SetEpisode(string id, EpisodeMeta meta) { lock (gate) data.Episodes[id] = meta; }
    public void MarkTried(string id) { lock (gate) data.Tried[id] = DateTime.UtcNow; }

    /// <summary>¿Se intentó la clave hace menos de <paramref name="retry"/>?</summary>
    public bool RecentlyTried(string key, TimeSpan retry)
    {
        lock (gate) return data.Tried.TryGetValue(key, out var when) && DateTime.UtcNow - when < retry;
    }

    /// <summary>¿Hay que intentar traer metadatos de esta obra? No si ya tiene o si se intentó hace menos de <paramref name="retry"/>.</summary>
    public bool NeedsLookup(string id, TimeSpan retry)
    {
        lock (gate)
            return !data.Works.ContainsKey(id)
                && (!data.Tried.TryGetValue(id, out var when) || DateTime.UtcNow - when >= retry);
    }

    public void Save()
    {
        if (path is null) return;
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var tmp = full + ".tmp";
        lock (gate)
        {
            using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, data, Json);
                stream.Flush(true);
            }
            File.Move(tmp, full, overwrite: true);
        }
    }
}
