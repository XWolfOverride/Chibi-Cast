using System.Net;
using System.Net.Http.Json;

namespace ChibiCast.Server;

public class LibraryAccessApiTests
{
    private static async Task<HttpResponseMessage> Call(ServerFixture s, string user, HttpMethod method, string url, object? body = null)
    {
        var req = new HttpRequest​Message(method, url);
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

    private static Task<HttpResponseMessage> Put(ServerFixture s, string user, string url, object body) => Call(s, user, HttpMethod.Put, url, body);

    /// <summary>Servidor con tres bibliotecas escaneadas y los usuarios ana, beto y carla ya conocidos.</summary>
    private static async Task<ServerFixture> Start()
    {
        var s = new ServerFixture(users: true);
        (await Call(s, "root", HttpMethod.Post, "/api/scan")).EnsureSuccessStatusCode();
        foreach (var u in new[] { "ana", "beto", "carla" }) await Get<MeDto>(s, u, "/api/me");
        return s;
    }

    private static async Task<string[]> Ids(ServerFixture s, string user) =>
        (await Get<LibraryDto[]>(s, user, "/api/libraries")).Select(l => l.Id).Order().ToArray();

    [Fact]
    public async Task ByDefault_EveryoneSeesEverything()
    {
        using var s = await Start();
        Assert.Equal(["musica", "pelis", "series"], await Ids(s, "beto"));
        Assert.Equal(2, (await Get<QueueTrackDto[]>(s, "beto", "/api/music/tracks")).Length);
    }

    [Fact]
    public async Task APrivateLibrary_DoesNotExistForOthers_InAnyWay()
    {
        using var s = await Start();
        var track = (await Get<QueueTrackDto[]>(s, "root", "/api/music/tracks"))[0];
        Assert.Equal(HttpStatusCode.NoContent, (await Put(s, "root", "/api/libraries/musica/access", new LibraryAccessBody("ana", false, []))).StatusCode);

        Assert.Equal(["pelis", "series"], await Ids(s, "beto"));
        Assert.Empty(await Get<QueueTrackDto[]>(s, "beto", "/api/music/tracks"));
        Assert.Empty(await Get<ArtistDto[]>(s, "beto", "/api/artists"));
        Assert.Empty((await Get<SearchHit[]>(s, "beto", "/api/search?q=Canci%C3%B3n")));
        foreach (var url in new[] { $"/api/albums/{track.AlbumId}", $"/api/artists/{track.ArtistId}", $"/api/stream/{track.Id}",
                     $"/api/covers/{track.AlbumId}", $"/api/track-covers/{track.Id}" })
            Assert.Equal(HttpStatusCode.NotFound, (await Call(s, "beto", HttpMethod.Get, url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Put(s, "beto", $"/api/ratings/{track.Id}", new RatingBody(5))).StatusCode);

        // El dueño y el administrador sí la ven, y se reproduce.
        Assert.Equal(["musica", "pelis", "series"], await Ids(s, "ana"));
        Assert.Equal(2, (await Get<QueueTrackDto[]>(s, "ana", "/api/music/tracks")).Length);
        Assert.Equal(HttpStatusCode.OK, (await Call(s, "ana", HttpMethod.Get, $"/api/stream/{track.Id}")).StatusCode);
        Assert.Equal(["musica", "pelis", "series"], await Ids(s, "root"));
    }

    [Fact]
    public async Task PrivateVideoLibraries_HideMoviesAndShowsAndTheirPlayback()
    {
        using var s = await Start();
        var movie = (await Get<MovieDto[]>(s, "root", "/api/movies")).Single();
        var show = (await Get<ShowDto[]>(s, "root", "/api/shows")).Single();
        var episode = (await Get<ShowDetailDto>(s, "root", $"/api/shows/{show.Id}")).Episodes[0];
        await Put(s, "root", "/api/libraries/pelis/access", new LibraryAccessBody("ana", false, []));
        await Put(s, "root", "/api/libraries/series/access", new LibraryAccessBody("ana", false, []));

        Assert.Empty(await Get<MovieDto[]>(s, "beto", "/api/movies"));
        Assert.Empty(await Get<ShowDto[]>(s, "beto", "/api/shows"));
        foreach (var url in new[] { $"/api/movies/{movie.Id}", $"/api/shows/{show.Id}", $"/api/episodes/{episode.Id}", $"/api/stream/{movie.Id}",
                     $"/api/stream/{episode.Id}", $"/api/images/{movie.Id}/poster" })
            Assert.Equal(HttpStatusCode.NotFound, (await Call(s, "beto", HttpMethod.Get, url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(s, "beto", HttpMethod.Post, $"/api/hls/{movie.Id}")).StatusCode);
        Assert.Empty(await Get<SearchHit[]>(s, "beto", "/api/search?q=Peli"));

        Assert.Single(await Get<MovieDto[]>(s, "ana", "/api/movies"));
        Assert.Equal(HttpStatusCode.OK, (await Call(s, "ana", HttpMethod.Get, $"/api/stream/{movie.Id}")).StatusCode);
    }

    [Fact]
    public async Task TheOwnerShares_WithKnownUsers_ButCannotChangeOwnershipOrOpenness()
    {
        using var s = await Start();
        await Put(s, "root", "/api/libraries/musica/access", new LibraryAccessBody("ana", false, []));

        Assert.Equal(HttpStatusCode.NotFound, (await Put(s, "beto", "/api/libraries/musica/share", new ShareBody(["beto"]))).StatusCode);   // para Beto no existe
        Assert.Equal(HttpStatusCode.Forbidden, (await Put(s, "ana", "/api/libraries/musica/access", new LibraryAccessBody("ana", true, []))).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await Put(s, "ana", "/api/libraries/musica/share", new ShareBody(["beto", "fantasma"]))).StatusCode);
        var mine = (await Get<LibraryDto[]>(s, "ana", "/api/libraries")).Single(l => l.Id == "musica");
        Assert.True(mine.Mine && mine.CanShare && !mine.CanManage && !mine.Everyone);
        Assert.Equal(["beto"], mine.SharedWith!.Select(u => u.Id));                                  // el desconocido se ignora

        var theirs = (await Get<LibraryDto[]>(s, "beto", "/api/libraries")).Single(l => l.Id == "musica");
        Assert.True(!theirs.Mine && !theirs.CanShare);
        Assert.Null(theirs.SharedWith);                                                                // solo el dueño ve con quién
        Assert.Equal("Ana", theirs.Owner);
        Assert.Equal(2, (await Get<QueueTrackDto[]>(s, "beto", "/api/music/tracks")).Length);
        Assert.Empty(await Get<QueueTrackDto[]>(s, "carla", "/api/music/tracks"));

        await Put(s, "ana", "/api/libraries/musica/share", new ShareBody([]));                       // la retira
        Assert.Empty(await Get<QueueTrackDto[]>(s, "beto", "/api/music/tracks"));
    }

    [Fact]
    public async Task OnlyTheAdministratorAssignsOwnersAndOpensLibraries()
    {
        using var s = await Start();
        Assert.Equal(HttpStatusCode.Forbidden, (await Put(s, "ana", "/api/libraries/musica/access", new LibraryAccessBody("ana", false, []))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Put(s, "root", "/api/libraries/nada/access", new LibraryAccessBody("ana", false, []))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Put(s, "root", "/api/libraries/musica/access", new LibraryAccessBody("fantasma", false, []))).StatusCode);

        await Put(s, "root", "/api/libraries/musica/access", new LibraryAccessBody("ana", false, ["carla"]));
        Assert.Equal(2, (await Get<QueueTrackDto[]>(s, "carla", "/api/music/tracks")).Length);          // usuarios que fija el administrador
        Assert.Empty(await Get<QueueTrackDto[]>(s, "beto", "/api/music/tracks"));
        await Put(s, "root", "/api/libraries/musica/access", new LibraryAccessBody("ana", true, []));  // abierta a todos
        Assert.Equal(2, (await Get<QueueTrackDto[]>(s, "beto", "/api/music/tracks")).Length);
    }

    [Fact]
    public async Task AdminSharingAnUnassignedLibrary_TakesItAsOwnerAndOpensItOnlyToThoseUsers()
    {
        using var s = await Start();
        await Put(s, "root", "/api/libraries/musica/share", new ShareBody(["ana"]));
        Assert.Equal(2, (await Get<QueueTrackDto[]>(s, "ana", "/api/music/tracks")).Length);
        Assert.Empty(await Get<QueueTrackDto[]>(s, "beto", "/api/music/tracks"));
    }

    [Fact]
    public async Task SharedPlaylists_NeverLeakTracksFromLibrariesTheViewerCannotSee()
    {
        using var s = await Start();
        var tracks = await Get<QueueTrackDto[]>(s, "root", "/api/music/tracks");
        await Put(s, "root", "/api/libraries/musica/access", new LibraryAccessBody("ana", false, ["beto"]));

        var made = await Call(s, "ana", HttpMethod.Post, "/api/playlists", new PlaylistBody("Mezcla", null, tracks.Select(t => t.Id).ToList()));
        var id = (await made.Content.ReadFromJsonAsync<PlaylistSummaryDto>())!.Id;
        var smart = await Call(s, "ana", HttpMethod.Post, "/api/playlists",
            new PlaylistBody("Todo", new SmartDto("all", [new RuleDto("year", "gt", "0")]), null));
        var smartId = (await smart.Content.ReadFromJsonAsync<PlaylistSummaryDto>())!.Id;
        await Put(s, "ana", $"/api/playlists/{id}/share", new ShareBody(["beto", "carla"]));
        await Put(s, "ana", $"/api/playlists/{smartId}/share", new ShareBody(["carla"]));

        Assert.Equal(2, (await Get<PlaylistDetailDto>(s, "beto", $"/api/playlists/{id}")).Tracks.Count);        // Beto sí ve esa biblioteca
        Assert.Empty((await Get<PlaylistDetailDto>(s, "carla", $"/api/playlists/{id}")).Tracks);                // Carla no
        Assert.Empty((await Get<PlaylistDetailDto>(s, "carla", $"/api/playlists/{smartId}")).Tracks);
        Assert.Equal(0, (await Get<PlaylistSummaryDto[]>(s, "carla", "/api/playlists")).Single(p => p.Id == id).Tracks);
        // Y no puede colarse pistas ajenas en una propia.
        var own = await Call(s, "carla", HttpMethod.Post, "/api/playlists", new PlaylistBody("Mía", null, [tracks[0].Id]));
        Assert.Equal(HttpStatusCode.BadRequest, own.StatusCode);
    }

    [Fact]
    public async Task Users_AreRegisteredOnTheirFirstRequest()
    {
        using var s = new ServerFixture(users: true);
        await Get<ServerFixtureStatus>(s, "dani", "/api/status");
        Assert.DoesNotContain("dani", (await Get<UserDto[]>(s, "root", "/api/users")).Select(u => u.Id));   // /status es abierta: no registra
        await Get<LibraryDto[]>(s, "dani", "/api/libraries");
        Assert.Contains("dani", (await Get<UserDto[]>(s, "root", "/api/users")).Select(u => u.Id));
    }
}

/// <summary>Solo para leer la respuesta de /api/status sin depender de su forma.</summary>
public sealed record ServerFixtureStatus(string Name);
