namespace ChibiCast;

public class ExternalImportTests
{
    private static ImportFile F(string path, long size) => new(path, size);

    /// <summary>Dos películas, una serie con dos episodios y tres pistas (Rock 1991, Rock 2005, Pop 2005).</summary>
    private static (Snapshot S, TempDir T) Catalog()
    {
        var t = new TempDir();
        var tags = new FakeTags();
        tags.ByContent["a"] = new TrackTags("Alfa", "Los Uno", null, "Primero", 1991, "Rock", null, 1);
        tags.ByContent["b"] = new TrackTags("Beta", "Los Uno", null, "Segundo", 2005, "Rock", null, 1);
        tags.ByContent["c"] = new TrackTags("Gamma", "Dúo Dos", null, "Tercero", 2005, "Pop", null, 1);
        t.File("pelis/Alien (1979).mkv", "alien-file");              // 10 bytes
        t.File("pelis/Heat (1995).mkv", "heat");
        t.File("series/Dark/Season 1/Dark S01E01.mkv", "dark-uno");
        t.File("series/Dark/Season 1/Dark S01E02.mkv", "dark-dos!");
        t.File("m/Los Uno/Primero/01 Alfa.mp3", "a");
        t.File("m/Los Uno/Segundo/01 Beta.mp3", "b");
        t.File("m/Dúo Dos/Tercero/01 Gamma.mp3", "c");
        var libs = new[] { T.Lib(t, "pelis", LibraryKind.Movies, "pelis"), T.Lib(t, "series", LibraryKind.Series, "series"),
            T.Lib(t, "m", LibraryKind.Music, "musica") };
        return (new Snapshot(T.Scan(t, libs, options: T.Options(tags: tags))), t);
    }

    private static string Track(Snapshot s, string title) => s.Tracks.First(x => x.Title == title).Id;

    [Fact]
    public void Watched_MatchesByFileFirst_ThenByTitleAndYear_AndOnlyAdds()
    {
        var (s, t) = Catalog();
        using var _ = t;
        var users = new UserStore();
        var imp = new ExternalImporter(s, users, "yo");
        var data = ImportData.Empty with
        {
            Movies =
            [
                new("Otro nombre", 1979, 1, null, [F(@"Z:\Peliculas\Alien (1979).mkv", 10)]),   // por fichero (ruta de Windows)
                new("Heat", 1995, 2, new DateTime(2024, 5, 1, 0, 0, 0, DateTimeKind.Utc), [F("/x/otro.mkv", 99)]), // por título y año
                new("Alien", 1979, 0, null, []),                                                      // sin ver: se ignora
                new("Desconocida", 2001, 1, null, [F("/x/nada.mkv", 5)]),
            ],
            Episodes =
            [
                new("Dark", 1, 1, 1, null, [F("/tv/Dark S01E01.mkv", 8)]),                            // por fichero
                new("Dark", 1, 2, 1, null, []),                                                       // por serie, temporada y número
            ],
        };

        var report = imp.Apply(data, new ImportOptions(Ratings: false, Playlists: false));

        Assert.Equal(new ImportCounts(3, 2, 2), report.Movies);
        Assert.Equal(new ImportCounts(2, 2, 2), report.Episodes);
        Assert.Equal(["Desconocida (2001)"], report.Unmatched);
        var seen = users.WatchedIds("yo");
        Assert.Contains(s.Movies.First(m => m.Title == "Alien").Id, seen);
        Assert.Contains(s.Movies.First(m => m.Title == "Heat").Id, seen);
        Assert.All(s.Episodes(), e => Assert.Contains(e.Id, seen));

        // Volver a importar no cambia nada, y lo que el usuario desmarcó a mano tras importar se vuelve a marcar solo si el origen lo trae.
        Assert.Equal(new ImportCounts(3, 2, 0), imp.Apply(data, new ImportOptions(Ratings: false, Playlists: false)).Movies);
    }

