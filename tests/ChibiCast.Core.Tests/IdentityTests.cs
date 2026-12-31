namespace ChibiCast;

public class IdentityTests
{
    private static Library[] Movies(TempDir t) => [T.Lib(t, "pelis", LibraryKind.Movies)];

    [Fact]
    public void MovedFile_KeepsIdentityAndWork()
    {
        using var t = new TempDir();
        t.File("pelis/Peli (2000).mkv", "contenido de la película");
        var before = T.Scan(t, Movies(t));
        var file = Assert.Single(before.Files);

        T.Move(t, "pelis/Peli (2000).mkv", "pelis/Colección/Otro nombre.mkv");
        var after = T.Scan(t, Movies(t), before);

        var moved = Assert.Single(after.Files);
        Assert.Equal(file.Id, moved.Id);
        Assert.Equal(file.WorkId, moved.WorkId);
        Assert.Equal("Colección/Otro nombre.mkv", moved.RelPath);
        var movie = Assert.Single(after.Movies);
        Assert.Equal("Peli", movie.Title);           // el vínculo guardado manda; el nombre nuevo no se vuelve a leer
        Assert.Equal(file.WorkId, movie.Id);
    }

    [Fact]
    public void MovedFile_KeepsUserLinksAndCorrections()
    {
        using var t = new TempDir();
        t.File("pelis/Peli (2000).mkv", "contenido");
        var data = T.Scan(t, Movies(t));
        var id = data.Movies[0].Id;
        data = CatalogEdits.SetExternal(data, id, "tvdb", "12345");

        T.Move(t, "pelis/Peli (2000).mkv", "pelis/Nueva carpeta/x.mkv");
        data = T.Scan(t, Movies(t), data);

        Assert.Equal("12345", Assert.Single(data.Movies).External["tvdb"]);
    }

    [Fact]
    public void MovedBetweenLibraries_KeepsIdentity()
    {
        using var t = new TempDir();
        t.File("a/Peli (2000).mkv", "contenido");
        t.Dir("b");
        var libs = new[] { T.Lib(t, "a", LibraryKind.Movies), T.Lib(t, "b", LibraryKind.Movies) };
        var before = T.Scan(t, libs);

        T.Move(t, "a/Peli (2000).mkv", "b/Peli (2000).mkv");
        var after = T.Scan(t, libs, before);

        var f = Assert.Single(after.Files);
        Assert.Equal(before.Files[0].Id, f.Id);
        Assert.Equal("b", f.LibraryId);
    }

    [Fact]
    public void DifferentContentAtNewPath_IsANewFile()
    {
        using var t = new TempDir();
        t.File("pelis/Peli (2000).mkv", "AAAA");
        var before = T.Scan(t, Movies(t));

        T.Delete(t, "pelis/Peli (2000).mkv");
        t.File("pelis/Otra (2001).mkv", "BBBB");          // mismo tamaño, otro contenido
        var after = T.Scan(t, Movies(t), before);

        Assert.Equal(2, after.Files.Count);
        var present = after.Files.Single(f => f.IsPresent);
        Assert.NotEqual(before.Files[0].Id, present.Id);
        Assert.False(after.Files.Single(f => f.Id == before.Files[0].Id).IsPresent);
    }

    [Fact]
    public async Task SameStartButDifferentTail_IsToldApartByTheFullHash()
    {
        using var t = new TempDir();
        var head = new string('x', FileHasher.QuickBytes + 10);
        t.File("pelis/Peli (2000).mkv", head + "COLA UNO");
        var engine = new CatalogEngine(options: T.Options());
        var libs = Movies(t);
        await engine.RescanAsync(libs);
        Assert.Equal(1, await engine.HashPendingAsync());          // ahora el original tiene SHA-1

        T.Delete(t, "pelis/Peli (2000).mkv");
        t.File("pelis/Distinta (2001).mkv", head + "COLA DOS");     // mismo tamaño y mismo primer MiB
        await engine.RescanAsync();

        var present = engine.Current.Data.Files.Single(f => f.IsPresent);
        Assert.NotEqual(engine.Current.Data.Files.Single(f => !f.IsPresent).Id, present.Id);
    }

