using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ChibiCast.Server;

public class WatchedAndImportTests
{
    private static async Task<HttpResponseMessage> Call(ServerFixture s, string user, HttpMethod method, string url, object? body = null)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.Add("X-Test-User", user);
        req.Headers.Add("X-Test-Name", char.ToUpperInvariant(user[0]) + user[1..]);
        if (body is not null) req.Content = JsonContent.Create(body);
        return await s.Client.SendAsync(req);
    }

    private static async Task<T> Get<T>(ServerFixture s, string user, string url)
    {
        var r = await Call(s, user, HttpMethod.Get, url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<ServerFixture> Start(bool extra = false)
    {
        var s = new ServerFixture(users: true, extra: extra);
        (await Call(s, "root", HttpMethod.Post, "/api/scan")).EnsureSuccessStatusCode();
        foreach (var u in new[] { "ana", "beto" }) await Get<MeDto>(s, u, "/api/me");
        return s;
    }

    private static Task<HttpResponseMessage> Mark(ServerFixture s, string user, bool watched, params string[] ids) =>
        Call(s, user, HttpMethod.Put, "/api/watched", new WatchedBody(ids, watched));

    // ---- Vistos ----

    [Fact]
    public async Task Watched_IsPerUser_AndShowsCountTheirUnwatchedEpisodes()
    {
        using var s = await Start();
        var movie = (await Get<MovieDto[]>(s, "ana", "/api/movies")).Single();
        var show = (await Get<ShowDto[]>(s, "ana", "/api/shows")).Single();
        var episodes = (await Get<ShowDetailDto>(s, "ana", $"/api/shows/{show.Id}")).Episodes;
        Assert.False(movie.Watched);
        Assert.Equal(2, show.Unwatched);

        Assert.Equal(HttpStatusCode.NoContent, (await Mark(s, "ana", true, movie.Id, episodes[0].Id)).StatusCode);

        Assert.True((await Get<MovieDto[]>(s, "ana", "/api/movies")).Single().Watched);
        Assert.True((await Get<MovieDetailDto>(s, "ana", $"/api/movies/{movie.Id}")).Watched);
        Assert.Equal(1, (await Get<ShowDto[]>(s, "ana", "/api/shows")).Single().Unwatched);
        var after = (await Get<ShowDetailDto>(s, "ana", $"/api/shows/{show.Id}")).Episodes;
        Assert.Equal([true, false], after.Select(e => e.Watched));
        Assert.True((await Get<EpisodeDetailDto>(s, "ana", $"/api/episodes/{episodes[0].Id}")).Watched);

        // Es de cada usuario: Beto no ve nada marcado.
        Assert.False((await Get<MovieDto[]>(s, "beto", "/api/movies")).Single().Watched);
        Assert.Equal(2, (await Get<ShowDto[]>(s, "beto", "/api/shows")).Single().Unwatched);

        Assert.Equal(HttpStatusCode.NoContent, (await Mark(s, "ana", false, movie.Id, episodes[0].Id)).StatusCode);
        Assert.False((await Get<MovieDto[]>(s, "ana", "/api/movies")).Single().Watched);
        Assert.Equal(2, (await Get<ShowDto[]>(s, "ana", "/api/shows")).Single().Unwatched);
    }

    [Fact]
    public async Task Watched_RejectsUnknownAndInvisibleWorks()
    {
        using var s = await Start();
        var movie = (await Get<MovieDto[]>(s, "root", "/api/movies")).Single();
        Assert.Equal(HttpStatusCode.BadRequest, (await Mark(s, "ana", true, "no-existe")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Mark(s, "ana", true)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Mark(s, "ana", true, new string[6000].Select((_, i) => $"x{i}").ToArray())).StatusCode);
        var track = (await Get<QueueTrackDto[]>(s, "root", "/api/music/tracks"))[0];
        Assert.Equal(HttpStatusCode.BadRequest, (await Mark(s, "ana", true, track.Id)).StatusCode);      // una pista no se «ve»

        (await Call(s, "root", HttpMethod.Put, "/api/libraries/pelis/access", new LibraryAccessBody("ana", false, []))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await Mark(s, "beto", true, movie.Id)).StatusCode);      // de una biblioteca que no ve
    }

    // ---- Bibliotecas: una por entrada de la configuración, con todas sus carpetas ----

    [Fact]
    public async Task ALibraryWithTwoFolders_IsOneLibrary_AndSeparateLibrariesStaySeparate()
    {
        using var s = await Start(extra: true);
        var libs = await Get<LibraryDto[]>(s, "ana", "/api/libraries");
        Assert.Equal(["pelis", "series", "musica", "otras"], libs.Select(l => l.Id));           // en el orden de alta, sin «pelis-2»
        Assert.Equal(["Películas", "Series", "Música", "Otras"], libs.Select(l => l.Name));

        string[] Titles(MovieDto[] m) => m.Select(x => x.Title).Order().ToArray();
        Assert.Equal(["Otra Peli", "Peli"], Titles(await Get<MovieDto[]>(s, "ana", "/api/movies?library=pelis")));   // las dos carpetas juntas
        Assert.Equal(["Heat"], Titles(await Get<MovieDto[]>(s, "ana", "/api/movies?library=otras")));                 // la otra, aparte
        Assert.Equal(["Heat", "Otra Peli", "Peli"], Titles(await Get<MovieDto[]>(s, "ana", "/api/movies")));
        Assert.Empty(await Get<MovieDto[]>(s, "ana", "/api/movies?library=no-existe"));
        Assert.Empty(await Get<ShowDto[]>(s, "ana", "/api/shows?library=pelis"));
        Assert.Single(await Get<ArtistDto[]>(s, "ana", "/api/artists?library=musica"));
        Assert.Empty(await Get<ArtistDto[]>(s, "ana", "/api/artists?library=otras"));
        Assert.Equal(2, (await Get<QueueTrackDto[]>(s, "ana", "/api/music/tracks?library=musica")).Length);
        Assert.Empty(await Get<QueueTrackDto[]>(s, "ana", "/api/music/tracks?library=pelis"));
    }

    [Fact]
    public async Task AccessIsPerLibrary_NotPerFolder_AndAHiddenLibraryCannotBeScopedTo()
    {
        using var s = await Start(extra: true);
        Assert.Equal(HttpStatusCode.NoContent, (await Call(s, "root", HttpMethod.Put, "/api/libraries/pelis/access", new LibraryAccessBody("ana", false, []))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(s, "root", HttpMethod.Put, "/api/libraries/pelis-2/access", new LibraryAccessBody("ana", false, []))).StatusCode);

        Assert.Equal(new[] { "otras", "series", "musica" }.Order(), (await Get<LibraryDto[]>(s, "beto", "/api/libraries")).Select(l => l.Id).Order());
        Assert.Equal(["Heat"], (await Get<MovieDto[]>(s, "beto", "/api/movies")).Select(m => m.Title));        // ninguna carpeta de «pelis»
        Assert.Empty(await Get<MovieDto[]>(s, "beto", "/api/movies?library=pelis"));
        Assert.Equal(["Heat", "Otra Peli", "Peli"], (await Get<MovieDto[]>(s, "ana", "/api/movies")).Select(m => m.Title).Order());
    }

    // ---- Importar de Plex ----

    private static void PlexData(ServerFixture s)
    {
        long Size(string rel) => new FileInfo(Path.Combine(s.Root, rel.Replace('/', Path.DirectorySeparatorChar))).Length;
        string Part(string file, long size) => $$"""{"Media":[{"Part":[{"file":{{JsonSerializer.Serialize(file)}},"size":{{size}}}]}]}""";
        string Item(string fields, string part) => "{" + fields + "," + part[1..];
        var peli = Size("media/pelis/Peli (2000) 1080p.mkv");
        var uno = Size("media/musica/Artista/Álbum (2005)/01 - Canción Uno.mp3");
        var dos = Size("media/musica/Artista/Álbum (2005)/02 - Canción Dos.mp3");
        s.Plex.Routes["/library/sections"] = """{"MediaContainer":{"Directory":[{"key":"1","type":"movie","title":"Pelis"},{"key":"2","type":"show","title":"Series"},{"key":"3","type":"artist","title":"Música"},{"key":"4","type":"photo","title":"Fotos"}]}}""";
        s.Plex.Routes["/library/sections/1/all"] = "{\"MediaContainer\":{\"Metadata\":[" +
            Item("\"title\":\"Peli\",\"year\":2000,\"viewCount\":2,\"lastViewedAt\":1700000000", Part(@"Z:\Pelis\Peli (2000) 1080p.mkv", peli)) +
            ",{\"title\":\"Sin ver\",\"year\":1999},{\"title\":\"Rara\",\"year\":1980,\"viewCount\":1}]}}";
        s.Plex.Routes["/library/sections/2/all?type=4"] = """{"MediaContainer":{"Metadata":[{"grandparentTitle":"Mi Serie","parentIndex":1,"index":2,"viewCount":1},{"grandparentTitle":"Mi Serie","parentIndex":1,"index":1}]}}""";
        s.Plex.Routes["/library/sections/3/all?type=10"] = "{\"MediaContainer\":{\"Metadata\":[" +
            Item("\"grandparentTitle\":\"Artista\",\"parentTitle\":\"Álbum\",\"title\":\"Canción Uno\",\"userRating\":8.0", Part("/music/Artista/Álbum (2005)/01 - Canción Uno.mp3", uno)) + "]}}";
        s.Plex.Routes["/playlists?playlistType=audio"] = """{"MediaContainer":{"Metadata":[{"ratingKey":"9","title":"Favoritas","smart":"0"},{"ratingKey":"10","title":"Vacía","smart":false},{"ratingKey":"11","title":"Buenas","smart":true}]}}""";
        // Como en un servidor real: la lista no trae las reglas; solo la playlist pedida por separado.
        s.Plex.Routes["/playlists/11"] = """{"MediaContainer":{"Metadata":[{"ratingKey":"11","smart":true,"content":"library://x/directory/%2Flibrary%2Fsections%2F3%2Fall%3Ftype%3D10%26track%2EuserRating%3D8"}]}}""";
        s.Plex.Routes["/playlists/11/items"] = "{\"MediaContainer\":{\"Metadata\":[" +
            Item("\"grandparentTitle\":\"Artista\",\"parentTitle\":\"Álbum\",\"title\":\"Canción Uno\"", Part("/music/Artista/Álbum (2005)/01 - Canción Uno.mp3", uno)) + "]}}";
        s.Plex.Routes["/playlists/9/items"] = "{\"MediaContainer\":{\"Metadata\":[" +
            Item("\"grandparentTitle\":\"Artista\",\"parentTitle\":\"Álbum\",\"title\":\"Canción Dos\"", Part("/music/Artista/Álbum (2005)/02 - Canción Dos.mp3", dos)) + "]}}";
        s.Plex.Routes["/playlists/10/items"] = """{"MediaContainer":{"Metadata":[]}}""";
    }

    private static async Task<ImportJobDto> Run(ServerFixture s, string user, object body)
    {
        var r = await Call(s, user, HttpMethod.Post, "/api/import/plex", body);
        Assert.Equal(HttpStatusCode.Accepted, r.StatusCode);
        for (var i = 0; i < 100; i++)
        {
            var job = await Get<ImportJobDto>(s, user, "/api/import/plex");
            if (job.State is "done" or "failed") return job;
            await Task.Delay(50);
        }
        throw new TimeoutException();
    }

    [Fact]
    public async Task PlexImport_BringsWatchedRatingsAndPlaylists_ToTheAdministrator()
    {
        using var s = await Start();
        PlexData(s);

        var job = await Run(s, "root", new PlexImportBody("http://plex.test:32400/", "secreto"));

        Assert.Equal("done", job.State);
        var report = job.Report!;
        Assert.Equal(new ImportCounts(2, 1, 1), report.Movies);              // «Sin ver» no cuenta; «Rara» no está aquí
        Assert.Equal(new ImportCounts(1, 1, 1), report.Episodes);
        Assert.Equal(new ImportCounts(1, 1, 1), report.Ratings);
        Assert.Equal([new PlaylistResult("Favoritas", "fixed", 1, 1, true), new PlaylistResult("Vacía", "empty", 0, 0, false),
            new PlaylistResult("Buenas", "smart", 1, 1, true)], report.Playlists);         // la inteligente se queda inteligente: sus reglas dan lo mismo   // la vacía se cuenta pero no se crea
        Assert.Contains("Rara (1980)", report.Unmatched);

        Assert.True((await Get<MovieDto[]>(s, "root", "/api/movies")).Single().Watched);
        Assert.Equal(1, (await Get<ShowDto[]>(s, "root", "/api/shows")).Single().Unwatched);
        var album = (await Get<QueueTrackDto[]>(s, "root", "/api/music/tracks")).Select(t => (t.Title, t.Rating)).ToList();
        Assert.Contains(album, t => t.Rating == 4);
        var lists = await Get<PlaylistSummaryDto[]>(s, "root", "/api/playlists");
        Assert.Equal(["Buenas", "Favoritas"], lists.Select(l => l.Name).Order());
        Assert.Equal(1, lists.Single(l => l.Name == "Favoritas").Tracks);
        Assert.False((await Get<MovieDto[]>(s, "ana", "/api/movies")).Single().Watched);         // solo para quien importa

        // El token viaja en la cabecera, nunca en la dirección, y solo se pide a la dirección dada.
        Assert.All(s.Plex.Requests, r => { Assert.Equal("secreto", r.Token); Assert.DoesNotContain("secreto", r.Url); Assert.StartsWith("http://plex.test:32400/", r.Url); });
    }

    [Fact]
    public async Task PlexClient_ReadsExternalIds_ModernAndLegacy_AndTheShowIdsOfEachEpisode()
    {
        var plex = new FakePlex();
        plex.Routes["/library/sections"] = """{"MediaContainer":{"Directory":[{"key":"1","type":"movie","title":"P"},{"key":"2","type":"show","title":"S"}]}}""";
        plex.Routes["/library/sections/1/all"] = """
            {"MediaContainer":{"Metadata":[
              {"title":"A","viewCount":1,"Guid":[{"id":"imdb://tt1"},{"id":"tmdb://603"},{"id":"tvdb://12"},{"id":"plex://x"}]},
              {"title":"B","viewCount":1,"guid":"com.plexapp.agents.themoviedb://27205?lang=es"},
              {"title":"C","viewCount":1,"guid":"local://5"}]}}
            """;
        plex.Routes["/library/sections/2/all"] = """{"MediaContainer":{"Metadata":[{"ratingKey":"7","guid":"com.plexapp.agents.thetvdb://79755?lang=es"},{"ratingKey":"8","Guid":[{"id":"tmdb://82856"}]}]}}""";
        plex.Routes["/library/sections/2/all?type=4"] = """
            {"MediaContainer":{"Metadata":[
              {"grandparentTitle":"X","grandparentRatingKey":"7","parentIndex":1,"index":1,"viewCount":1},
              {"grandparentTitle":"Y","grandparentRatingKey":"8","parentIndex":1,"index":1,"viewCount":1},
              {"grandparentTitle":"Z","grandparentRatingKey":"99","parentIndex":1,"index":1,"viewCount":1}]}}
            """;
        using var http = new HttpClient(plex);

        var data = await new PlexClient(http).ReadAsync("http://plex.test", "", new ImportOptions(Ratings: false, Playlists: false), _ => { }, default);

        Assert.Equal(["imdb:tt1", "tmdb:603", "tvdb:12"], data.Movies[0].Ids);        // «plex://» no es una fuente externa
        Assert.Equal(["tmdb:27205"], data.Movies[1].Ids);                              // agente antiguo
        Assert.Empty(data.Movies[2].Ids!);                                             // «local://»: sin identificadores
        Assert.Equal(["tvdb:79755"], data.Episodes[0].ShowIds);
        Assert.Equal(["tmdb:82856"], data.Episodes[1].ShowIds);
        Assert.Null(data.Episodes[2].ShowIds);
        Assert.All(plex.Requests.Where(r => r.Url.Contains("/all", StringComparison.Ordinal) && !r.Url.Contains("type=10")), r => Assert.Contains("includeGuids=1", r.Url));
    }

    [Fact]
    public async Task PlexImport_OnlyForAdministrators_AndValidatesTheAddress()
    {
        using var s = await Start();
        PlexData(s);
        Assert.Equal(HttpStatusCode.Forbidden, (await Call(s, "ana", HttpMethod.Post, "/api/import/plex", new PlexImportBody("http://plex.test:32400", "t"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Call(s, "ana", HttpMethod.Get, "/api/import/plex")).StatusCode);
        foreach (var url in new[] { "", "no es una dirección", "ftp://plex.test", "file:///etc/passwd", "http://usuario:clave@plex.test" })
            Assert.Equal(HttpStatusCode.BadRequest, (await Call(s, "root", HttpMethod.Post, "/api/import/plex", new PlexImportBody(url, "t"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(s, "root", HttpMethod.Post, "/api/import/plex", new PlexImportBody("http://plex.test", "t", false, false, false))).StatusCode);
        Assert.Empty(s.Plex.Requests);
    }

    [Fact]
    public async Task PlexImport_TokenIsOptional_ForServersThatAllowTheNetwork()
    {
        using var s = await Start();
        PlexData(s);
        var job = await Run(s, "root", new PlexImportBody("http://plex.test:32400", ""));
        Assert.Equal("done", job.State);
        Assert.NotEmpty(s.Plex.Requests);
        Assert.All(s.Plex.Requests, r => Assert.Null(r.Token));
    }

    [Fact]
    public async Task PlexImport_SurvivesOldTagsThatAreNotValidUtf8()
    {
        using var s = await Start();
        PlexData(s);
        // Una sección de música con un título en Latin-1 («Canci\xF3n»): no debe tumbar la importación entera.
        var head = System.Text.Encoding.UTF8.GetBytes("""{"MediaContainer":{"Metadata":[{"grandparentTitle":"A","parentTitle":"B","title":"Canci""");
        var tail = System.Text.Encoding.UTF8.GetBytes("""n","userRating":8.0}]}}""");
        s.Plex.Raw["/library/sections/3/all"] = [.. head, 0xF3, .. tail];
        var job = await Run(s, "root", new PlexImportBody("http://plex.test:32400", "t"));
        Assert.Equal("done", job.State);
        Assert.Equal(1, job.Report!.Ratings.Total);
    }

    [Fact]
    public async Task PlexImport_ReportsAWrongTokenAsUnauthorized_AndCanBeRepeated()
    {
        using var s = await Start();
        PlexData(s);
        s.Plex.Fail = HttpStatusCode.Unauthorized;
        var failed = await Run(s, "root", new PlexImportBody("http://plex.test:32400", "malo"));
        Assert.Equal(("failed", "unauthorized"), (failed.State, failed.Error));

        s.Plex.Fail = null;
        var ok = await Run(s, "root", new PlexImportBody("http://plex.test:32400", "bueno", Watched: true, Ratings: false, Playlists: false));
        Assert.Equal("done", ok.State);
        Assert.Equal(new ImportCounts(0, 0, 0), ok.Report!.Ratings);          // solo se pidió lo visto
        Assert.Empty(await Get<PlaylistSummaryDto[]>(s, "root", "/api/playlists"));
    }
}