    [Fact]
    public void ExternalIds_MatchWhenThereIsNoFileAndTheTitleDiffers()
    {
        var (s, t) = Catalog();
        using var _ = t;
        var users = new UserStore();
        var alien = s.Movies.First(m => m.Title == "Alien");
        var dark = s.Shows.Single();
        var imp = new ExternalImporter(s, users, "yo",
            movieIds: m => m.Id == alien.Id ? ["tmdb:348", "imdb:tt0078748"] : [],
            showIds: x => x.Id == dark.Id ? ["tmdb:70523", "tvdb:334824"] : []);
        var data = ImportData.Empty with
        {
            Movies =
            [
                new("Alien, el octavo pasajero", 1979, 1, null, [], ["tmdb:1", "imdb:tt0078748"]),   // por IMDb aunque el título no se parezca
                new("Otro", 2001, 1, null, [], ["tmdb:1"]),                                          // identificador que no tenemos: no empareja
            ],
            Episodes =
            [
                new("Una serie con otro nombre", 1, 1, 1, null, [], ["tvdb:334824"]),                // por la serie, más temporada y número
                new("Una serie con otro nombre", 1, 2, 1, null, [], ["tvdb:999"]),                   // serie desconocida
            ],
        };

        var r = imp.Apply(data, new ImportOptions(Ratings: false, Playlists: false));

        Assert.Equal(new ImportCounts(2, 1, 1), r.Movies);
        Assert.Equal(new ImportCounts(2, 1, 1), r.Episodes);
        Assert.Contains(alien.Id, users.WatchedIds("yo"));
        Assert.Contains(s.EpisodesOf(dark.Id).Single(e => e.Number == 1).Id, users.WatchedIds("yo"));
    }

    [Fact]
    public void SameNameAndSize_InDifferentFolders_AreToldApartByTheFolder()
    {
        using var t = new TempDir();
        var tags = new FakeTags();
        tags.ByContent["a1"] = new TrackTags("Alfa", "Los Uno", null, "Primero", 1991, "Rock", null, 1);
        tags.ByContent["a2"] = new TrackTags("Alfa", "Los Uno", null, "Segundo", 2005, "Rock", null, 1);
        t.File("m/Los Uno/Primero/01 Alfa.mp3", "a1");           // mismo nombre y tamaño, carpetas distintas
        t.File("m/Los Uno/Segundo/01 Alfa.mp3", "a2");
        var s = new Snapshot(T.Scan(t, [T.Lib(t, "m", LibraryKind.Music, "musica")], options: T.Options(tags: tags)));
        var users = new UserStore();

        var data = ImportData.Empty with
        {
            Tracks =
            [
                new("Los Uno", "Primero", "Alfa", 10, [F("/disk/Música/Los Uno/Primero/01 Alfa.mp3", 2)]),
                new("Los Uno", "Segundo", "Alfa", 6, [F(@"Z:\Música\Los Uno\Segundo\01 Alfa.mp3", 2)]),
            ],
        };
        new ExternalImporter(s, users, "yo").Apply(data, new ImportOptions(Watched: false, Playlists: false));

        string Of(string album) => s.Tracks.Single(x => s.GetAlbum(x.AlbumId)!.Title == album).Id;
        Assert.Equal(5, users.Rating("yo", Of("Primero")));
        Assert.Equal(3, users.Rating("yo", Of("Segundo")));
    }

    [Fact]
    public void Watched_UsesTheMovieGroup_ForVersionsOfTheSameFilm()
    {
        var (s, t) = Catalog();
        using var _ = t;
        var users = new UserStore();
        var alien = s.Movies.First(m => m.Title == "Alien").Id;
        var heat = s.Movies.First(m => m.Title == "Heat").Id;
        var imp = new ExternalImporter(s, users, "yo", movieGroup: id => id == alien || id == heat ? [alien, heat] : [id]);
        imp.Apply(ImportData.Empty with { Movies = [new("Alien", 1979, 1, null, [])] }, new ImportOptions(Ratings: false, Playlists: false));
        Assert.Equal(new[] { alien, heat }.Order(), users.WatchedIds("yo").Order());
    }

