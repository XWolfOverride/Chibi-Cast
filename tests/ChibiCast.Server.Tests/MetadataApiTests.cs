using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;

namespace ChibiCast.Server;

public class MetadataApiTests
{
    private static WorkMeta Meta(string title, string? poster = "/p1.jpg") => new("tmdb", "603", title, "Original", 1999,
        "Una sinopsis.", 8.2, ["Acción"], 136, poster, "/b1.jpg", "high", DateTime.UtcNow);

    [Fact]
    public async Task WithoutMetadata_TheTitleIsGuessedAndCleaned_NeverTheRawFileName()
    {
        using var s = new ServerFixture();
        s.File("media/pelis/Otra Peli [DVDrip][Spanish] [Grupo].mkv", "x");
        await s.ScanAsync();

        var titles = (await s.GetAsync<MovieDto[]>("/api/movies")).Select(m => m.Title).ToList();
        Assert.Contains("Otra Peli", titles);
        Assert.All(titles, t => Assert.DoesNotContain("DVDrip", t));
    }

    [Fact]
    public async Task Metadata_ReplacesTheGuessedTitle_AndAddsTheCard()
    {
        using var s = new ServerFixture();
        await s.ScanAsync();
        var store = s.Services.GetRequiredService<MetadataStore>();
        var movie = Assert.Single(await s.GetAsync<MovieDto[]>("/api/movies"));
        store.SetWork(movie.Id, Meta("La Peli"));

        var list = Assert.Single(await s.GetAsync<MovieDto[]>("/api/movies"));
        Assert.Equal(("La Peli", 1999, true, 8.2), (list.Title, list.Year, list.HasPoster, list.Rating));
        var detail = await s.GetAsync<MovieDetailDto>($"/api/movies/{movie.Id}");
        Assert.Equal("Una sinopsis.", detail.Meta!.Overview);
        Assert.Equal("Original", detail.Meta.OriginalTitle);
        Assert.Equal(["Acción"], detail.Meta.Genres);
        Assert.True(detail.Meta.HasBackdrop);
    }

    [Fact]
    public async Task EpisodeTitles_ComeFromTheCard()
    {
        using var s = new ServerFixture();
        await s.ScanAsync();
        var show = Assert.Single(await s.GetAsync<ShowDto[]>("/api/shows"));
        var eps = (await s.GetAsync<ShowDetailDto>($"/api/shows/{show.Id}")).Episodes;
        s.Services.GetRequiredService<MetadataStore>().SetEpisode(eps[0].Id, new EpisodeMeta("El piloto", "Sinopsis del uno", 40, null));

        var after = (await s.GetAsync<ShowDetailDto>($"/api/shows/{show.Id}")).Episodes;
        Assert.Equal(["El piloto", ""], after.Select(e => e.Title));
        var detail = await s.GetAsync<EpisodeDetailDto>($"/api/episodes/{eps[0].Id}");
        Assert.Equal("Sinopsis del uno", detail.Overview);
    }

    [Fact]
    public async Task Images_AreDownloadedOnceAndServedFromTheCache()
    {
        using var s = new ServerFixture();
        await s.ScanAsync();
        var movie = Assert.Single(await s.GetAsync<MovieDto[]>("/api/movies"));
        s.Services.GetRequiredService<MetadataStore>().SetWork(movie.Id, Meta("La Peli"));

        var first = await s.Client.GetAsync($"/api/images/{movie.Id}/poster");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal("image/jpeg", first.Content.Headers.ContentType!.MediaType);
        Assert.Equal([0xFF, 0xD8, 0xFF, 0xD9], await first.Content.ReadAsByteArrayAsync());
        await s.Client.GetAsync($"/api/images/{movie.Id}/poster");
        Assert.Single(s.ImageDownloads);                                // la segunda sale de la caché

        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync($"/api/images/{movie.Id}/backdrop")).StatusCode);   // la fuente no lo tiene
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync($"/api/images/{movie.Id}/otra")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync("/api/images/nada/poster")).StatusCode);
    }

    [Theory]
    [InlineData("/../../config.json")]
    [InlineData("/a/b.jpg")]
    [InlineData("/x.jpg?y=1")]
    [InlineData("http://evil/x.jpg")]
    [InlineData("")]
    public void ImageCache_RejectsPathsThatAreNotTmdbShaped(string path) => Assert.False(ImageCache.IsValidPath(path));

    [Fact]
    public async Task Search_AlsoFindsByTheCardTitles()
    {
        using var s = new ServerFixture();
        await s.ScanAsync();
        var movie = Assert.Single(await s.GetAsync<MovieDto[]>("/api/movies"));
        s.Services.GetRequiredService<MetadataStore>().SetWork(movie.Id, Meta("Titulo Distinto"));

        var json = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)
            { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
        async Task<SearchHit[]> Find(string q) =>
            (await s.Client.GetFromJsonAsync<SearchHit[]>("/api/search?q=" + q, json))!;
        var byCard = await Find("distinto");
        Assert.Equal("Titulo Distinto", Assert.Single(byCard, h => h.Id == movie.Id).Title);
        var byOriginal = await Find("original");
        Assert.Contains(byOriginal, h => h.Id == movie.Id);
    }
}
