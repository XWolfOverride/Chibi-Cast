namespace ChibiCast;

public class MetadataTests
{
    [Theory]
    [InlineData("Cuentos de Terramar [DVDrip] [spanish] [AnimeHD]", "Cuentos de Terramar")]
    [InlineData("Gremlins 2.(DVDRip.Divx.Spanish).www.lokotorrents.com", "Gremlins 2")]
    [InlineData("The imitation game (Descifrando enigma) (HDRip) (Elitetorrent.net)", "The imitation game (Descifrando enigma)")]
    [InlineData("Evangelion 1.0 You Are [Not] Alone", "Evangelion 1.0 You Are [Not] Alone")]
    [InlineData("La.lista.de.Schindler.cd1.DVDRip", "La lista de Schindler")]
    [InlineData("Idiocracia.DVD.XviD.MP3.[www.DivxTotaL.com]", "Idiocracia")]
    [InlineData("Un lugar en silencio Día uno CAST", "Un lugar en silencio Día uno CAST")]
    [InlineData("Alien 3", "Alien 3")]
    [InlineData("5.1 AAC", "5.1")]
    [InlineData("5.1 Dolby Digital Plus E-AC-3", "5.1 Dolby Digital Plus E-AC-3")]
    [InlineData("Regreso al Futuro 1 [www.newpct.com][toni32]", "Regreso al Futuro 1")]
    [InlineData("Toy_Story_2 1080p", "Toy Story 2")]
    public void NameGuess_RemovesReleaseNoise(string raw, string expected) => Assert.Equal(expected, NameGuess.Clean(raw));

    [Fact]
    public void NameGuess_NeverReturnsEmptyForTagOnlyNames() => Assert.NotEqual("", NameGuess.Clean("[DVDrip]"));

    private static Candidate C(string id, string title, int? year, string? original = null) => new(id, title, original, year);

    [Fact]
    public void Matcher_PrefersTitleAndYear()
    {
        var list = new[] { C("1", "Crank", 2006), C("2", "Crank: High Voltage", 2009), C("3", "Crank", 1999) };
        var pick = MetadataMatcher.Choose("Crank", 2006, list)!;
        Assert.Equal("1", pick.Candidate.Id);
        Assert.Equal("high", pick.Confidence);
    }

    [Fact]
    public void Matcher_UsesOriginalTitle_AndFallsBackToFirstAsLow()
    {
        var byOriginal = MetadataMatcher.Choose("Shingeki no Kyojin", null,
            [C("9", "Ataque a los Titanes", 2013, original: "進撃の巨人"), C("8", "Shingeki no Kyojin", 2013)]);
        Assert.Equal("8", byOriginal!.Candidate.Id);

        var unknown = MetadataMatcher.Choose("Algo Distinto", null, [C("5", "Attack on Titan", 2013), C("6", "Otra", 2000)]);
        Assert.Equal("5", unknown!.Candidate.Id);
        Assert.Equal("low", unknown.Confidence);
        Assert.Null(MetadataMatcher.Choose("x", null, []));
    }

    [Fact]
    public void NameGuess_UnclosedParenthesis_AndAnimeHint()
    {
        Assert.Equal("Sherlock Holmes", NameGuess.Clean("Sherlock Holmes (anime"));
        Assert.True(NameGuess.MentionsAnime("Sherlock Holmes (anime 1984)"));
        Assert.True(NameGuess.MentionsAnime("Anime"));
        Assert.False(NameGuess.MentionsAnime("Animales fantásticos"));
    }

