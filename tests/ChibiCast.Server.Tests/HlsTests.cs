using System.Net;
using System.Net.Http.Json;

namespace ChibiCast.Server;

public class HlsTests
{
    private static async Task<(MovieDto Movie, MovieDetailDto Detail)> FirstMovie(ServerFixture s)
    {
        await s.ScanAsync();
        var movie = (await s.GetAsync<MovieDto[]>("/api/movies"))[0];
        return (movie, await s.GetAsync<MovieDetailDto>($"/api/movies/{movie.Id}"));
    }

    [Fact]
    public async Task Start_ReturnsPlaylistAndSegmentsAreServed()
    {
        using var s = new ServerFixture();
        var (movie, _) = await FirstMovie(s);

        var r = await s.Client.PostAsync($"/api/hls/{movie.Id}", null);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var url = (await r.Content.ReadFromJsonAsync<HlsDto>())!.Url;
        Assert.Matches(@"^/api/hls/[0-9a-f]{16}/index\.m3u8$", url);

        var list = await s.Client.GetAsync(url);
        Assert.Equal("application/vnd.apple.mpegurl", list.Content.Headers.ContentType?.MediaType);
        Assert.Contains("seg00000.ts", await list.Content.ReadAsStringAsync());

        var seg = await s.Client.GetAsync(url.Replace("index.m3u8", "seg00000.ts"));
        Assert.Equal("segmento-uno", await seg.Content.ReadAsStringAsync());
        Assert.Equal("video/mp2t", seg.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Start_UsesTheDefaultVariantOrTheAskedOne_AndTheHeight()
    {
        using var s = new ServerFixture();
        var (movie, detail) = await FirstMovie(s);

        await s.Client.PostAsync($"/api/hls/{movie.Id}", null);
        await s.Client.PostAsync($"/api/hls/{movie.Id}?variant={detail.Variants[1].FileId}&height=480", null);

        Assert.EndsWith("1080p.mkv", s.Encoder.Calls[0].Input);
        Assert.Null(s.Encoder.Calls[0].Height);
        Assert.EndsWith("720p.mkv", s.Encoder.Calls[1].Input);
        Assert.Equal(480, s.Encoder.Calls[1].Height);
    }

    [Fact]
    public async Task SameFileAndHeight_ReusesTheSession()
    {
        using var s = new ServerFixture();
        var (movie, _) = await FirstMovie(s);

        var a = (await (await s.Client.PostAsync($"/api/hls/{movie.Id}?height=720", null)).Content.ReadFromJsonAsync<HlsDto>())!.Url;
        var b = (await (await s.Client.PostAsync($"/api/hls/{movie.Id}?height=720", null)).Content.ReadFromJsonAsync<HlsDto>())!.Url;

        Assert.Equal(a, b);
        Assert.Single(s.Encoder.Calls);
    }

    [Fact]
    public async Task WithoutFfmpeg_Answers501_AndStatusSaysSo()
    {
        using var s = new ServerFixture();
        s.Encoder.Available = false;
        var (movie, _) = await FirstMovie(s);

        Assert.Equal(HttpStatusCode.NotImplemented, (await s.Client.PostAsync($"/api/hls/{movie.Id}", null)).StatusCode);
        Assert.False((await s.GetAsync<StatusDto>("/api/status")).Hls);
    }

    [Fact]
    public async Task UnknownFileOrFailedEncoder_AreErrors()
    {
        using var s = new ServerFixture();
        var (movie, _) = await FirstMovie(s);

        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.PostAsync("/api/hls/nope", null)).StatusCode);

        s.Encoder.FailToProduce = true;
        Assert.Equal(HttpStatusCode.BadGateway, (await s.Client.PostAsync($"/api/hls/{movie.Id}", null)).StatusCode);
    }

    [Theory]
    [InlineData("..%2Fconfig.json")]
    [InlineData("index.m3u8.txt")]
    [InlineData("seg00000.mp4")]
    [InlineData("a b.ts")]
    public async Task Files_AreStrictlyValidated(string name)
    {
        using var s = new ServerFixture();
        var (movie, _) = await FirstMovie(s);
        var url = (await (await s.Client.PostAsync($"/api/hls/{movie.Id}", null)).Content.ReadFromJsonAsync<HlsDto>())!.Url;
        var token = url.Split('/')[3];

        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync($"/api/hls/{token}/{name}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync($"/api/hls/0000000000000000/index.m3u8")).StatusCode);
    }

    [Fact]
    public async Task Hls_RequiresAccess()
    {
        using var s = new ServerFixture("clave");

        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.PostAsync("/api/hls/x", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.GetAsync("/api/hls/0000000000000000/index.m3u8")).StatusCode);
    }

