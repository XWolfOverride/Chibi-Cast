using System.Net;
using Microsoft.Extensions.DependencyInjection;

namespace ChibiCast.Server;

public class CreditsApiTests
{
    [Fact]
    public async Task TheCardCarriesCastAndCrew_AndPhotosAreServedFromTheSource()
    {
        using var s = new ServerFixture();
        await s.ScanAsync();
        var movie = (await s.GetAsync<MovieDto[]>("/api/movies")).First();
        var store = s.Services.GetRequiredService<MetadataStore>();
        store.SetWork(movie.Id, new WorkMeta("tmdb", "603", "Matrix", null, 1999, "Sinopsis", 8.2, ["Acción"], 136, null, null, "high",
            DateTime.UtcNow, new Credits([new Person("Keanu Reeves", "Neo", "/k.jpg"), new Person("Sin foto", "Figurante")],
                [new Person("Lana Wachowski", "Director", "/../mala.jpg")], [new Person("Joel Silver", "Producer")], [])));

        var meta = (await s.GetAsync<MovieDetailDto>($"/api/movies/{movie.Id}")).Meta!;
        var credits = meta.Credits!;
        Assert.Equal(["Keanu Reeves", "Sin foto"], credits.Cast.Select(p => p.Name));
        Assert.Equal(("Neo", "k.jpg"), (credits.Cast[0].Role, credits.Cast[0].Photo));
        Assert.Null(credits.Cast[1].Photo);
        Assert.Equal("Lana Wachowski", credits.Directors.Single().Name);
        Assert.Equal("Joel Silver", credits.Producers.Single().Name);
        Assert.Empty(credits.Creators);

        var photo = await s.Client.GetAsync("/api/people/k.jpg");
        Assert.Equal(HttpStatusCode.OK, photo.StatusCode);
        Assert.Equal("image/jpeg", photo.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync("/api/people/otra.jpg")).StatusCode);        // la fuente no la tiene
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync("/api/people/..%2Fx.jpg")).StatusCode);      // no es un nombre válido
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync("/api/people/sin-extension")).StatusCode);
    }

    [Fact]
    public async Task PhotosNeedAccess()
    {
        using var s = new ServerFixture(token: "clave");
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.GetAsync("/api/people/k.jpg")).StatusCode);
    }

    [Fact]
    public async Task CardsWithoutCredits_StillWork()
    {
        using var s = new ServerFixture();
        await s.ScanAsync();
        var movie = (await s.GetAsync<MovieDto[]>("/api/movies")).First();
        s.Services.GetRequiredService<MetadataStore>().SetWork(movie.Id,
            new WorkMeta("tmdb", "1", "X", null, null, null, null, [], null, null, null, "high", DateTime.UtcNow));
        Assert.Null((await s.GetAsync<MovieDetailDto>($"/api/movies/{movie.Id}")).Meta!.Credits);
    }
}
