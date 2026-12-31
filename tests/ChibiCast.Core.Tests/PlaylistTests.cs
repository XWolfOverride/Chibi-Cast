namespace ChibiCast;

public class SmartPlaylistTests
{
    /// <summary>Cuatro pistas con etiquetas conocidas: Rock 1991, Rock 2005, Pop 2005 y una sin género ni año.</summary>
    private static (Snapshot S, Dictionary<string, string> Ids) Library(TempDir t)
    {
        var tags = new FakeTags();
        tags.ByContent["a"] = new TrackTags("Alfa", "Los Uno", null, "Primero", 1991, "Rock", null, 1);
        tags.ByContent["b"] = new TrackTags("Beta", "Los Uno", null, "Segundo", 2005, "Rock", null, 1);
        tags.ByContent["c"] = new TrackTags("Gamma", "Dúo Dos", null, "Tercero", 2005, "Pop", null, 1);
        t.File("m/Los Uno/Primero/01 Alfa.mp3", "a");
        t.File("m/Los Uno/Segundo/01 Beta.mp3", "b");
        t.File("m/Dúo Dos/Tercero/01 Gamma.mp3", "c");
        t.File("m/Suelto/Delta.mp3", "d");
        var data = T.Scan(t, [T.Lib(t, "m", LibraryKind.Music, "musica")], options: T.Options(tags: tags));
        var s = new Snapshot(data);
        return (s, s.Tracks.ToDictionary(x => x.Title, x => x.Id));
    }

    private static SmartRules R(string match, params Rule[] rules) => new(match, rules);

    private static List<string> Titles(Snapshot s, SmartRules r, Func<string, int>? rating = null) =>
        SmartPlaylist.Evaluate(s, r, rating ?? (_ => 0)).Select(x => x.Title).ToList();

    [Fact]
    public void TextRules_AreAccentAndCaseInsensitive()
    {
        using var t = new TempDir();
        var (s, _) = Library(t);
        Assert.Equal(["Gamma"], Titles(s, R("all", new Rule("artist", "contains", "DUO"))));
        Assert.Equal(["Alfa", "Beta"], Titles(s, R("all", new Rule("artist", "equals", "los uno"))));
        Assert.Equal(["Alfa"], Titles(s, R("all", new Rule("album", "startswith", "prim"))));
        Assert.Equal(["Gamma", "Delta"], Titles(s, R("all", new Rule("genre", "notequals", "rock"))).OrderBy(x => x == "Delta").ToList());
    }

    [Fact]
    public void AllVersusAny()
    {
        using var t = new TempDir();
        var (s, _) = Library(t);
        var rules = new Rule[] { new Rule("genre", "equals", "Rock"), new Rule("year", "gt", "2000") };
        Assert.Equal(["Beta"], Titles(s, R("all", rules)));
        Assert.Equal(["Alfa", "Beta", "Gamma"], Titles(s, R("any", rules)).Order().ToList());
    }

    [Fact]
    public void NumericRules_OnYear_TrackWithoutYearOnlyMatchesNotEqual()
    {
        using var t = new TempDir();
        var (s, _) = Library(t);
        Assert.Equal(["Alfa"], Titles(s, R("all", new Rule("year", "lt", "2000"))));
        Assert.DoesNotContain("Delta", Titles(s, R("all", new Rule("year", "ge", "0"))));
        Assert.Contains("Delta", Titles(s, R("all", new Rule("year", "ne", "2005"))));
    }

    [Fact]
    public void RatingRules_UseTheViewersRatings()
    {
        using var t = new TempDir();
        var (s, ids) = Library(t);
        int Mine(string id) => id == ids["Alfa"] ? 5 : id == ids["Gamma"] ? 3 : 0;
        Assert.Equal(["Alfa"], Titles(s, R("all", new Rule("rating", "ge", "4")), Mine));
        Assert.Equal(["Beta", "Delta"], Titles(s, R("all", new Rule("rating", "eq", "0")), Mine).Order().ToList());   // sin valorar
        Assert.Empty(Titles(s, R("all", new Rule("rating", "ge", "4"))));                                             // otro usuario: nada
    }

    [Fact]
    public void SortAndLimit()
    {
        using var t = new TempDir();
        var (s, ids) = Library(t);
        var all = new Rule("year", "ne", "0");
        Assert.Equal(["Gamma", "Beta"], Titles(s, new SmartRules("all", [all], "title", 4)).Where(x => x is "Gamma" or "Beta").Reverse().ToList());
        Assert.Equal(["Alfa", "Gamma", "Beta"], Titles(s, new SmartRules("all", [new Rule("year", "gt", "0")], "year")).ToList());   // empate de año: orden de biblioteca
        Assert.Equal(2, Titles(s, new SmartRules("all", [all], "artist", 2)).Count);
        var best = Titles(s, new SmartRules("all", [all], "rating", 1), id => id == ids["Gamma"] ? 5 : 1);
        Assert.Equal(["Gamma"], best);
        Assert.Equal(4, Titles(s, new SmartRules("all", [all], "random")).Count);
    }

