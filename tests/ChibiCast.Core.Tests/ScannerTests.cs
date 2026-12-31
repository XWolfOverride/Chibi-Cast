namespace ChibiCast;

public class ScannerTests
{
    [Fact]
    public void Movies_FromFilesAtAnyLevel()
    {
        using var t = new TempDir();
        t.File("pelis/The Matrix (1999).mkv", "matrix");
        t.File("pelis/Amélie (2001)/Amélie.mp4", "amelie");
        t.File("pelis/Sin año.avi", "sin año");
        t.File("pelis/leeme.txt", "texto");
        t.File("pelis/.oculta/Escondida (2000).mkv", "oculta");

        var data = T.Scan(t, [T.Lib(t, "pelis", LibraryKind.Movies)]);

        Assert.Equal(3, data.Movies.Count);
        Assert.Equal(3, data.Files.Count);
        var matrix = data.Movies.Single(m => m.Title == "The Matrix");
        Assert.Equal(1999, matrix.Year);
        var file = data.Files.Single(f => f.WorkId == matrix.Id);
        Assert.Equal("The Matrix (1999).mkv", file.RelPath);
        Assert.Equal(6, file.Size);
        Assert.NotEmpty(file.QuickHash);
        Assert.Null(file.Sha1);
        Assert.Equal(2001, data.Movies.Single(m => m.Title == "Amélie").Year);   // el año sale de la carpeta
        Assert.Null(data.Movies.Single(m => m.Title == "Sin año").Year);
    }

    [Fact]
    public void Series_FolderWrittenTogether_TakesTheSpacedTitleFromTheFiles()
    {
        using var t = new TempDir();
        t.File("series/TheMandalorian/The Mandalorian 1x01.mkv", "1");
        t.File("series/TheMandalorian/The Mandalorian 1x02.mkv", "2");
        t.File("series/Foo/Bar 1x01.mkv", "3");                  // otro nombre: manda la carpeta
        t.File("series/Mi Serie/Mi Serie S01E01.mkv", "4");     // la carpeta ya tiene espacios: se queda

        var data = T.Scan(t, [T.Lib(t, "series", LibraryKind.Series)]);

        Assert.Equal(["Foo", "Mi Serie", "The Mandalorian"], data.Shows.Select(s => s.Title).Order());
        Assert.Equal(2, data.Episodes.Count(e => e.SeriesId == data.Shows.Single(s => s.Title == "The Mandalorian").Id));
    }

    [Fact]
    public void Series_SeasonsFromNamesAndFolders()
    {
        using var t = new TempDir();
        t.File("series/Mi Serie (2010)/Season 01/Mi Serie - S01E01 - Piloto.mkv", "1");
        t.File("series/Mi Serie (2010)/Season 01/Mi Serie - S01E02.mkv", "2");
        t.File("series/Mi Serie (2010)/Season 02/05 - Sin marca.mkv", "3");
        t.File("series/Mi Serie (2010)/Specials/Extra.mkv", "4");
        t.File("series/Vacía/notas.txt", "x");
        t.File("series/suelto.mkv", "y");

        var data = T.Scan(t, [T.Lib(t, "series", LibraryKind.Series)]);

        var show = Assert.Single(data.Shows);
        Assert.Equal("Mi Serie", show.Title);
        Assert.Equal(2010, show.Year);
        var eps = new Snapshot(data).EpisodesOf(show.Id);
        Assert.Equal([(0, 0), (1, 1), (1, 2), (2, 5)], eps.Select(e => (e.Season, e.Number)));
        Assert.Equal("Piloto", eps.Single(e => e.Number == 1).Title);
    }

    [Fact]
    public void Music_ArtistsAlbumsDiscs()
    {
        using var t = new TempDir();
        t.File("musica/Artista/Disco Uno (2005)/01 - Primera.mp3", "a");
        t.File("musica/Artista/Disco Uno (2005)/02 - Segunda.flac", "b");
        t.File("musica/Artista/2010 - Doble/CD1/01 - A.mp3", "c");
        t.File("musica/Artista/2010 - Doble/CD2/01 - B.mp3", "d");
        t.File("musica/Artista/Single.mp3", "e");
        t.File("musica/Otro/Carátula/folder.jpg", "f");

        var data = T.Scan(t, [T.Lib(t, "musica", LibraryKind.Music)]);

        var artist = Assert.Single(data.Artists);
        Assert.Equal("Artista", artist.Name);
        var snap = new Snapshot(data);
        var albums = snap.AlbumsOf(artist.Id);
        Assert.Equal(["", "Disco Uno", "Doble"], albums.Select(a => a.Title));   // sin año primero
        Assert.Equal([2005, 2010], albums.Where(a => a.Year is not null).Select(a => a.Year!.Value));

        var doble = albums.Single(a => a.Title == "Doble");
        Assert.Equal([(1, 1, "A"), (2, 1, "B")], snap.TracksOf(doble.Id).Select(x => (x.Disc, x.Number, x.Title)));
        var uno = albums.Single(a => a.Title == "Disco Uno");
        Assert.Equal(["Primera", "Segunda"], snap.TracksOf(uno.Id).Select(x => x.Title));
        Assert.All(data.Tracks, tr => Assert.Contains(data.Files, f => f.Id == tr.Id));   // pista = fichero
    }

    [Fact]
    public void ArtistAndAlbumIds_DependOnNamesNotOnPaths()
    {
        using var t = new TempDir();
        t.File("musica/Artista/Álbum (2000)/01 - Uno.mp3", "uno");
        var libs = new[] { T.Lib(t, "musica", LibraryKind.Music) };
        var first = T.Scan(t, libs);

        var again = T.Scan(t, libs, previous: null, options: T.Options(new Counter()));

        Assert.Equal(first.Artists[0].Id, again.Artists[0].Id);
        Assert.Equal(first.Albums[0].Id, again.Albums[0].Id);
    }

    [Fact]
    public void BadLibraries_AreReportedNotThrown()
    {
        using var t = new TempDir();
        t.Dir("ok");

        var r = LibraryScanner.Scan(
        [
            new Library("MAL ID", "x", LibraryKind.Movies, t.Path),
            new Library("ok", "ok", LibraryKind.Movies, System.IO.Path.Combine(t.Path, "ok")),
            new Library("ok", "repetida", LibraryKind.Movies, System.IO.Path.Combine(t.Path, "ok")),
            new Library("falta", "falta", LibraryKind.Music, System.IO.Path.Combine(t.Path, "no-existe")),
        ], null, T.Now, T.Options());

        Assert.Equal(3, r.Problems.Count);
        Assert.Equal(["ok", "falta"], r.Data.Libraries.Select(l => l.Id));
    }

    [Theory]
    [InlineData("peliculas", true)]
    [InlineData("a", true)]
    [InlineData("mi_lib-2", true)]
    [InlineData("", false)]
    [InlineData("Mayus", false)]
    [InlineData("-guion", false)]
    [InlineData("con espacio", false)]
    public void LibraryIdValidation(string id, bool valid) => Assert.Equal(valid, Ids.IsValidLibraryId(id));

    [Theory]
    [InlineData("Peli.2160p.mkv", 2160)]
    [InlineData("Peli 4K HDR.mkv", 2160)]
    [InlineData("Peli (1080p).mkv", 1080)]
    [InlineData("Peli.720p.mkv", 720)]
    [InlineData("Peli.mkv", 0)]
    [InlineData("Peli 14k.mkv", 0)]
    public void VideoQualityFromName(string name, int expected) => Assert.Equal(expected, VideoQuality.Height(name));
}