    [Fact]
    public void NameGuess_Queries_TrimProgressively()
    {
        Assert.Equal(["03 La vida de Brian", "La vida de Brian"], NameGuess.Queries("03 La vida de Brian DivxTotaL").Take(2));
        Assert.Contains("Tu madre se ha comido a mi perro", NameGuess.Queries("Tu madre se ha comido a mi perro (Braindead) - Peter Jackson"));
        Assert.Contains("Star Wars Una Nueva Esperanza", NameGuess.Queries("Star Wars ep4 Una Nueva Esperanza"));
        Assert.Equal("Alien 3", NameGuess.Queries("Alien 3")[0]);
        Assert.Contains("Alien III", NameGuess.Queries("Alien 3"));
        Assert.Contains("Alien³", NameGuess.Queries("Alien 3"));
        Assert.Contains("Rocky 4", NameGuess.Queries("Rocky IV"));
        Assert.Contains("Alien Resurreccion", NameGuess.Queries("Alien IV, Resurreccion"));
        Assert.Contains("KUNG FURY", NameGuess.Queries("KUNG FURY Official Movie [HD] - from YouTube"));
        Assert.Contains("Toy Story 3", NameGuess.Queries("ToyStory3M1080 www newpct com"));
        Assert.Equal("Perfect blue", NameGuess.Clean("Perfect blue.HDrip"));
        Assert.Equal("La lista de Schindler", NameGuess.Clean("La.lista.de.Schindler.cd1.avi"));
        Assert.Equal("La Tumba de las Luciernagas", NameGuess.Clean("BDRip] La Tumba de las Luciernagas [Cast-Lat-Jap]"));
        Assert.Contains("Clerks", NameGuess.Queries("Clerks 01"));
        Assert.Contains("Attraction", NameGuess.Queries("Pritiazhenie (Attraction)"));
        Assert.Contains("Depredador", NameGuess.Queries("Depredador [Reparado] by JAVI0210 [DivxTOTAL]"));
        Assert.Equal("Evangelion 2.22", NameGuess.Clean("Evangelion 2.22"));
    }

    [Fact]
    public void Matcher_Doubtful_PrefersTheMostVotedOfTheSameYear()
    {
        var list = new[]
        {
            new Candidate("1", "More Animated Worker and Parasite", null, 2019, false, 1),
            new Candidate("496243", "Parásitos", "기생충", 2019, false, 22059),
            new Candidate("48311", "Parásito", "Parasite", 1982, false, 93),
        };
        var pick = MetadataMatcher.Choose("Zzz", 2019, list)!;
        Assert.Equal(("496243", "low"), (pick.Candidate.Id, pick.Confidence));
    }

    [Fact]
    public void Matcher_AnimationHint_BreaksTiesBetweenNamesakes()
    {
        var list = new[]
        {
            new Candidate("799", "Las aventuras de Sherlock Holmes", "Sherlock Holmes", 1984, false),
            new Candidate("21296", "Sherlock Holmes", "名探偵ホームズ", 1984, true),
        };
        Assert.Equal("21296", MetadataMatcher.Choose("Sherlock Holmes", 1984, list, preferAnimation: true)!.Candidate.Id);
        Assert.Equal("799", MetadataMatcher.Choose("Sherlock Holmes", 1984, list, preferAnimation: false)!.Candidate.Id);
    }

