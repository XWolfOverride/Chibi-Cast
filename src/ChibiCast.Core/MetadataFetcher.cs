namespace ChibiCast;

/// <summary>
/// Recorre el catálogo y trae de la fuente las fichas de las películas y series que aún no la tienen, y los títulos y
/// sinopsis de sus episodios. Lo que no se encuentra se vuelve a intentar pasado <c>retry</c>.
/// </summary>
public sealed class MetadataFetcher(
    IMetadataProvider provider, MetadataStore store, TimeSpan? retry = null, TimeSpan? pause = null)
{
    private readonly TimeSpan retry = retry ?? TimeSpan.FromDays(7);
    private readonly TimeSpan pause = pause ?? TimeSpan.FromMilliseconds(150);

    public sealed record Report(int Movies, int Shows, int Episodes, int Misses, int Credits = 0);

    public async Task<Report> RunAsync(Snapshot snapshot, CancellationToken ct = default)
    {
        int movies = 0, shows = 0, episodes = 0, misses = 0, sinceSave = 0;

        async Task Tick()
        {
            if (++sinceSave >= 10) { store.Save(); sinceSave = 0; }
            if (pause > TimeSpan.Zero) await Task.Delay(pause, ct).ConfigureAwait(false);
        }

        foreach (var m in snapshot.Movies)
        {
            ct.ThrowIfCancellationRequested();
            if (!store.NeedsLookup(m.Id, retry)) continue;
            var found = await FindAsync(false, m.Title, m.Year, IsAnime(snapshot, m.LibraryId), ct).ConfigureAwait(false);
            var meta = found is null ? null : await provider.GetMovieAsync(found.Candidate.Id, ct).ConfigureAwait(false);
            if (meta is null) { store.MarkTried(m.Id); misses++; }
            else { store.SetWork(m.Id, meta with { Confidence = found!.Confidence }); movies++; }
            await Tick().ConfigureAwait(false);
        }

        foreach (var s in snapshot.Shows)
        {
            ct.ThrowIfCancellationRequested();
            if (store.NeedsLookup(s.Id, retry))
            {
                var found = await FindAsync(true, s.Title, s.Year, IsAnime(snapshot, s.LibraryId), ct).ConfigureAwait(false);
                var meta = found is null ? null : await provider.GetShowAsync(found.Candidate.Id, ct).ConfigureAwait(false);
                if (meta is null) { store.MarkTried(s.Id); misses++; }
                else { store.SetWork(s.Id, meta with { Confidence = found!.Confidence }); shows++; }
                await Tick().ConfigureAwait(false);
            }

            var work = store.Work(s.Id);
            // Una ficha hecha a mano no viene de la fuente: no hay temporadas que pedirle.
            if (work is null || work.Source != provider.Name) continue;
            foreach (var season in snapshot.EpisodesOf(s.Id).GroupBy(e => e.Season))
            {
                var missing = season.Where(e => e.Number > 0 && store.Episode(e.Id) is null).ToList();
                var key = $"season|{s.Id}|{season.Key}";
                if (missing.Count == 0 || store.RecentlyTried(key, retry)) continue;
                ct.ThrowIfCancellationRequested();
                var data = await provider.GetSeasonAsync(work.SourceId, season.Key, ct).ConfigureAwait(false);
                foreach (var e in missing)
                    if (data.TryGetValue(e.Number, out var em)) { store.SetEpisode(e.Id, em); episodes++; }
                store.MarkTried(key);
                await Tick().ConfigureAwait(false);
            }
        }

        // Reparto y equipo: también para las fichas que ya estaban guardadas sin ellos.
        var credits = 0;
        foreach (var (id, show) in snapshot.Movies.Select(m => (m.Id, false)).Concat(snapshot.Shows.Select(s => (s.Id, true))))
        {
            if (store.Work(id) is not { Credits: null } work || work.Source != provider.Name) continue;
            var key = $"credits|{id}";
            if (store.RecentlyTried(key, retry)) continue;
            ct.ThrowIfCancellationRequested();
            Credits? found;
            try { found = await provider.GetCreditsAsync(show, work.SourceId, ct).ConfigureAwait(false); }
            catch (HttpRequestException) { continue; }          // fallo de red: se reintenta en la próxima pasada
            if (found is null) store.MarkTried(key);
            else if (store.SetCredits(id, work.Source, work.SourceId, found)) credits++;
            await Tick().ConfigureAwait(false);
        }

        store.Save();
        return new Report(movies, shows, episodes, misses, credits);
    }

    private static bool IsAnime(Snapshot s, string libraryId) =>
        s.GetLibrary(libraryId)?.Name is { } n && NameGuess.MentionsAnime(n);

    /// <summary>Prueba las variantes de búsqueda hasta dar con una coincidencia fiable; si no, se queda con la primera dudosa.</summary>
    public async Task<MetadataMatcher.Pick?> FindAsync(bool show, string rawTitle, int? year, bool libraryIsAnime, CancellationToken ct)
    {
        MetadataMatcher.Pick? fallback = null;
        var animation = libraryIsAnime || NameGuess.MentionsAnime(rawTitle);
        foreach (var query in NameGuess.Queries(rawTitle))
        {
            var pick = await Once(show, query, year, animation, ct).ConfigureAwait(false);
            if (pick is null) continue;
            if (pick.Confidence == "high") return pick;
            fallback ??= pick;
        }
        return fallback;
    }

    private async Task<MetadataMatcher.Pick?> Once(bool show, string query, int? year, bool animation, CancellationToken ct)
    {
        if (query.Length == 0) return null;
        Task<IReadOnlyList<Candidate>> Search(int? y) =>
            show ? provider.SearchShowAsync(query, y, ct) : provider.SearchMovieAsync(query, y, ct);
        var list = await Search(year).ConfigureAwait(false);
        if (list.Count == 0 && year is not null) list = await Search(null).ConfigureAwait(false);
        var pick = MetadataMatcher.Choose(query, year, list, animation);
        if (pick is not { Confidence: "low" }) return pick;

        // Dudosa: el título buscado puede ser un título alternativo (romaji, otro idioma) de alguno de los primeros.
        foreach (var c in list.Take(3))
        {
            var alternatives = await provider.AlternativeTitlesAsync(show, c.Id, ct).ConfigureAwait(false);
            var check = MetadataMatcher.Choose(query, year,
                alternatives.Select(a => new Candidate(c.Id, a, null, c.Year)).ToList());
            if (check is { Confidence: "high" }) return new MetadataMatcher.Pick(c, "high");
        }
        return pick;
    }
}