    [Theory]
    [InlineData("all", "title", "contains", "x", null)]
    [InlineData("any", "year", "ge", "1990", null)]
    [InlineData("all", "rating", "eq", "5", null)]
    [InlineData("none", "title", "contains", "x", "match")]
    [InlineData("all", "colour", "contains", "x", "field")]
    [InlineData("all", "title", "gt", "x", "op")]
    [InlineData("all", "year", "contains", "1", "op")]
    [InlineData("all", "year", "eq", "dos mil", "value")]
    [InlineData("all", "rating", "eq", "6", "value")]
    public void Validate(string match, string field, string op, string value, string? error) =>
        Assert.Equal(error, SmartPlaylist.Validate(new SmartRules(match, [new Rule(field, op, value)])));

    [Fact]
    public void Validate_RejectsEmptyOrHugeRuleSets_BadSortAndLimit()
    {
        var ok = new Rule("title", "contains", "x");
        Assert.Equal("rules", SmartPlaylist.Validate(new SmartRules("all", [])));
        Assert.Equal("rules", SmartPlaylist.Validate(new SmartRules("all", Enumerable.Repeat(ok, 21).ToList())));
        Assert.Equal("sort", SmartPlaylist.Validate(new SmartRules("all", [ok], "nope")));
        Assert.Equal("limit", SmartPlaylist.Validate(new SmartRules("all", [ok], "title", 0)));
        Assert.Equal("value", SmartPlaylist.Validate(new SmartRules("all", [ok with { Value = new string('x', 201) }])));
        Assert.Equal("rules", SmartPlaylist.Validate(null));
    }
}

public class UserStoreTests
{
    [Fact]
    public void Ratings_ArePerUser_AndZeroClearsThem()
    {
        var store = new UserStore();
        store.SetRating("ana", "t1", 4);
        store.SetRating("beto", "t1", 2);
        Assert.Equal((4, 2, 0), (store.Rating("ana", "t1"), store.Rating("beto", "t1"), store.Rating("ana", "otra")));
        store.SetRating("ana", "t1", 0);
        Assert.Equal(0, store.Rating("ana", "t1"));
        Assert.Throws<ArgumentOutOfRangeException>(() => store.SetRating("ana", "t1", 6));
        Assert.Throws<ArgumentOutOfRangeException>(() => store.SetRating("ana", "t1", -1));
    }

    [Fact]
    public void Playlists_OnlyTheOwnerWrites_AndSharingGivesReadAccess()
    {
        var store = new UserStore();
        store.Touch("ana", "Ana"); store.Touch("beto", "Beto");
        var p = store.Create("ana", "Coche", null, ["t1", "t2"]);

        Assert.Null(store.Find("beto", p.Id));                                    // aún no es suya ni se la han compartido
        Assert.Null(store.Update("beto", p.Id, x => x with { Name = "Robada" }));
        Assert.False(store.Delete("beto", p.Id));

        store.Update("ana", p.Id, x => x with { SharedWith = ["beto"] });
        var seen = store.Find("beto", p.Id);
        Assert.Equal(("ana", "Ana", "Coche"), (seen!.Value.OwnerId, seen.Value.OwnerName, seen.Value.Playlist.Name));
        Assert.Equal(["Coche"], store.SharedWith("beto").Select(x => x.Playlist.Name));
        Assert.Empty(store.SharedWith("ana"));
        Assert.Empty(store.Playlists("beto"));
        Assert.Equal(p.Id, store.Update("ana", p.Id, x => x with { Id = "otro" })!.Id);       // el id no se cambia

        Assert.True(store.Delete("ana", p.Id));
        Assert.Null(store.Find("beto", p.Id));
    }

    [Fact]
    public void Persistence_RoundTrips_EverythingIncludingSmartRules()
    {
        using var t = new TempDir();
        var file = System.IO.Path.Combine(t.Path, "usuarios.json");
        var a = new UserStore(file);
        a.Touch("ana", "Ana");
        a.SetRating("ana", "t1", 5);
        var smart = new SmartRules("any", [new Rule("genre", "equals", "Rock"), new Rule("rating", "ge", "4")], "random", 50);
        var smartList = a.Create("ana", "Rock y favoritas", smart);
        a.Create("ana", "Manual", null, ["t1", "t1", "t2"]);                           // se admiten repetidas

        var b = new UserStore(file);
        b.Load();
        Assert.Equal(5, b.Rating("ana", "t1"));
        Assert.Equal("Ana", b.NameOf("ana"));
        var back = b.Find("ana", smartList.Id)!.Value.Playlist;
        Assert.Equal(smart.Rules, back.Smart!.Rules);
        Assert.Equal(("random", 50, "any"), (back.Smart.Sort, back.Smart.Limit, back.Smart.Match));
        Assert.Equal(["t1", "t1", "t2"], b.Playlists("ana").Single(p => p.Name == "Manual").Tracks);
        Assert.False(File.Exists(file + ".tmp"));
    }

