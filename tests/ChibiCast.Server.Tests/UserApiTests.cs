using System.Net;
using System.Net.Http.Json;

namespace ChibiCast.Server;

public class UserApiTests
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

    private static async Task<(ServerFixture S, QueueTrackDto[] Tracks)> Start()
    {
        var s = new ServerFixture(users: true);
        (await Call(s, "root", HttpMethod.Post, "/api/scan")).EnsureSuccessStatusCode();
        var tracks = await Get<QueueTrackDto[]>(s, "ana", "/api/music/tracks");
        return (s, tracks);
    }

    private static HttpMethod Put => HttpMethod.Put;

    [Fact]
    public async Task EveryEndpointNeedsAnIdentity()
    {
        using var s = new ServerFixture(token: "clave");
        foreach (var url in new[] { "/api/me", "/api/users", "/api/playlists", "/api/music/tracks" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.PutAsJsonAsync("/api/ratings/x", new RatingBody(3))).StatusCode);
    }

    [Fact]
    public async Task WithTheSingleKey_EveryoneIsTheSameLocalUser()
    {
        using var s = new ServerFixture();
        var me = await s.GetAsync<MeDto>("/api/me");
        Assert.Equal("local", me.Id);
    }

    [Fact]
    public async Task PlayAll_ListsTheWholeLibrary_InOrderOrShuffled()
    {
        var (s, tracks) = await Start();
        using var _ = s;
        Assert.Equal(["Canción Uno", "Canción Dos"], tracks.Select(t => t.Title));      // 1 y 2 por número
        Assert.All(tracks, t => Assert.Equal(("Artista", "Álbum"), (t.Artist, t.Album)));
        var random = await Get<QueueTrackDto[]>(s, "ana", "/api/music/tracks?order=random");
        Assert.Equal(tracks.Select(t => t.Id).Order(), random.Select(t => t.Id).Order());
        Assert.Single(await Get<QueueTrackDto[]>(s, "ana", "/api/music/tracks?limit=1"));
    }

    [Fact]
    public async Task Ratings_ArePerUser_AndShowInAlbumsAndQueues()
    {
        var (s, tracks) = await Start();
        using var _ = s;
        var id = tracks[0].Id;
        Assert.Equal(HttpStatusCode.NoContent, (await Call(s, "ana", Put, $"/api/ratings/{id}", new RatingBody(4))).StatusCode);

        Assert.Equal(4, (await Get<QueueTrackDto[]>(s, "ana", "/api/music/tracks"))[0].Rating);
        Assert.Equal(0, (await Get<QueueTrackDto[]>(s, "beto", "/api/music/tracks"))[0].Rating);       // la nota es de Ana
        var album = tracks[0].AlbumId;
        Assert.Equal(4, (await Get<AlbumDetailDto>(s, "ana", $"/api/albums/{album}")).Tracks.First(t => t.Id == id).Rating);
        Assert.Equal(0, (await Get<AlbumDetailDto>(s, "beto", $"/api/albums/{album}")).Tracks.First(t => t.Id == id).Rating);

        await Call(s, "ana", Put, $"/api/ratings/{id}", new RatingBody(0));                           // quitar la nota
        Assert.Equal(0, (await Get<QueueTrackDto[]>(s, "ana", "/api/music/tracks"))[0].Rating);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(s, "ana", Put, $"/api/ratings/{id}", new RatingBody(6))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(s, "ana", Put, $"/api/ratings/{id}", new RatingBody(-1))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(s, "ana", Put, "/api/ratings/nada", new RatingBody(3))).StatusCode);
    }

    [Fact]
    public async Task ManualPlaylist_CreateAppendReorderRenameDelete()
    {
        var (s, tracks) = await Start();
        using var _ = s;
        var (a, b) = (tracks[0].Id, tracks[1].Id);
        var created = await Call(s, "ana", HttpMethod.Post, "/api/playlists", new PlaylistBody("Coche", null, [a]));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<PlaylistSummaryDto>())!.Id;

        await Call(s, "ana", HttpMethod.Post, $"/api/playlists/{id}/tracks", new TracksBody([b, a]));
        Assert.Equal([a, b, a], (await Get<PlaylistDetailDto>(s, "ana", $"/api/playlists/{id}")).Tracks.Select(t => t.Id));   // repetidas permitidas

        await Call(s, "ana", Put, $"/api/playlists/{id}/tracks", new TracksBody([b, a]));                // reordenar y quitar
        Assert.Equal([b, a], (await Get<PlaylistDetailDto>(s, "ana", $"/api/playlists/{id}")).Tracks.Select(t => t.Id));

        Assert.Equal(HttpStatusCode.NoContent, (await Call(s, "ana", Put, $"/api/playlists/{id}", new PlaylistBody("Viaje", null, null))).StatusCode);
        var list = await Get<PlaylistSummaryDto[]>(s, "ana", "/api/playlists");
        Assert.Equal(("Viaje", 2, true, false), (list[0].Name, list[0].Tracks, list[0].Mine, list[0].Smart));

        Assert.Equal(HttpStatusCode.BadRequest, (await Call(s, "ana", HttpMethod.Post, $"/api/playlists/{id}/tracks", new TracksBody(["nada"]))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Call(s, "ana", HttpMethod.Delete, $"/api/playlists/{id}")).StatusCode);
        Assert.Empty(await Get<PlaylistSummaryDto[]>(s, "ana", "/api/playlists"));
    }

    [Fact]
    public async Task Playlist_Validation()
    {
        var (s, tracks) = await Start();
        using var _ = s;
        var post = (object body) => Call(s, "ana", HttpMethod.Post, "/api/playlists", body);
        Assert.Equal(HttpStatusCode.BadRequest, (await post(new PlaylistBody("", null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await post(new PlaylistBody(new string('x', 101), null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await post(new PlaylistBody("x", null, ["nada"]))).StatusCode);
        var bad = new SmartDto("all", [new RuleDto("colour", "contains", "x")]);
        Assert.Equal(HttpStatusCode.BadRequest, (await post(new PlaylistBody("x", bad, null))).StatusCode);
        var ok = new SmartDto("all", [new RuleDto("title", "contains", "x")]);
        Assert.Equal(HttpStatusCode.BadRequest, (await post(new PlaylistBody("x", ok, [tracks[0].Id]))).StatusCode);   // inteligente con pistas fijas
        Assert.Equal(HttpStatusCode.NotFound, (await Call(s, "ana", HttpMethod.Get, "/api/playlists/nada")).StatusCode);
    }

    [Fact]
    public async Task SmartPlaylist_IsComputedForTheViewer_AndRulesCanBeEdited()
    {
        var (s, tracks) = await Start();
        using var _ = s;
        await Call(s, "ana", Put, $"/api/ratings/{tracks[1].Id}", new RatingBody(5));
        var rules = new SmartDto("all", [new RuleDto("rating", "ge", "4")], "title");
        var r = await Call(s, "ana", HttpMethod.Post, "/api/playlists", new PlaylistBody("Favoritas", rules, null));
        var summary = (await r.Content.ReadFromJsonAsync<PlaylistSummaryDto>())!;
        Assert.True(summary.Smart);

        var detail = await Get<PlaylistDetailDto>(s, "ana", $"/api/playlists/{summary.Id}");
        Assert.Equal(["Canción Dos"], detail.Tracks.Select(t => t.Title));
        Assert.Equal("rating", detail.Rules!.Rules[0].Field);

        // Compartida con Beto: se evalúa con SUS notas (no ve las de Ana).
        await Get<MeDto>(s, "beto", "/api/me");
        await Call(s, "ana", Put, $"/api/playlists/{summary.Id}/share", new ShareBody(["beto"]));
        Assert.Empty((await Get<PlaylistDetailDto>(s, "beto", $"/api/playlists/{summary.Id}")).Tracks);
        await Call(s, "beto", Put, $"/api/ratings/{tracks[0].Id}", new RatingBody(4));
        Assert.Equal(["Canción Uno"], (await Get<PlaylistDetailDto>(s, "beto", $"/api/playlists/{summary.Id}")).Tracks.Select(t => t.Title));

        var edited = new SmartDto("any", [new RuleDto("title", "contains", "canci")], "title", 1);
        Assert.Equal(HttpStatusCode.NoContent, (await Call(s, "ana", Put, $"/api/playlists/{summary.Id}", new PlaylistBody(null, edited, null))).StatusCode);
        Assert.Equal(["Canción Dos"], (await Get<PlaylistDetailDto>(s, "ana", $"/api/playlists/{summary.Id}")).Tracks.Select(t => t.Title));   // límite 1, por título
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(s, "ana", Put, $"/api/playlists/{summary.Id}", new PlaylistBody(null, new SmartDto("all", [], "title"), null))).StatusCode);
        // No se pueden meter pistas a mano en una inteligente.
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(s, "ana", HttpMethod.Post, $"/api/playlists/{summary.Id}/tracks", new TracksBody([tracks[0].Id]))).StatusCode);
    }

    [Fact]
    public async Task Sharing_GivesReadOnlyAccess_AndTheRecipientCanLeave()
    {
        var (s, tracks) = await Start();
        using var _ = s;
        var made = await Call(s, "ana", HttpMethod.Post, "/api/playlists", new PlaylistBody("Para Beto", null, [tracks[0].Id]));
        var id = (await made.Content.ReadFromJsonAsync<PlaylistSummaryDto>())!.Id;

        Assert.Equal(HttpStatusCode.NotFound, (await Call(s, "beto", HttpMethod.Get, $"/api/playlists/{id}")).StatusCode);   // aún no
        Assert.Equal(["Beto", "Root"], (await Get<UserDto[]>(s, "ana", "/api/users")).Select(u => u.Name));   // quien escaneó también es usuario                          // Beto ya fue visto
        Assert.Empty(await Get<UserDto[]>(s, "ana", "/api/users?x=1").ContinueWith(t => t.Result.Where(u => u.Id == "ana")));

        await Call(s, "ana", Put, $"/api/playlists/{id}/share", new ShareBody(["beto", "ana", "fantasma"]));     // se ignoran ella misma y los desconocidos
        var detail = await Get<PlaylistDetailDto>(s, "ana", $"/api/playlists/{id}");
        Assert.Equal(["beto"], detail.SharedWith.Select(u => u.Id));

        var seen = await Get<PlaylistDetailDto>(s, "beto", $"/api/playlists/{id}");
        Assert.Equal((false, "Ana"), (seen.Mine, seen.Owner));
        Assert.Empty(seen.SharedWith);                                                                            // solo el dueño ve con quién
        var list = await Get<PlaylistSummaryDto[]>(s, "beto", "/api/playlists");
        Assert.Equal(("Para Beto", false, "Ana"), (list[0].Name, list[0].Mine, list[0].Owner));

        // Solo lectura: Beto no puede cambiarla, compartirla ni cambiar sus pistas.
        Assert.Equal(HttpStatusCode.NotFound, (await Call(s, "beto", Put, $"/api/playlists/{id}", new PlaylistBody("Mía", null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(s, "beto", Put, $"/api/playlists/{id}/tracks", new TracksBody([]))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(s, "beto", Put, $"/api/playlists/{id}/share", new ShareBody(["ana"]))).StatusCode);

        // «Borrar» siendo el invitado solo la deja de ver; la de Ana sigue.
        Assert.Equal(HttpStatusCode.NoContent, (await Call(s, "beto", HttpMethod.Delete, $"/api/playlists/{id}")).StatusCode);
        Assert.Empty(await Get<PlaylistSummaryDto[]>(s, "beto", "/api/playlists"));
        var after = await Get<PlaylistDetailDto>(s, "ana", $"/api/playlists/{id}");
        Assert.Empty(after.SharedWith);
        Assert.Single(after.Tracks);
    }
}