    [Fact]
    public async Task MovedLargeFile_IsRecognisedWithFullHashAvailable()
    {
        using var t = new TempDir();
        var content = new string('y', FileHasher.QuickBytes + 500);
        t.File("pelis/Peli (2000).mkv", content);
        var engine = new CatalogEngine(options: T.Options());
        await engine.RescanAsync(Movies(t));
        await engine.HashPendingAsync();
        var id = engine.Current.Data.Files[0].Id;

        T.Move(t, "pelis/Peli (2000).mkv", "pelis/Carpeta/Peli.mkv");
        await engine.RescanAsync();

        var f = Assert.Single(engine.Current.Data.Files);
        Assert.Equal(id, f.Id);
        Assert.NotNull(f.Sha1);
    }

    [Fact]
    public void VanishedFile_BecomesMissingAndHidden_ThenRevives()
    {
        using var t = new TempDir();
        t.File("pelis/Peli (2000).mkv", "contenido");
        var before = T.Scan(t, Movies(t));
        var fullPath = System.IO.Path.Combine(t.Path, "pelis", "Peli (2000).mkv");
        var bytes = File.ReadAllBytes(fullPath);

        T.Delete(t, "pelis/Peli (2000).mkv");
        var gone = T.Scan(t, Movies(t), before);
        Assert.Equal(T.Now, Assert.Single(gone.Files).MissingSinceUtc);
        Assert.Empty(new Snapshot(gone).Movies);                    // se oculta
        Assert.Single(gone.Movies);                                 // pero la obra se conserva

        File.WriteAllBytes(fullPath, bytes);
        var back = T.Scan(t, Movies(t), gone, now: T.Now.AddDays(1));
        var f = Assert.Single(back.Files);
        Assert.Equal(before.Files[0].Id, f.Id);
        Assert.True(f.IsPresent);
        Assert.Single(new Snapshot(back).Movies);
    }

    [Fact]
    public void MissingFile_IsDroppedAfterRetention_WithItsWork()
    {
        using var t = new TempDir();
        t.File("pelis/Peli (2000).mkv", "contenido");
        var before = T.Scan(t, Movies(t));
        T.Delete(t, "pelis/Peli (2000).mkv");
        var gone = T.Scan(t, Movies(t), before);

        var kept = T.Scan(t, Movies(t), gone, now: T.Now.AddDays(29));
        var dropped = T.Scan(t, Movies(t), gone, now: T.Now.AddDays(31));

        Assert.Single(kept.Files);
        Assert.Empty(dropped.Files);
        Assert.Empty(dropped.Movies);
    }

    [Fact]
    public void UnavailableLibrary_KeepsItsData()
    {
        using var t = new TempDir();
        t.File("pelis/Peli (2000).mkv", "contenido");
        var libs = Movies(t);
        var before = T.Scan(t, libs);

        Directory.Move(System.IO.Path.Combine(t.Path, "pelis"), System.IO.Path.Combine(t.Path, "desmontado"));
        var r = LibraryScanner.Scan(libs, before, T.Now.AddDays(90), T.Options());

        Assert.Single(r.Problems);
        var f = Assert.Single(r.Data.Files);
        Assert.True(f.IsPresent);                                   // ni ausente ni purgado
        Assert.Single(r.Data.Movies);
    }

    [Fact]
    public void RemovedLibrary_LosesItsData()
    {
        using var t = new TempDir();
        t.File("a/Peli (2000).mkv", "uno");
        t.File("b/Otra (2001).mkv", "dos");
        var both = new[] { T.Lib(t, "a", LibraryKind.Movies), T.Lib(t, "b", LibraryKind.Movies) };
        var before = T.Scan(t, both);

        var after = T.Scan(t, [both[0]], before);

        Assert.Equal("Peli", Assert.Single(after.Movies).Title);
        Assert.Single(after.Files);
    }

