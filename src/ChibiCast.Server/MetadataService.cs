using System.Text.RegularExpressions;

namespace ChibiCast.Server;

/// <summary>Configuración de metadatos (<c>metadata</c> en <c>config.json</c>). Sin clave de TMDB no se traen fichas.</summary>
public sealed class MetadataConfig
{
    /// <summary>Clave de API (v3) o token de acceso de lectura (v4) de TMDB.</summary>
    public string? TmdbKey { get; set; }

    /// <summary>Idioma de los textos (código de TMDB: <c>es-ES</c>, <c>en-US</c>...).</summary>
    public string Language { get; set; } = "es-ES";
}

/// <summary>Servicio de fondo: trae las fichas de lo que aún no las tiene, ahora y después de cada reescaneo.</summary>
public sealed class MetadataService(
    CatalogEngine engine, MetadataFetcher fetcher, MetadataTrigger trigger, ILogger<MetadataService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(15), ct); } catch (OperationCanceledException) { return; }
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (engine.Current.Movies.Count + engine.Current.Shows.Count > 0)
                {
                    var r = await fetcher.RunAsync(engine.Current, ct);
                    if (r.Movies + r.Shows + r.Episodes + r.Misses > 0)
                        log.LogInformation("Metadatos: {Movies} películas, {Shows} series, {Episodes} episodios; sin encontrar: {Misses}.",
                            r.Movies, r.Shows, r.Episodes, r.Misses);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception e) { log.LogWarning("No se pudieron traer metadatos: {Message}", e.Message); }

            // Cada diez minutos, o antes si una corrección despierta la pasada.
            try { await trigger.WaitAsync(TimeSpan.FromMinutes(10), ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (OperationCanceledException) { }
        }
    }
}

/// <summary>
/// Qué se muestra de cada obra: la ficha si la hay y, si no, el título deducido del nombre ya limpio. El nombre del
/// fichero no se muestra nunca; el título del episodio sin ficha va vacío (el cliente pone «Episodio N»).
/// </summary>
public sealed partial class MetaView(MetadataStore store)
{
    public MetadataStore Store => store;

    public string Title(Movie m) => store.Work(m.Id)?.Title is { Length: > 0 } t ? t : NameGuess.Clean(m.Title);
    public string Title(Series s) => store.Work(s.Id)?.Title is { Length: > 0 } t ? t : NameGuess.Clean(s.Title);
    public string Title(Episode e) => store.Episode(e.Id)?.Title ?? "";
    public int? Year(Movie m) => store.Work(m.Id)?.Year ?? m.Year;
    public int? Year(Series s) => store.Work(s.Id)?.Year ?? s.Year;

    public MetaDto? Meta(string workId)
    {
        var w = store.Work(workId);
        return w is null ? null : new MetaDto(w.OriginalTitle, w.Overview, w.Genres, w.RuntimeMinutes, w.Rating,
            HasImage(w.PosterPath), HasImage(w.BackdropPath), w.Confidence == "low", Credits(w.Credits));
    }

    private static CreditsDto? Credits(Credits? c)
    {
        if (c is null) return null;
        static IReadOnlyList<PersonDto> List(IReadOnlyList<Person> people) =>
            people.Select(p => new PersonDto(p.Name, p.Role, p.Photo is { Length: > 1 } f ? f[1..] : null)).ToList();
        return new CreditsDto(List(c.Cast), List(c.Directors), List(c.Producers), List(c.Creators));
    }

    /// <summary>¿Hay imagen? Ruta de la fuente con la forma esperada, o la marca de las subidas a mano.</summary>
    public bool HasImage(string? path) => path == ManualImages.Marker || ImageCache.IsValidPath(path);

    public bool HasPoster(string workId) => HasImage(store.Work(workId)?.PosterPath);
    public double? Rating(string workId) => store.Work(workId)?.Rating;

    [GeneratedRegex(@"(?i)\b(?:cd|dvd|disc|disco|part|parte|pt)\s?\d{1,2}\b")]
    private static partial Regex PartMarker();

    /// <summary>
    /// Películas que apuntan a la misma ficha de la fuente (por ejemplo, «Evangelion 2.0» y «Evangelion 2.22»): se
    /// muestran como una sola con todas sus versiones. No se unen las que son partes de una misma película (cd1, cd2…),
    /// porque no son versiones alternativas sino trozos.
    /// </summary>
    public MovieGroups Groups(Snapshot s)
    {
        var byKey = new Dictionary<string, List<string>>();
        foreach (var m in s.Movies)
        {
            if (store.Work(m.Id) is not { SourceId.Length: > 0 } w || w.Source == "manual" || PartMarker().IsMatch(m.Title)) continue;
            var key = $"{w.Source}|{w.SourceId}";
            if (!byKey.TryGetValue(key, out var list)) byKey[key] = list = [];
            list.Add(m.Id);
        }
        return new MovieGroups(byKey.Values.Where(l => l.Count > 1).Select(l => l.Order(StringComparer.Ordinal).ToList()));
    }
}

/// <summary>Películas unidas por compartir ficha: la primera (por identificador) es la que representa al grupo.</summary>
public sealed class MovieGroups
{
    private readonly Dictionary<string, List<string>> members = [];

    public MovieGroups(IEnumerable<List<string>> groups)
    {
        foreach (var g in groups) foreach (var id in g) members[id] = g;
    }

    public string Leader(string id) => members.TryGetValue(id, out var g) ? g[0] : id;
    public bool IsLeader(string id) => Leader(id) == id;
    public IReadOnlyList<string> Members(string id) => members.TryGetValue(id, out var g) ? g : [id];

    /// <summary>La película del grupo a la que pertenece el fichero pedido (o la propia si no se indica o no se halla).</summary>
    public string Owner(Snapshot s, string id, string? fileId) =>
        fileId is null ? id : Members(id).FirstOrDefault(m => s.VariantsOf(m).Any(v => v.Id == fileId)) ?? id;
}