    [Fact]
    public void Ratings_AreStarsFromTenPoints_AndNeverOverwriteTheUsers()
    {
        var (s, t) = Catalog();
        using var _ = t;
        var users = new UserStore();
        users.SetRating("yo", Track(s, "Beta"), 2);
        var imp = new ExternalImporter(s, users, "yo");
        var data = ImportData.Empty with
        {
            Tracks =
            [
                new("Los Uno", "Primero", "Alfa", 10, [F("/m/Los Uno/Primero/01 Alfa.mp3", 1)]),   // por fichero: 5 estrellas
                new("Los Uno", "Segundo", "Beta", 8, []),                                           // ya tiene nota: se respeta
                new("Dúo Dos", "Tercero", "Gamma", 7, []),                                          // por artista, álbum y título: 3,5 → 4
                new("Nadie", "Nada", "Nunca", 6, []),
                new("Los Uno", "Primero", "Alfa", 0, []),                                           // sin nota: no cuenta
            ],
        };

        var report = imp.Apply(data, new ImportOptions(Watched: false, Playlists: false));

        Assert.Equal(new ImportCounts(4, 3, 2), report.Ratings);
        Assert.Equal(5, users.Rating("yo", Track(s, "Alfa")));
        Assert.Equal(2, users.Rating("yo", Track(s, "Beta")));
        Assert.Equal(4, users.Rating("yo", Track(s, "Gamma")));
        Assert.Equal(["Nadie - Nunca"], report.Unmatched);
        Assert.Equal(1, ExternalImporter.Stars(1));
        Assert.Equal(1, ExternalImporter.Stars(2));
        Assert.Equal(2, ExternalImporter.Stars(3));       // 1,5 estrellas sube a 2
        Assert.Equal(5, ExternalImporter.Stars(10));
    }

    private static ImportTrack P(string artist, string album, string title) => new(artist, album, title, 0, []);

    [Fact]
    public void Playlists_AreCreatedOnce_UpdatedOnReimport_AndNeverTouchTheUsers()
    {
        var (s, t) = Catalog();
        using var _ = t;
        var users = new UserStore();
        var mine = users.Create("yo", "Mi lista", null, [Track(s, "Alfa")]);
        var imp = new ExternalImporter(s, users, "yo");
        var list = new ImportPlaylist("42", "Para correr", false, null,
            [P("Los Uno", "Primero", "Alfa"), P("Dúo Dos", "Tercero", "Gamma"), P("Nadie", "Nada", "Nunca")]);
        var empty = new ImportPlaylist("43", "Vacía", false, null, [P("Nadie", "Nada", "Nunca")]);
        var opts = new ImportOptions(Watched: false, Ratings: false);

        var first = imp.Apply(ImportData.Empty with { Playlists = [list, empty] }, opts).Playlists;

        Assert.Equal([new PlaylistResult("Para correr", "fixed", 3, 2, true), new PlaylistResult("Vacía", "empty", 1, 0, false)], first);
        var created = users.Playlists("yo").Single(p => p.Source == "plex:42");
        Assert.Equal([Track(s, "Alfa"), Track(s, "Gamma")], created.Tracks);

        var again = imp.Apply(ImportData.Empty with { Playlists = [list with { Items = [P("Los Uno", "Segundo", "Beta")] }] }, opts).Playlists;
        Assert.False(again.Single().Created);
        Assert.Equal(2, users.Playlists("yo").Count);                                        // la suya y la importada: sin duplicar
        Assert.Equal([Track(s, "Beta")], users.Playlists("yo").Single(p => p.Source == "plex:42").Tracks);
        Assert.Equal([Track(s, "Alfa")], users.Playlists("yo").Single(p => p.Id == mine.Id).Tracks);
    }

    [Fact]
    public void SmartPlaylists_StayRules_OnlyWhenTheyGiveExactlyWhatTheSourceDid()
    {
        var (s, t) = Catalog();
        using var _ = t;
        var users = new UserStore();
        var imp = new ExternalImporter(s, users, "yo");
        const string year = "server://abc/com.plexapp.plugins.library/library/sections/3/all?type=10&year%3E%3E=2000&sort=titleSort";
        var items2005 = new[] { P("Los Uno", "Segundo", "Beta"), P("Dúo Dos", "Tercero", "Gamma") };
        var opts = new ImportOptions(Watched: false, Ratings: false);

        var ok = imp.Apply(ImportData.Empty with { Playlists = [new("1", "Del 2000 en adelante", true, year, items2005)] }, opts).Playlists.Single();
        Assert.Equal("smart", ok.Mode);
        var rules = users.Playlists("yo").Single(p => p.Source == "plex:1");
        Assert.True(rules.IsSmart);
        Assert.Empty(rules.Tracks);

        // El origen devolvió otra cosa distinta de lo que dicen las reglas: se guarda tal cual, como lista fija.
        var different = imp.Apply(ImportData.Empty with { Playlists = [new("2", "Rara", true, year, [P("Los Uno", "Primero", "Alfa")])] }, opts).Playlists.Single();
        Assert.Equal("fixed", different.Mode);

        // Un filtro que no se entiende (género por código): lista fija con lo que había.
        var genre = imp.Apply(ImportData.Empty with { Playlists = [new("3", "Rock", true,
            "server://abc/x/library/sections/3/all?type=10&genre=1234", [P("Los Uno", "Primero", "Alfa")])] }, opts).Playlists.Single();
        Assert.Equal("fixed", genre.Mode);
        Assert.False(users.Playlists("yo").Single(p => p.Source == "plex:3").IsSmart);
    }