    [Fact]
    public void Touch_RegistersUsersAndKeepsTheLastNameWithoutBlankingIt()
    {
        var store = new UserStore();
        store.Touch("ana", "Ana");
        store.Touch("ana", null);
        Assert.Equal("Ana", store.NameOf("ana"));
        store.Touch("ana", "Ana M.");
        Assert.Equal(["Ana M."], store.Users().Select(u => u.Name));
        Assert.True(store.Knows("ana"));
        Assert.False(store.Knows("fantasma"));
    }
}

public class LibraryAccessTests
{
    [Fact]
    public void WithoutEntry_EveryoneSees_AndAdminsSeeEverything()
    {
        var a = new LibraryAccess();
        Assert.True(a.Allowed("musica", "ana", false));
        a.Set("privada", "ana", false, []);
        Assert.False(a.Allowed("privada", "beto", false));
        Assert.True(a.Allowed("privada", "beto", true));
    }

    [Fact]
    public void OwnerAndSharedUsersSee_OthersDoNot_OpenIsForAll()
    {
        var a = new LibraryAccess();
        a.Set("lib", "ana", false, ["beto", "ana"]);                       // el dueño no se repite en la lista
        Assert.Equal(["beto"], a.Get("lib")!.Users);
        Assert.True(a.Allowed("lib", "ana", false));
        Assert.True(a.Allowed("lib", "beto", false));
        Assert.False(a.Allowed("lib", "carla", false));
        Assert.True(a.IsOwner("lib", "ana"));
        Assert.False(a.IsOwner("lib", "beto"));

        a.Set("lib", "ana", true, []);
        Assert.True(a.Allowed("lib", "carla", false));
    }

    [Fact]
    public void SharedChange_KeepsOwnerAndOpenFlag_AndNeedsAnEntry()
    {
        var a = new LibraryAccess();
        Assert.False(a.SetShared("nada", ["beto"]));
        a.Set("lib", "ana", false, []);
        Assert.True(a.SetShared("lib", ["beto", "beto", "ana"]));
        var e = a.Get("lib")!;
        Assert.Equal(("ana", false), (e.OwnerId, e.Everyone));
        Assert.Equal(["beto"], e.Users);
    }

    [Fact]
    public void Persistence_RoundTrips()
    {
        using var t = new TempDir();
        var file = System.IO.Path.Combine(t.Path, "bibliotecas.json");
        new LibraryAccess(file).Set("lib", "ana", false, ["beto"]);
        var b = new LibraryAccess(file);
        b.Load();
        Assert.Equal(("ana", false), (b.Get("lib")!.OwnerId, b.Get("lib")!.Everyone));
        Assert.Equal(["beto"], b.Get("lib")!.Users);
    }
}

public class RestrictedViewTests
{
    [Fact]
    public async Task View_HidesWorksTracksAndShowsOfOtherLibraries_AndIsCached()
    {
        using var t = new TempDir();
        t.File("pelis/Alien (1979).mkv", "a");
        t.File("otras/Heat (1995).mkv", "b");
        t.File("musica/Autor/Disco/01 Tema.mp3", "c");
        t.File("series/Dark/Season 1/Dark S01E01.mkv", "d");
        var libs = new[] { T.Lib(t, "pelis", LibraryKind.Movies, "pelis"), T.Lib(t, "otras", LibraryKind.Movies, "otras"),
            T.Lib(t, "musica", LibraryKind.Music, "musica"), T.Lib(t, "series", LibraryKind.Series, "series") };
        var engine = new CatalogEngine(null, T.Options());
        await engine.RescanAsync(libs);

        Assert.Equal(2, engine.Current.Movies.Count);
        var mine = engine.View(new HashSet<string> { "pelis", "musica" });
        Assert.Equal(["Alien"], mine.Movies.Select(m => m.Title));
        Assert.Single(mine.Tracks);
        Assert.Empty(mine.Shows);
        Assert.Equal(["musica", "pelis"], mine.Libraries.Select(l => l.Id).Order());
        Assert.Null(mine.GetMovie(engine.Current.Movies.First(m => m.Title == "Heat").Id));   // ni por id
        Assert.Empty(mine.Search("heat"));

        Assert.Same(mine, engine.View(new HashSet<string> { "musica", "pelis" }));            // mismo conjunto = misma vista
        Assert.Same(engine.Current, engine.View(null));                                        // null = todo
        Assert.Empty(engine.View(new HashSet<string>()).Movies);

        await engine.RescanAsync(libs);                                                       // un catálogo nuevo descarta las vistas
        Assert.NotSame(mine, engine.View(new HashSet<string> { "pelis", "musica" }));
    }
}
