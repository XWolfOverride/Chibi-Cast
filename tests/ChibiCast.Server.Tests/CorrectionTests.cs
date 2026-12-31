using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;

namespace ChibiCast.Server;

/// <summary>Fuente de metadatos de mentira: devuelve fichas con el título «Ficha {id}».</summary>
public sealed class FakeSource : IMetadataProvider
{
    public string Name => "tmdb";
    public List<string> Searches { get; } = [];

    public Task<IReadOnlyList<Candidate>> SearchMovieAsync(string title, int? year, CancellationToken ct = default)
    {
        Searches.Add(title);
        return Task.FromResult<IReadOnlyList<Candidate>>([new Candidate("603", "Matrix", "The Matrix", 1999, Poster: "/p1.jpg"),
            new Candidate("604", "Sin carátula", null, 2003, Poster: "/../x.jpg")]);
    }

    public Task<IReadOnlyList<Candidate>> SearchShowAsync(string title, int? year, CancellationToken ct = default) =>
        SearchMovieAsync(title, year, ct);

    private static WorkMeta Card(string id) => new("tmdb", id, "Ficha " + id, null, 2001, "Sinopsis " + id, 7.5, ["Drama"], 100,
        "/p1.jpg", null, "high", DateTime.UtcNow);

    public Task<WorkMeta?> GetMovieAsync(string id, CancellationToken ct = default) => Task.FromResult<WorkMeta?>(Card(id));
    public Task<WorkMeta?> GetShowAsync(string id, CancellationToken ct = default) => Task.FromResult<WorkMeta?>(Card(id));
    public Task<IReadOnlyList<string>> AlternativeTitlesAsync(bool show, string id, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<string>>([]);
    public Task<IReadOnlyDictionary<int, EpisodeMeta>> GetSeasonAsync(string showId, int season, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<int, EpisodeMeta>>(new Dictionary<int, EpisodeMeta>());
}

public class CorrectionTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 9, 9];

    private static async Task<string> OnlyMovie(ServerFixture s)
    {
        await s.ScanAsync();
        return (await s.GetAsync<MovieDto[]>("/api/movies")).First().Id;
    }

    private static MultipartFormDataContent Form(string title, params (string Name, byte[] Bytes, string File)[] files)
    {
        var form = new MultipartFormDataContent { { new StringContent(title), "title" }, { new StringContent("Otro título"), "originalTitle" },
            { new StringContent("2001"), "year" }, { new StringContent("Una descripción"), "overview" },
            { new StringContent("Drama, Misterio"), "genres" }, { new StringContent("95"), "runtime" } };
        foreach (var (name, bytes, file) in files) form.Add(new ByteArrayContent(bytes), name, file);
        return form;
    }

    [Fact]
    public async Task Corrections_RequireAccess()
    {
        using var s = new ServerFixture(token: "clave");
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.GetAsync("/api/meta/x/editor")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.PutAsync("/api/meta/x/manual", Form("t"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.DeleteAsync("/api/meta/x")).StatusCode);
    }