    [Fact]
    public void ConvertSmart_UnderstandsNotesYearsAndTitles_AndRefusesTheRest()
    {
        var r = ExternalImporter.ConvertSmart("server://x/com.plexapp.plugins.library/library/sections/1/all?type=10&userRating%3E%3E=8&year%3C%3C=1999&artist.title=ola&sort=userRating%3Adesc&limit=50");
        Assert.NotNull(r);
        Assert.Equal("all", r!.Match);
        Assert.Equal(new Rule("rating", "ge", "5"), r.Rules[0]);          // «mayor que 8» de 10 = al menos 4,5 estrellas = 5
        Assert.Equal(new Rule("year", "lt", "1999"), r.Rules[1]);
        Assert.Equal(new Rule("artist", "contains", "ola"), r.Rules[2]);
        Assert.Equal("rating", r.Sort);
        Assert.Equal(50, r.Limit);

        Assert.Null(ExternalImporter.ConvertSmart(null));
        Assert.Null(ExternalImporter.ConvertSmart("server://x/library/sections/1/all?type=8&userRating%3E%3E=8"));    // no son pistas
        Assert.Null(ExternalImporter.ConvertSmart("server://x/library/sections/1/all?type=10&push=1&or=1&pop=1"));       // grupos «o»
        Assert.Null(ExternalImporter.ConvertSmart("server://x/library/sections/1/all?type=10&year%3E%3E=abc"));
    }

    // Formatos reales de un servidor: library://x/directory/<todo codificado>, con los operadores codificados otra vez.
    [Theory]
    [InlineData("library://x/directory/%2Flibrary%2Fsections%2F1%2Fall%3Ftype%3D10%26track%2EuserRating%3D10", "rating", "eq", "5")]
    [InlineData("library://x/directory/%2Flibrary%2Fsections%2F1%2Fall%3Ftype%3D10%26track%2EuserRating%3D-1", "rating", "eq", "0")]
    [InlineData("library://x/directory/%2Flibrary%2Fsections%2F1%2Fall%3Ftype%3D10%26track.userRating%253E%253E%3D4", "rating", "ge", "3")]
    [InlineData("library://x/directory/%2Flibrary%2Fsections%2F1%2Fall%3Ftype%3D10%26track.userRating%253E%253E%3D5", "rating", "ge", "3")]
    [InlineData("library://x/directory/%2Flibrary%2Fsections%2F1%2Fall%3Ftype%3D10%26track.userRating%253C%253C%3D7", "rating", "le", "3")]
    [InlineData("library://x/directory/%2Flibrary%2Fsections%2F1%2Fall%3Ftype%3D10", "rating", "ge", "0")]          // todas las pistas
    public void ConvertSmart_UnderstandsTheRealFormat(string content, string field, string op, string value)
    {
        var r = ExternalImporter.ConvertSmart(content);
        Assert.NotNull(r);
        Assert.Equal(new Rule(field, op, value), Assert.Single(r!.Rules));
    }

    [Fact]
    public void ConvertSmart_RefusesGroupingAndDatesOfTheRealFormat()
    {
        Assert.Null(ExternalImporter.ConvertSmart("library://x/directory/%2Flibrary%2Fsections%2F1%2Fall%3Ftype%3D10%26track.userRating%253E%253E%3D4%26group%3Dguid%26having%3Dmin(album.originallyAvailableAt)%26sort%3Dtrack.lastRatedAt"));
        Assert.Null(ExternalImporter.ConvertSmart("library://x/directory/%2Flibrary%2Fsections%2F1%2Fall%3Ftype%3D10%26track.lastViewedAt%253E%253E%3D-30d"));
        Assert.Null(ExternalImporter.ConvertSmart("library://x/directory/%2Flibrary%2Fsections%2F1%2Fall%3Fsort%3Dtitle"));      // sin type=10
    }
}

internal static class SnapshotTestExtensions
{
    public static IEnumerable<Episode> Episodes(this Snapshot s) => s.Shows.SelectMany(x => s.EpisodesOf(x.Id));
}
