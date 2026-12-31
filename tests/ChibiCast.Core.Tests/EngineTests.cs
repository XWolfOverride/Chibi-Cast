namespace ChibiCast;

public class EngineTests
{
    private static Library Lib(TempDir t, string sub, LibraryKind kind) => T.Lib(t, sub, kind);

    [Fact]
    public async Task Rescan_PublishesNewSnapshot_AndSeesChanges()
    {
        using var t = new TempDir();
        t.File("pelis/A (2000).mkv", "a");
        var engine = new CatalogEngine(options: T.Options());
        var libs = new[] { Lib(t, "pelis", LibraryKind.Movies) };

        var before = engine.Current;
        await engine.RescanAsync(libs);
        Assert.Same(Snapshot.Empty, before);
        Assert.Single(engine.Current.Movies);

        var old = engine.Current;
        t.File("pelis/B (2001).mkv", "b");
        await engine.RescanAsync();                      // reutiliza las bibliotecas vigentes
        Assert.Equal(2, engine.Current.Movies.Count);
        Assert.Single(old.Movies);                       // la instantánea anterior no cambió
    }

    [Fact]
    public async Task Store_RoundTripsThroughJson()
    {
        using var t = new TempDir();
        t.File("pelis/A (2000).mkv", "abc");
        t.File("musica/Art/Alb (2001)/01 - Pista.mp3", "pista");
        t.File("series/S/Season 01/S S01E01 Uno.mkv", "uno");
        var store = System.IO.Path.Combine(t.Path, "datos", "catalogo.json");
        var libs = new[]
        {
            Lib(t, "pelis", LibraryKind.Movies),
            Lib(t, "musica", LibraryKind.Music),
            Lib(t, "series", LibraryKind.Series),
        };

        var first = new CatalogEngine(store);
        await first.RescanAsync(libs);
        await first.EditAsync(d => CatalogEdits.SetExternal(d, d.Movies[0].Id, "tmdb", "603"));
        Assert.True(File.Exists(store));

        var second = new CatalogEngine(store);
        Assert.True(second.Load());
        Assert.Equal(CatalogStore.ToJson(first.Current.Data), CatalogStore.ToJson(second.Current.Data));
        Assert.Equal("603", second.Current.Movies[0].External["tmdb"]);
        Assert.NotEmpty(second.Current.Search("pista"));
        Assert.Contains("\"kind\":\"Movies\"", File.ReadAllText(store));
    }

    [Fact]
    public async Task EditsAndIdentities_SurviveRestartAndRescan()
    {
        using var t = new TempDir();
        t.File("pelis/A (2000).mkv", "abc");
        var store = System.IO.Path.Combine(t.Path, "c.json");
        var libs = new[] { Lib(t, "pelis", LibraryKind.Movies) };
        var first = new CatalogEngine(store);
        await first.RescanAsync(libs);
        var id = first.Current.Movies[0].Id;
        await first.EditAsync(d => CatalogEdits.SetExternal(d, id, "tvdb", "7"));

        T.Move(t, "pelis/A (2000).mkv", "pelis/Nueva/Cosa.mkv");
        var second = new CatalogEngine(store);
        second.Load();
        await second.RescanAsync();

        var movie = Assert.Single(second.Current.Movies);
        Assert.Equal(id, movie.Id);
        Assert.Equal("7", movie.External["tvdb"]);
    }

    [Fact]
    public void Load_WithoutFileOrInMemory_ReturnsFalse()
    {
        using var t = new TempDir();
        Assert.False(new CatalogEngine().Load());
        Assert.False(new CatalogEngine(System.IO.Path.Combine(t.Path, "no.json")).Load());
    }

    [Fact]
    public async Task CorruptStore_FallsBackToBackup_ThenToNothing()
    {
        using var t = new TempDir();
        t.File("pelis/A (2000).mkv", "a");
        var store = System.IO.Path.Combine(t.Path, "catalogo.json");
        var engine = new CatalogEngine(store);
        var libs = new[] { Lib(t, "pelis", LibraryKind.Movies) };

        await engine.RescanAsync(libs);
        t.File("pelis/B (2001).mkv", "b");
        await engine.RescanAsync(libs);                  // la segunda vez deja la primera en .bak
        Assert.True(File.Exists(store + ".bak"));

        File.WriteAllText(store, "{ esto no es json");
        var recovered = new CatalogEngine(store);
        Assert.True(recovered.Load());
        Assert.Single(recovered.Current.Movies);          // vuelve de la copia (la anterior)

        File.WriteAllText(store + ".bak", "tampoco");
        Assert.False(new CatalogEngine(store).Load());
    }

    [Fact]
    public void Store_RejectsOtherVersions()
    {
        using var t = new TempDir();
        var path = System.IO.Path.Combine(t.Path, "c.json");
        CatalogStore.Save(CatalogData.Empty with { Version = 1 }, path);
        Assert.Null(CatalogStore.TryLoad(path));
    }

    [Fact]
    public async Task ConcurrentRescans_AreSerialisedAndLeaveConsistentState()
    {
        using var t = new TempDir();
        for (var i = 0; i < 20; i++) t.File($"pelis/Peli {i:00} (2000).mkv", $"contenido {i}");
        var store = System.IO.Path.Combine(t.Path, "c.json");
        var engine = new CatalogEngine(store);
        var libs = new[] { Lib(t, "pelis", LibraryKind.Movies) };

        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => engine.RescanAsync(libs)));

        Assert.Equal(20, engine.Current.Movies.Count);
        Assert.Equal(20, engine.Current.Data.Files.Select(f => f.Id).Distinct().Count());
        Assert.Equal(20, CatalogStore.TryLoad(store)!.Movies.Count);
    }

    [Fact]
    public async Task HashPending_FillsFullHashesOnce()
    {
        using var t = new TempDir();
        t.File("pelis/A (2000).mkv", "uno");
        t.File("pelis/B (2001).mkv", "dos");
        var engine = new CatalogEngine(options: T.Options());
        await engine.RescanAsync([Lib(t, "pelis", LibraryKind.Movies)]);

        Assert.Equal(2, await engine.HashPendingAsync());
        Assert.All(engine.Current.Data.Files, f => Assert.Equal(40, f.Sha1!.Length));
        Assert.Equal(0, await engine.HashPendingAsync());
    }

    [Fact]
    public async Task HashPending_RespectsMax()
    {
        using var t = new TempDir();
        t.File("pelis/A (2000).mkv", "uno");
        t.File("pelis/B (2001).mkv", "dos");
        var engine = new CatalogEngine(options: T.Options());
        await engine.RescanAsync([Lib(t, "pelis", LibraryKind.Movies)]);

        Assert.Equal(1, await engine.HashPendingAsync(max: 1));
        Assert.Equal(1, await engine.HashPendingAsync());
    }

    [Fact]
    public async Task Edit_WithNoChange_DoesNotPublish()
    {
        using var t = new TempDir();
        t.File("pelis/A (2000).mkv", "uno");
        var engine = new CatalogEngine(options: T.Options());
        await engine.RescanAsync([Lib(t, "pelis", LibraryKind.Movies)]);
        var snap = engine.Current;

        await engine.EditAsync(d => d);

        Assert.Same(snap, engine.Current);
    }
}