    [Fact]
    public async Task Editor_SuggestsACleanQuery_AndSearchReturnsOnlySafePosters()
    {
        using var s = new ServerFixture();
        var id = await OnlyMovie(s);
        var editor = await s.GetAsync<EditorDto>($"/api/meta/{id}/editor");
        Assert.Equal(("movie", true, 2000), (editor.Kind, editor.CanSearch, editor.SuggestedYear));

        var found = await s.GetAsync<CandidateDto[]>($"/api/meta/{id}/search?q=matrix&year=1999");
        Assert.Equal(["p1.jpg", null], found.Select(c => c.Poster));
        Assert.Equal(["matrix"], s.Source.Searches);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync("/api/meta/nada/search?q=x")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Client.GetAsync($"/api/meta/{id}/search?q=%20")).StatusCode);
    }

    [Fact]
    public async Task ChoosingASourceCard_ReplacesTheCard_AndRejectsNonNumericIds()
    {
        using var s = new ServerFixture();
        var id = await OnlyMovie(s);
        var ok = await s.Client.PutAsJsonAsync($"/api/meta/{id}/tmdb", new TmdbChoice("603"));
        Assert.True(ok.StatusCode == HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
        var m = (await s.GetAsync<MovieDto[]>("/api/movies")).First(x => x.Id == id);
        Assert.Equal(("Ficha 603", true), (m.Title, m.HasPoster));
        Assert.Equal("manual", s.Services.GetRequiredService<MetadataStore>().Work(id)!.Confidence);   // no se vuelve a tocar

        foreach (var bad in new[] { "../x", "12a", "", null })
            Assert.Equal(HttpStatusCode.BadRequest, (await s.Client.PutAsJsonAsync($"/api/meta/{id}/tmdb", new TmdbChoice(bad))).StatusCode);
    }

    [Fact]
    public async Task ManualCard_StoresTextAndImages_AndServesThem()
    {
        using var s = new ServerFixture();
        var id = await OnlyMovie(s);
        var put = await s.Client.PutAsync($"/api/meta/{id}/manual", Form("Mi peli", ("poster", Jpeg, "c.jpg"), ("backdrop", Png, "f.png")));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var detail = await s.GetAsync<MovieDetailDto>($"/api/movies/{id}");
        Assert.Equal(("Mi peli", 2001), (detail.Title, detail.Year));
        Assert.Equal(("Otro título", "Una descripción", 95, true, true),
            (detail.Meta!.OriginalTitle, detail.Meta.Overview, detail.Meta.Runtime, detail.Meta.HasPoster, detail.Meta.HasBackdrop));
        Assert.Equal(["Drama", "Misterio"], detail.Meta.Genres);

        var poster = await s.Client.GetAsync($"/api/images/{id}/poster");
        Assert.Equal("image/jpeg", poster.Content.Headers.ContentType!.MediaType);
        Assert.Equal(Jpeg, await poster.Content.ReadAsByteArrayAsync());
        Assert.Equal("image/png", (await s.Client.GetAsync($"/api/images/{id}/backdrop")).Content.Headers.ContentType!.MediaType);
        Assert.Empty(s.ImageDownloads);                                 // las manuales no salen a internet

        // Una segunda edición sin imágenes las conserva; con «removeposter» se quita la carátula.
        var again = Form("Mi peli 2");
        Assert.Equal(HttpStatusCode.OK, (await s.Client.PutAsync($"/api/meta/{id}/manual", again)).StatusCode);
        Assert.True((await s.GetAsync<MovieDetailDto>($"/api/movies/{id}")).Meta!.HasPoster);
        var remove = Form("Mi peli 2");
        remove.Add(new StringContent("1"), "removeposter");
        await s.Client.PutAsync($"/api/meta/{id}/manual", remove);
        var after = (await s.GetAsync<MovieDetailDto>($"/api/movies/{id}")).Meta!;
        Assert.Equal((false, true), (after.HasPoster, after.HasBackdrop));
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync($"/api/images/{id}/poster")).StatusCode);
    }

    [Fact]
    public async Task ManualCard_RejectsWhatIsNotAnImageOrIsMalformed()
    {
        using var s = new ServerFixture();
        var id = await OnlyMovie(s);
        var svg = "<svg onload=alert(1)/>"u8.ToArray();
        Assert.Equal(HttpStatusCode.UnsupportedMediaType,
            (await s.Client.PutAsync($"/api/meta/{id}/manual", Form("T", ("poster", svg, "x.svg")))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Client.PutAsync($"/api/meta/{id}/manual", Form(""))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Client.PutAsync($"/api/meta/{id}/manual", Form(new string('x', 201)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await s.Client.PutAsync($"/api/meta/{id}/manual", new StringContent("{}", System.Text.Encoding.UTF8, "application/json"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.PutAsync("/api/meta/nada/manual", Form("T"))).StatusCode);
        // Nada se guardó.
        Assert.Null(s.Services.GetRequiredService<MetadataStore>().Work(id));
    }

    [Fact]
    public async Task DoubtfulCards_AreFlagged_UntilTheAdministratorConfirmsThem()
    {
        using var s = new ServerFixture();
        var id = await OnlyMovie(s);
        var store = s.Services.GetRequiredService<MetadataStore>();
        store.SetWork(id, new WorkMeta("tmdb", "9", "Ficha rara", null, 2000, null, null, [], null, null, null, "low", DateTime.UtcNow));
        Assert.True((await s.GetAsync<MovieDetailDto>($"/api/movies/{id}")).Meta!.Doubtful);

        Assert.Equal(HttpStatusCode.NoContent, (await s.Client.PostAsync($"/api/meta/{id}/confirm", null)).StatusCode);
        Assert.False((await s.GetAsync<MovieDetailDto>($"/api/movies/{id}")).Meta!.Doubtful);
        Assert.Equal("Ficha rara", store.Work(id)!.Title);                         // solo cambia la confianza
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.PostAsync("/api/meta/nada/confirm", null)).StatusCode);
    }

    [Fact]
    public async Task Deleting_GoesBackToTheAutomaticTitle()
    {
        using var s = new ServerFixture();
        var id = await OnlyMovie(s);
        await s.Client.PutAsync($"/api/meta/{id}/manual", Form("Mi peli", ("poster", Jpeg, "c.jpg")));
        Assert.Equal(HttpStatusCode.NoContent, (await s.Client.DeleteAsync($"/api/meta/{id}")).StatusCode);

        var m = (await s.GetAsync<MovieDto[]>("/api/movies")).First(x => x.Id == id);
        Assert.Equal(("Peli", false), (m.Title, m.HasPoster));
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync($"/api/images/{id}/poster")).StatusCode);
    }

    [Fact]
    public async Task MoviesSharingACard_AreShownAsOneWithAllTheirVersions()
    {
        using var s = new ServerFixture();
        s.File("media/pelis/Peli Version Extendida.mkv", "otra versión de la misma película, distinta");
        await s.ScanAsync();
        var movies = await s.GetAsync<MovieDto[]>("/api/movies");
        Assert.Equal(2, movies.Length);
        var store = s.Services.GetRequiredService<MetadataStore>();
        foreach (var m in movies) await s.Client.PutAsJsonAsync($"/api/meta/{m.Id}/tmdb", new TmdbChoice("603"));

        var one = Assert.Single(await s.GetAsync<MovieDto[]>("/api/movies"));
        Assert.Equal(3, one.Variants);                                   // 720p + 1080p + la extendida
        foreach (var m in movies)                                        // cualquiera de las dos direcciones da lo mismo
        {
            var detail = await s.GetAsync<MovieDetailDto>($"/api/movies/{m.Id}");
            Assert.Equal(3, detail.Variants.Count);
            Assert.Equal(1, detail.Variants.Count(v => v.IsDefault));
        }
        // Cada variante se reproduce desde el id que se muestra, aunque sea de la otra película.
        var all = (await s.GetAsync<MovieDetailDto>($"/api/movies/{one.Id}")).Variants;
        foreach (var v in all) Assert.Equal(HttpStatusCode.OK, (await s.Client.GetAsync($"/api/stream/{one.Id}?variant={v.FileId}")).StatusCode);
        Assert.Equal(1, (await s.GetAsync<System.Text.Json.JsonElement>("/api/search?q=Ficha")).GetArrayLength());
    }

    [Fact]
    public async Task PartsOfOneMovie_AreNotMerged()
    {
        using var s = new ServerFixture();
        s.File("media/pelis/Larga cd1.avi", "primera parte");
        s.File("media/pelis/Larga cd2.avi", "segunda parte");
        await s.ScanAsync();
        foreach (var m in (await s.GetAsync<MovieDto[]>("/api/movies")).Where(m => m.Title.StartsWith("Larga", StringComparison.Ordinal)))
            await s.Client.PutAsJsonAsync($"/api/meta/{m.Id}/tmdb", new TmdbChoice("700"));
        Assert.Equal(2, (await s.GetAsync<MovieDto[]>("/api/movies")).Count(m => m.Title == "Ficha 700"));
    }

    [Fact]
    public void ManualImages_RecognizeOnlyRealImageHeaders()
    {
        Assert.Equal("image/jpeg", ManualImages.ContentType(Jpeg));
        Assert.Equal("image/png", ManualImages.ContentType(Png));
        Assert.Equal("image/webp", ManualImages.ContentType("RIFF\0\0\0\0WEBPVP8 "u8));
        Assert.Null(ManualImages.ContentType("<svg/>"u8));
        Assert.Null(ManualImages.ContentType("GIF89a"u8));
        Assert.Null(ManualImages.ContentType([]));
    }
}