    [Fact]
    public void VariantsOfTheSameMovie_AreGrouped_AndBestIsDefault()
    {
        using var t = new TempDir();
        t.File("pelis/Peli (2000) 720p.mkv", "pequeña");
        t.File("pelis/Peli (2000) 1080p.mkv", "una versión más grande");
        t.File("pelis/Peli (2000)/Peli (2000).mkv", "otra");

        var data = T.Scan(t, Movies(t));
        var snap = new Snapshot(data);

        var movie = Assert.Single(snap.Movies);
        var variants = snap.VariantsOf(movie.Id);
        Assert.Equal(3, variants.Count);
        Assert.Contains("1080p", variants[0].RelPath);
        Assert.Same(variants[0], snap.DefaultVariant(movie.Id));
    }

    [Fact]
    public void PreferredVariant_OverridesDefault_AndRequestedVariantOverridesBoth()
    {
        using var t = new TempDir();
        t.File("pelis/Peli (2000) 720p.mkv", "pequeña");
        t.File("pelis/Peli (2000) 1080p.mkv", "una versión más grande");
        var data = T.Scan(t, Movies(t));
        var movie = data.Movies[0];
        var low = data.Files.Single(f => f.RelPath.Contains("720p"));
        var high = data.Files.Single(f => f.RelPath.Contains("1080p"));

        var snap = new Snapshot(CatalogEdits.SetPreferred(data, movie.Id, low.Id));
        Assert.Equal(low.Id, snap.DefaultVariant(movie.Id)!.Id);
        Assert.EndsWith("Peli (2000) 720p.mkv", snap.ResolvePath(movie.Id));
        Assert.EndsWith("Peli (2000) 1080p.mkv", snap.ResolvePath(movie.Id, high.Id));
        Assert.EndsWith("Peli (2000) 720p.mkv", snap.ResolvePath(movie.Id, "no-es-suya"));

        var cleared = new Snapshot(CatalogEdits.SetPreferred(data with { }, movie.Id, null));
        Assert.Equal(high.Id, cleared.DefaultVariant(movie.Id)!.Id);
        Assert.Same(data, CatalogEdits.SetPreferred(data, movie.Id, "ajeno"));    // fichero que no es de la obra
    }

    [Fact]
    public void IdenticalCopies_AreSeparateFilesOfTheSameMovie()
    {
        using var t = new TempDir();
        t.File("pelis/Peli (2000).mkv", "mismo contenido");
        t.File("pelis/Copia/Peli (2000).mkv", "mismo contenido");

        var data = T.Scan(t, Movies(t));

        Assert.Equal(2, data.Files.Select(f => f.Id).Distinct().Count());
        Assert.Single(data.Movies);
    }

    [Fact]
    public void MovieWithoutYear_JoinsTheOnlyMovieWithThatTitle()
    {
        using var t = new TempDir();
        t.File("pelis/Peli (2000).mkv", "uno");
        t.File("pelis/Peli.mkv", "dos");

        var data = T.Scan(t, Movies(t));

        Assert.Single(data.Movies);
    }

    [Fact]
    public void SameTitleDifferentYears_AreDifferentMovies()
    {
        using var t = new TempDir();
        t.File("pelis/Peli (1950).mkv", "uno");
        t.File("pelis/Peli (2000).mkv", "dos");
        t.File("pelis/Peli.mkv", "tres");             // ambigua: no se une a ninguna

        var data = T.Scan(t, Movies(t));

        Assert.Equal(3, data.Movies.Count);
    }

    [Fact]
    public void Merge_MovesFilesAsVariants_AndLeavesAliasForFutureFiles()
    {
        using var t = new TempDir();
        t.File("pelis/El Padrino (1972).mkv", "uno");
        t.File("pelis/The Godfather (1972).mkv", "dos");
        var libs = Movies(t);
        var data = T.Scan(t, libs);
        var keep = data.Movies.Single(m => m.Title == "El Padrino");
        var absorbed = data.Movies.Single(m => m.Title == "The Godfather");

        data = CatalogEdits.Merge(data, keep.Id, absorbed.Id);
        Assert.Single(data.Movies);
        Assert.Equal(2, new Snapshot(data).VariantsOf(keep.Id).Count);

        t.File("pelis/Extras/The Godfather (1972).mp4", "tres");   // el nombre absorbido ya no crea otra película
        data = T.Scan(t, libs, data);
        Assert.Single(data.Movies);
        Assert.Equal(3, new Snapshot(data).VariantsOf(keep.Id).Count);
    }