    private sealed class SherlockProvider : IMetadataProvider
    {
        public string Name => "fake";
        public List<string> Queries { get; } = [];
        public Task<IReadOnlyList<Candidate>> SearchMovieAsync(string t, int? y, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Candidate>>([]);
        public Task<WorkMeta?> GetMovieAsync(string id, CancellationToken ct = default) => Task.FromResult<WorkMeta?>(null);

        public Task<IReadOnlyList<Candidate>> SearchShowAsync(string title, int? year, CancellationToken ct = default)
        {
            Queries.Add(title);
            IReadOnlyList<Candidate> r = title == "Sherlock Holmes"
                ? [new Candidate("799", "Las aventuras de Sherlock Holmes", "Sherlock Holmes", 1984),
                   new Candidate("21296", "Sherlock Holmes", "名探偵ホームズ", 1984, true)]
                : [];
            return Task.FromResult(r);
        }

        public Task<WorkMeta?> GetShowAsync(string id, CancellationToken ct = default) =>
            Task.FromResult<WorkMeta?>(new WorkMeta("fake", id, id == "21296" ? "Sherlock Holmes" : "Las aventuras", null, 1984,
                null, null, [], null, null, null, "high", DateTime.UtcNow));

        public Task<IReadOnlyList<string>> AlternativeTitlesAsync(bool show, string id, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyDictionary<int, EpisodeMeta>> GetSeasonAsync(string s, int n, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<int, EpisodeMeta>>(new Dictionary<int, EpisodeMeta>());
    }

    [Fact]
    public async Task Fetcher_FindsAShowWhoseFolderHasAnUnclosedParenthesis_PreferringAnimationInAnAnimeLibrary()
    {
        using var t = new TempDir();
        t.File("anime/Sherlock Holmes (anime 1984)/Serlock_Holmes_1x01_Las_Cuatro_Firmas.avi", "1");
        var engine = new CatalogEngine(options: T.Options());
        await engine.RescanAsync([new Library("anime", "Anime", LibraryKind.Series, Path.Combine(t.Path, "anime"))]);
        var show = engine.Current.Shows.Single();
        Assert.Equal("Sherlock Holmes (anime", show.Title);               // así lo dejó el lector de años

        var provider = new SherlockProvider();
        var store = new MetadataStore();
        await new MetadataFetcher(provider, store, pause: TimeSpan.Zero).RunAsync(engine.Current);

        Assert.Equal("21296", store.Work(show.Id)!.SourceId);
        Assert.Equal("high", store.Work(show.Id)!.Confidence);
    }

    private sealed class FakeProvider : IMetadataProvider
    {
        public string Name => "fake";
        public int Searches, Seasons;

        public Task<IReadOnlyList<Candidate>> SearchMovieAsync(string title, int? year, CancellationToken ct = default)
        {
            Searches++;
            IReadOnlyList<Candidate> r = title == "Matrix" ? [new Candidate("603", "Matrix", null, 1999)] : [];
            return Task.FromResult(r);
        }

        public Task<WorkMeta?> GetMovieAsync(string id, CancellationToken ct = default) =>
            Task.FromResult<WorkMeta?>(new WorkMeta("fake", id, "Matrix", "The Matrix", 1999, "Sinopsis", 8.2, ["Acción"], 136,
                "/p.jpg", "/b.jpg", "high", DateTime.UtcNow));

        public Task<IReadOnlyList<Candidate>> SearchShowAsync(string title, int? year, CancellationToken ct = default)
        {
            IReadOnlyList<Candidate> r = title == "The Mandalorian" ? [new Candidate("82856", "The Mandalorian", null, 2019)] : [];
            return Task.FromResult(r);
        }

        public Task<WorkMeta?> GetShowAsync(string id, CancellationToken ct = default) =>
            Task.FromResult<WorkMeta?>(new WorkMeta("fake", id, "The Mandalorian", null, 2019, "Un cazarrecompensas", 8.5, [], 40,
                "/m.jpg", null, "high", DateTime.UtcNow));

        public Task<IReadOnlyList<string>> AlternativeTitlesAsync(bool show, string id, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);

        public int CreditCalls;

        /// <summary>Solo la película conoce su reparto; la serie «no existe» para la fuente.</summary>
        public Task<Credits?> GetCreditsAsync(bool show, string id, CancellationToken ct = default)
        {
            CreditCalls++;
            Credits? c = show ? null : new Credits([new Person("Keanu Reeves", "Neo", "/k.jpg")], [new Person("Lana Wachowski", "Director")],
                [new Person("Joel Silver", "Producer")], []);
            return Task.FromResult(c);
        }

        public Task<IReadOnlyDictionary<int, EpisodeMeta>> GetSeasonAsync(string showId, int season, CancellationToken ct = default)
        {
            Seasons++;
            IReadOnlyDictionary<int, EpisodeMeta> r = new Dictionary<int, EpisodeMeta>
            {
                [1] = new("El Mandaloriano", "Sinopsis 1", 39, null), [2] = new("El niño", null, 32, null),
            };
            return Task.FromResult(r);
        }
    }

    [Fact]
    public async Task Fetcher_BackfillsCreditsOnStoredCards_OnceAndNeverOnManualOnes()
    {
        using var t = new TempDir();
        t.File("pelis/Matrix (1999).mkv", "m");
        t.File("series/TheMandalorian/The Mandalorian 1x01.mkv", "1");
        t.File("pelis/Mia (2000).mkv", "mia");
        var engine = new CatalogEngine(options: T.Options());
        await engine.RescanAsync([T.Lib(t, "pelis", LibraryKind.Movies), T.Lib(t, "series", LibraryKind.Series)]);
        var snap = engine.Current;
        var matrix = snap.Movies.Single(m => m.Title == "Matrix");
        var mia = snap.Movies.Single(m => m.Title == "Mia");
        var show = snap.Shows.Single();

        var store = new MetadataStore();
        // Fichas guardadas antes de existir el reparto (Credits = null) y una hecha a mano.
        store.SetWork(matrix.Id, new WorkMeta("fake", "603", "Matrix", null, 1999, null, null, [], null, null, null, "high", DateTime.UtcNow));
        store.SetWork(show.Id, new WorkMeta("fake", "82856", "The Mandalorian", null, 2019, null, null, [], null, null, null, "high", DateTime.UtcNow));
        store.SetWork(mia.Id, new WorkMeta("manual", "", "Mía", null, 2000, null, null, [], null, null, null, "manual", DateTime.UtcNow));

        var provider = new FakeProvider();
        var fetcher = new MetadataFetcher(provider, store, pause: TimeSpan.Zero);
        var report = await fetcher.RunAsync(snap);

        Assert.Equal(1, report.Credits);
        var credits = store.Work(matrix.Id)!.Credits!;
        Assert.Equal("Keanu Reeves", credits.Cast[0].Name);
        Assert.Equal("Neo", credits.Cast[0].Role);
        Assert.Equal("Lana Wachowski", credits.Directors.Single().Name);
        Assert.Equal("Joel Silver", credits.Producers.Single().Name);
        Assert.Null(store.Work(show.Id)!.Credits);                  // la fuente no la conoce
        Assert.Null(store.Work(mia.Id)!.Credits);                   // a mano: no se le pide nada
        Assert.Equal(2, provider.CreditCalls);

        await fetcher.RunAsync(snap);                               // ni lo hecho ni lo fallido se repite pronto
        Assert.Equal(2, provider.CreditCalls);
    }

    [Fact]
    public void SetCredits_OnlyAppliesToTheSameWorkOfTheSameSource()
    {
        var store = new MetadataStore();
        store.SetWork("w", new WorkMeta("tmdb", "1", "A", null, null, null, null, [], null, null, null, "high", DateTime.UtcNow));
        var c = new Credits([], [], [], []);
        Assert.False(store.SetCredits("w", "tmdb", "2", c));        // la corrigieron a otra obra mientras tanto
        Assert.False(store.SetCredits("otro", "tmdb", "1", c));
        Assert.True(store.SetCredits("w", "tmdb", "1", c));
        Assert.NotNull(store.Work("w")!.Credits);
    }

    [Fact]
    public async Task Fetcher_FillsMoviesShowsAndEpisodes_AndRetriesMissesOnlyAfterTheDelay()
    {
        using var t = new TempDir();
        t.File("pelis/Matrix (1999).mkv", "m");
        t.File("pelis/Algo raro (2001) [DVDrip].mkv", "x");
        t.File("series/TheMandalorian/The Mandalorian 1x01.mkv", "1");
        t.File("series/TheMandalorian/The Mandalorian 1x02.mkv", "2");
        t.File("series/TheMandalorian/The Mandalorian 1x03.mkv", "3");
        var engine = new CatalogEngine(options: T.Options());
        await engine.RescanAsync([T.Lib(t, "pelis", LibraryKind.Movies), T.Lib(t, "series", LibraryKind.Series)]);
        var snap = engine.Current;

        var provider = new FakeProvider();
        var store = new MetadataStore(Path.Combine(t.Path, "meta", "metadatos.json"));
        var fetcher = new MetadataFetcher(provider, store, pause: TimeSpan.Zero);

        var report = await fetcher.RunAsync(snap);
        Assert.Equal(1, report.Movies);
        Assert.Equal(1, report.Shows);
        Assert.Equal(2, report.Episodes);
        Assert.Equal(1, report.Misses);

        var matrix = snap.Movies.Single(m => m.Title == "Matrix");
        Assert.Equal("The Matrix", store.Work(matrix.Id)!.OriginalTitle);
        var ep = snap.EpisodesOf(snap.Shows.Single().Id).Single(e => e.Number == 1);
        Assert.Equal("El Mandaloriano", store.Episode(ep.Id)!.Title);

        var searches = provider.Searches;
        var again = await fetcher.RunAsync(snap);                    // nada nuevo: no vuelve a buscar ni a pedir temporadas
        Assert.Equal(new MetadataFetcher.Report(0, 0, 0, 0), again);
        Assert.Equal(searches, provider.Searches);
        Assert.Equal(1, provider.Seasons);

        var reloaded = new MetadataStore(Path.Combine(t.Path, "meta", "metadatos.json"));
        reloaded.Load();
        Assert.Equal("The Matrix", reloaded.Work(matrix.Id)!.OriginalTitle);
        Assert.False(reloaded.NeedsLookup(matrix.Id, TimeSpan.FromDays(7)));
        Assert.Contains(reloaded.AllWorks(), w => w.Meta.Title == "The Mandalorian");
    }
}
