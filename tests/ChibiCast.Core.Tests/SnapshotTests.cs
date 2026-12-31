namespace ChibiCast;

public class SnapshotTests
{
    private static (TempDir Dir, Snapshot Snap) Build()
    {
        var t = new TempDir();
        t.File("pelis/El Señor de los Anillos (2001).mkv", "anillos");
        t.File("pelis/Amélie (2001).mkv", "amelie");
        t.File("series/Serie Uno/Season 01/Serie Uno S01E01 Piloto.mkv", "piloto");
        t.File("musica/Los Artistas/Álbum Azul (2005)/01 - Canción Roja.mp3", "roja");

        var data = T.Scan(t,
        [
            T.Lib(t, "pelis", LibraryKind.Movies),
            T.Lib(t, "series", LibraryKind.Series),
            T.Lib(t, "musica", LibraryKind.Music),
        ]);
        return (t, new Snapshot(data));
    }

    [Fact]
    public void Lookups_ByIdAndSorting()
    {
        var (t, snap) = Build();
        using (t)
        {
            Assert.Equal(["Amélie", "El Señor de los Anillos"], snap.Movies.Select(m => m.Title));
            var m = snap.Movies[0];
            Assert.Same(m, snap.GetMovie(m.Id));
            Assert.Null(snap.GetMovie("nope"));
            Assert.NotNull(snap.GetLibrary("series"));
            Assert.Empty(snap.EpisodesOf("nope"));
            Assert.Empty(snap.VariantsOf("nope"));
        }
    }

    [Theory]
    [InlineData("amelie", "Amélie")]
    [InlineData("SEÑOR anillos", "El Señor de los Anillos")]
    [InlineData("senor", "El Señor de los Anillos")]
    [InlineData("piloto", "Piloto")]
    [InlineData("cancion roja", "Canción Roja")]
    [InlineData("s01e01", "Piloto")]
    public void Search_IgnoresCaseAndAccents(string query, string expectedTitle)
    {
        var (t, snap) = Build();
        using (t)
        {
            Assert.Contains(snap.Search(query), h => h.Title == expectedTitle);
        }
    }

    [Fact]
    public void Search_FindsByArtistAndAlbumName()
    {
        var (t, snap) = Build();
        using (t)
        {
            var kinds = snap.Search("artistas").Select(h => h.Kind).ToList();
            Assert.Contains(HitKind.Artist, kinds);
            Assert.Contains(HitKind.Album, kinds);
            Assert.Contains(HitKind.Track, kinds);
            Assert.Contains(HitKind.Track, snap.Search("azul").Select(h => h.Kind));
        }
    }

    [Fact]
    public void Search_RanksTitleStartFirst_AndHonoursLimit()
    {
        var (t, snap) = Build();
        using (t)
        {
            var hits = snap.Search("serie");
            Assert.Equal(HitKind.Series, hits[0].Kind);   // «Serie Uno» empieza por la búsqueda
            Assert.Single(snap.Search("serie", limit: 1));
            Assert.Empty(snap.Search("   "));
            Assert.Empty(snap.Search("inexistente"));
        }
    }

    [Fact]
    public void ResolvePath_WorksForMoviesEpisodesTracksAndFiles()
    {
        var (t, snap) = Build();
        using (t)
        {
            var movie = snap.Movies.First(m => m.Title == "Amélie");
            var path = snap.ResolvePath(movie.Id);
            Assert.NotNull(path);
            Assert.True(File.Exists(path));
            Assert.EndsWith("Amélie (2001).mkv", path);

            var ep = snap.EpisodesOf(snap.Shows[0].Id).Single();
            Assert.True(File.Exists(snap.ResolvePath(ep.Id)));
            var tr = snap.TracksOf(snap.AlbumsOf(snap.Artists[0].Id).Single().Id).Single();
            Assert.True(File.Exists(snap.ResolvePath(tr.Id)));
            Assert.Equal(snap.ResolvePath(tr.Id), snap.ResolvePath(snap.GetFile(tr.Id)!.Id));
            Assert.Null(snap.ResolvePath("desconocido"));
        }
    }

    [Fact]
    public void ResolvePath_RefusesPathsEscapingTheLibrary_AndMissingFiles()
    {
        using var t = new TempDir();
        t.File("secreto.mkv", "secreto");
        var root = t.Dir("pelis");
        var lib = new Library("pelis", "P", LibraryKind.Movies, root);
        var evil = new MediaFile("f-evil", "pelis", "../secreto.mkv", 0, T.Now, "q", null, "m-evil", null);
        var ok = new MediaFile("f-ok", "pelis", "bueno.mkv", 0, T.Now, "q", null, "m-ok", null);
        var gone = new MediaFile("f-gone", "pelis", "ausente.mkv", 0, T.Now, "q", null, "m-gone", T.Now);
        var movies = new[] { "evil", "ok", "gone" }.Select(n =>
            new Movie("m-" + n, "pelis", n, null, [], ExternalIds.None, null)).ToList();
        var data = CatalogData.Empty with { Libraries = [lib], Files = [evil, ok, gone], Movies = movies };

        var snap = new Snapshot(data);

        Assert.Null(snap.ResolvePath("m-evil"));
        Assert.Null(snap.ResolvePath("f-evil"));
        Assert.NotNull(snap.ResolvePath("m-ok"));
        Assert.Null(snap.ResolvePath("m-gone"));
        Assert.Null(snap.ResolvePath("f-gone"));
    }

    [Fact]
    public void EmptySnapshot_IsUsable()
    {
        Assert.Empty(Snapshot.Empty.Movies);
        Assert.Empty(Snapshot.Empty.Search("algo"));
        Assert.Null(Snapshot.Empty.ResolvePath("x"));
    }
}
