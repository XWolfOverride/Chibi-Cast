using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace ChibiCast.Server;

public class ApiTests
{
    [Fact]
    public async Task Scan_PopulatesLibrariesAndLists()
    {
        using var s = new ServerFixture();

        var scan = await s.ScanAsync();

        Assert.Equal((1, 1, 1), (scan.Movies, scan.Shows, scan.Artists));
        Assert.Empty(scan.Problems);
        var libs = await s.GetAsync<LibraryDto[]>("/api/libraries");
        Assert.Equal(["Movies", "Series", "Music"], libs.Select(l => l.Kind));
    }

    [Fact]
    public async Task Movies_ListAndDetail_WithVariantsBestFirst()
    {
        using var s = new ServerFixture();
        await s.ScanAsync();

        var movie = Assert.Single(await s.GetAsync<MovieDto[]>("/api/movies"));
        Assert.Equal(("Peli", 2000, 2), (movie.Title, movie.Year, movie.Variants));

        var detail = await s.GetAsync<MovieDetailDto>($"/api/movies/{movie.Id}");
        Assert.Equal([1080, 720], detail.Variants.Select(v => v.Height));
        Assert.True(detail.Variants[0].IsDefault);
        Assert.Equal("MKV", detail.Variants[0].Name);                  // el formato, nunca el nombre del fichero
        Assert.Null(detail.Meta);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync("/api/movies/nope")).StatusCode);
    }

    [Fact]
    public async Task Shows_EpisodesAreOrdered()
    {
        using var s = new ServerFixture();
        await s.ScanAsync();

        var show = Assert.Single(await s.GetAsync<ShowDto[]>("/api/shows"));
        Assert.Equal(2, show.Episodes);
        var detail = await s.GetAsync<ShowDetailDto>($"/api/shows/{show.Id}");
        Assert.Equal([(1, 1), (1, 2)], detail.Episodes.Select(e => (e.Season, e.Number)));

        var ep = await s.GetAsync<EpisodeDetailDto>($"/api/episodes/{detail.Episodes[0].Id}");
        Assert.Equal(("Mi Serie", ""), (ep.ShowTitle, ep.Title));       // sin ficha: el título no sale del nombre del fichero
    }

    [Fact]
    public async Task Music_ArtistAlbumTracks()
    {
        using var s = new ServerFixture();
        await s.ScanAsync();

        var artist = Assert.Single(await s.GetAsync<ArtistDto[]>("/api/artists"));
        var detail = await s.GetAsync<ArtistDetailDto>($"/api/artists/{artist.Id}");
        var album = Assert.Single(detail.Albums);
        Assert.Equal(("Álbum", 2005, 2), (album.Title, album.Year, album.Tracks));

        var tracks = await s.GetAsync<AlbumDetailDto>($"/api/albums/{album.Id}");
        Assert.Equal(["Canción Uno", "Canción Dos"], tracks.Tracks.Select(t => t.Title));
    }

    [Fact]
    public async Task Search_ReturnsKindsAsText()
    {
        using var s = new ServerFixture();
        await s.ScanAsync();

        var json = await s.Client.GetStringAsync("/api/search?q=cancion");
        Assert.Contains("\"kind\":\"Track\"", json);
        Assert.Contains("Canción Uno", json);
        Assert.Equal("[]", await s.Client.GetStringAsync("/api/search?q="));
    }

    [Fact]
    public async Task Stream_ServesTheDefaultVariantAndAskedVariant_WithRanges()
    {
        using var s = new ServerFixture();
        await s.ScanAsync();
        var movie = (await s.GetAsync<MovieDto[]>("/api/movies"))[0];
        var detail = await s.GetAsync<MovieDetailDto>($"/api/movies/{movie.Id}");

        Assert.Equal("pelicula grande, mucho más larga que la otra", await s.Client.GetStringAsync($"/api/stream/{movie.Id}"));
        Assert.Equal("pelicula pequeña",
            await s.Client.GetStringAsync($"/api/stream/{movie.Id}?variant={detail.Variants[1].FileId}"));

        using var req = new HttpRequestMessage(HttpMethod.Get, $"/api/stream/{movie.Id}");
        req.Headers.Range = new RangeHeaderValue(0, 7);
        var r = await s.Client.SendAsync(req);
        Assert.Equal(HttpStatusCode.PartialContent, r.StatusCode);
        Assert.Equal("pelicula", await r.Content.ReadAsStringAsync());
        Assert.Equal("video/x-matroska", r.Content.Headers.ContentType?.MediaType);
        Assert.Equal("bytes", string.Join(',', r.Headers.AcceptRanges));
    }

    [Fact]
    public async Task Stream_PlaysTracks_AndRejectsUnknownOrForeignIds()
    {
        using var s = new ServerFixture();
        await s.ScanAsync();
        var artist = (await s.GetAsync<ArtistDto[]>("/api/artists"))[0];
        var album = (await s.GetAsync<ArtistDetailDto>($"/api/artists/{artist.Id}")).Albums[0];
        var track = (await s.GetAsync<AlbumDetailDto>($"/api/albums/{album.Id}")).Tracks[0];

        var r = await s.Client.GetAsync($"/api/stream/{track.Id}");
        Assert.Equal("audio uno", await r.Content.ReadAsStringAsync());
        Assert.Equal("audio/mpeg", r.Content.Headers.ContentType?.MediaType);

        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync("/api/stream/nope")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync("/api/stream/..%2F..%2Fconfig.json")).StatusCode);
        // Una variante que no es de la obra no abre otro fichero: se sirve el propio.
        Assert.Equal(HttpStatusCode.OK, (await s.Client.GetAsync($"/api/stream/{track.Id}?variant=nope")).StatusCode);
    }

    [Fact]
    public async Task Responses_NeverLeakServerPaths()
    {
        using var s = new ServerFixture();
        await s.ScanAsync();
        var movie = (await s.GetAsync<MovieDto[]>("/api/movies"))[0];

        foreach (var url in new[] { "/api/movies", $"/api/movies/{movie.Id}", "/api/libraries", "/api/search?q=peli", "/api/status" })
        {
            var body = await s.Client.GetStringAsync(url);
            Assert.DoesNotContain(s.Root.Replace("\\", "\\\\"), body);
            Assert.DoesNotContain("media", body.Replace("Media", ""), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task WebClient_IsServedFromTheServer()
    {
        using var s = new ServerFixture();

        var index = await s.Client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, index.StatusCode);
        Assert.Contains("Chibi Cast", await index.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await s.Client.GetAsync("/app.js")).StatusCode);
    }

    [Fact]
    public async Task Scan_ReportsMissingLibrariesAsProblems()
    {
        using var s = new ServerFixture();
        Directory.Delete(Path.Combine(s.Root, "media", "musica"), recursive: true);

        var scan = await s.ScanAsync();

        Assert.Single(scan.Problems);
        // Una biblioteca no disponible se conserva intacta: si el escaneo de arranque llegó a indexarla, sus artistas siguen.
    }
}