    [Fact]
    public async Task IdleSessions_AreStoppedAndTheirFolderRemoved_AndMaxIsEnforced()
    {
        var dir = Path.Combine(Path.GetTempPath(), "chibicast-hls-" + Guid.NewGuid().ToString("N"));
        try
        {
            var enc = new FakeEncoder();
            using var m = new HlsManager(enc, dir, idle: TimeSpan.FromMinutes(5), max: 2);

            var t1 = (await m.StartAsync("f1", "/x/1.mkv", 0, default))!;
            var t2 = (await m.StartAsync("f2", "/x/2.mkv", 0, default))!;
            Assert.Equal(2, m.ActiveSessions);

            await m.StartAsync("f3", "/x/3.mkv", 0, default);         // supera el máximo: se expulsa la más antigua
            Assert.Equal(2, m.ActiveSessions);
            Assert.True(enc.Jobs[0].Stopped);
            Assert.False(Directory.Exists(Path.Combine(dir, t1)));
            Assert.NotNull(m.Resolve(t2, "index.m3u8"));

            m.Sweep(DateTime.UtcNow.AddMinutes(10));
            Assert.Equal(0, m.ActiveSessions);
            Assert.All(enc.Jobs, j => Assert.True(j.Stopped));
            Assert.Empty(Directory.GetDirectories(dir));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void FfmpegArguments_AreSeparateAndScaleOnlyWhenAsked()
    {
        var plain = FfmpegEncoder.Arguments("/v/mi peli; rm -rf.mkv", "/out", null);
        Assert.Contains("/v/mi peli; rm -rf.mkv", plain);                       // un único argumento, sin intérprete
        Assert.DoesNotContain("-vf", plain);

        var scaled = FfmpegEncoder.Arguments("/v/a.mkv", "/out", 720);
        Assert.Equal("scale=-2:'min(ih,720)'", scaled[scaled.IndexOf("-vf") + 1]);
        Assert.Contains("libx264", scaled);
        Assert.Contains("hls", scaled);
    }
}

public class MusicOrganizationSwitchTests
{
    [Fact]
    public async Task ByDefault_TemplatesAreIgnored_AndNothingIsMoved()
    {
        using var s = new ServerFixture();
        var original = Path.Combine(s.Root, "media", "musica", "Artista", "Álbum (2005)", "01 - Canción Uno.mp3");

        var scan = await s.ScanAsync();

        Assert.Empty(scan.Problems);
        Assert.True(File.Exists(original));
    }

    [Fact]
    public async Task Enabled_TemplatesApply()
    {
        using var s = new ServerFixture(organizeMusic: true);

        await s.ScanAsync();

        Assert.False(File.Exists(Path.Combine(s.Root, "media", "musica", "Artista", "Álbum (2005)", "01 - Canción Uno.mp3")));
        Assert.True(File.Exists(Path.Combine(s.Root, "media", "musica", "Artista", "Canción Uno.mp3")));
    }
}

public class ConfigTests
{
    [Fact]
    public void ExtraPaths_BecomeSeparateLibrariesWithDerivedIds()
    {
        var c = new LibraryConfig { Id = "pelis", Name = "Películas", Kind = LibraryKind.Movies, Path = "/a", Paths = ["/b", " ", "/c"] };

        var libs = c.ToLibraries(organize: false).ToList();

        Assert.Equal(["pelis", "pelis-2", "pelis-3"], libs.Select(l => l.Id));
        Assert.Equal(["/a", "/b", "/c"], libs.Select(l => l.Path));
        Assert.All(libs, l => Assert.Equal("Películas", l.Name));
        Assert.All(libs, l => Assert.True(Ids.IsValidLibraryId(l.Id)));
    }

    [Fact]
    public void Template_OnlyAppliesWhenOrganizationIsEnabled()
    {
        var c = new LibraryConfig { Id = "m", Kind = LibraryKind.Music, Path = "/m", Template = "${titulo}" };

        Assert.Null(c.ToLibraries(organize: false).Single().Template);
        Assert.Equal("${titulo}", c.ToLibraries(organize: true).Single().Template);
    }
}