    [Fact]
    public void Merge_DoesNothingWithUnknownOrDifferentTypes()
    {
        using var t = new TempDir();
        t.File("pelis/Peli (2000).mkv", "uno");
        var data = T.Scan(t, Movies(t));

        Assert.Same(data, CatalogEdits.Merge(data, data.Movies[0].Id, "desconocido"));
        Assert.Same(data, CatalogEdits.Merge(data, data.Movies[0].Id, data.Movies[0].Id));
    }

    [Fact]
    public void Episodes_JoinByShowSeasonAndNumber_AsVariants()
    {
        using var t = new TempDir();
        t.File("series/Mi Serie (2010)/Season 01/Mi Serie S01E01 720p.mkv", "a");
        t.File("series/Mi Serie (2010)/Season 01/Mi Serie S01E01 1080p.mkv", "bb");
        t.File("series/Mi Serie/Mi Serie S01E02.mkv", "c");           // sin año: se une a la única serie con ese título

        var data = T.Scan(t, [T.Lib(t, "series", LibraryKind.Series)]);
        var snap = new Snapshot(data);

        var show = Assert.Single(snap.Shows);
        var eps = snap.EpisodesOf(show.Id);
        Assert.Equal(2, eps.Count);
        Assert.Equal(2, snap.VariantsOf(eps[0].Id).Count);
    }

    [Fact]
    public void MovedEpisode_KeepsItsEpisodeEvenIfNewFolderSuggestsAnother()
    {
        using var t = new TempDir();
        t.File("series/Serie/Season 01/Serie S01E03.mkv", "contenido");
        var libs = new[] { T.Lib(t, "series", LibraryKind.Series) };
        var before = T.Scan(t, libs);

        T.Move(t, "series/Serie/Season 01/Serie S01E03.mkv", "series/Otra Serie/Season 05/Otra S05E09.mkv");
        var after = T.Scan(t, libs, before);

        var ep = Assert.Single(after.Episodes);
        Assert.Equal((1, 3), (ep.Season, ep.Number));
        Assert.Equal("Serie", Assert.Single(after.Shows).Title);
    }

    [Fact]
    public void MovedTrack_KeepsItsData()
    {
        using var t = new TempDir();
        t.File("musica/Artista/Álbum (2000)/01 - Canción.mp3", "audio");
        var libs = new[] { T.Lib(t, "musica", LibraryKind.Music) };
        var before = T.Scan(t, libs);

        T.Move(t, "musica/Artista/Álbum (2000)/01 - Canción.mp3", "musica/Mezcla/Todo/Canción.mp3");
        var after = T.Scan(t, libs, before);

        Assert.Equal(before.Tracks, after.Tracks);
        Assert.Equal(before.Artists, after.Artists);
        Assert.Single(new Snapshot(after).Artists);
    }

    [Fact]
    public async Task ChangedContentAtSamePath_KeepsIdentityAndClearsFullHash()
    {
        using var t = new TempDir();
        t.File("pelis/Peli (2000).mkv", "version uno");
        var engine = new CatalogEngine(options: T.Options());
        var libs = Movies(t);
        await engine.RescanAsync(libs);
        await engine.HashPendingAsync();
        var id = engine.Current.Data.Files[0].Id;
        Assert.NotNull(engine.Current.Data.Files[0].Sha1);

        File.WriteAllText(System.IO.Path.Combine(t.Path, "pelis", "Peli (2000).mkv"), "versión dos, recodificada");
        await engine.RescanAsync();

        var f = Assert.Single(engine.Current.Data.Files);
        Assert.Equal(id, f.Id);
        Assert.Null(f.Sha1);
    }
}