public class AccessTests
{
    [Fact]
    public async Task WithoutToken_ApiIsOpen_AndStatusSaysSo()
    {
        using var s = new ServerFixture();

        var status = await s.GetAsync<StatusDto>("/api/status");

        Assert.False(status.AuthRequired);
        Assert.True(status.Authorized);
        Assert.Equal(HttpStatusCode.OK, (await s.Client.GetAsync("/api/movies")).StatusCode);
    }

    [Fact]
    public async Task WithToken_ApiRequiresItBut_StatusLoginAndWebClientAreOpen()
    {
        using var s = new ServerFixture("clave-secreta");

        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.GetAsync("/api/movies")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.PostAsync("/api/scan", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.GetAsync("/api/stream/x")).StatusCode);

        var status = await s.GetAsync<StatusDto>("/api/status");
        Assert.True(status.AuthRequired);
        Assert.False(status.Authorized);
        Assert.Equal(HttpStatusCode.OK, (await s.Client.GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task Login_WrongTokenFails_RightTokenSetsAnHttpOnlyCookie()
    {
        using var s = new ServerFixture("clave-secreta");

        var bad = await s.Client.PostAsJsonAsync("/api/login", new LoginRequest("otra"));
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.PostAsJsonAsync("/api/login", new LoginRequest(null))).StatusCode);

        var ok = await s.Client.PostAsJsonAsync("/api/login", new LoginRequest("clave-secreta"));
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);
        var cookie = Assert.Single(ok.Headers.GetValues("Set-Cookie"));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(HttpStatusCode.OK, (await s.Client.GetAsync("/api/movies")).StatusCode);   // el cliente guarda la cookie
        Assert.True((await s.GetAsync<StatusDto>("/api/status")).Authorized);
    }

    [Fact]
    public async Task Bearer_WorksWithoutCookie_AndWrongBearerDoesNot()
    {
        using var s = new ServerFixture("clave-secreta");

        using var good = new HttpRequestMessage(HttpMethod.Get, "/api/libraries");
        good.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "clave-secreta");
        Assert.Equal(HttpStatusCode.OK, (await s.Client.SendAsync(good)).StatusCode);

        using var bad = new HttpRequestMessage(HttpMethod.Get, "/api/libraries");
        bad.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "clave-secreta-2");
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.SendAsync(bad)).StatusCode);
    }
}
