using System.Net;
using System.Text;

namespace ChibiCast.Server;

public class TmdbTests
{
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(respond(request));
        }
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task SearchMovie_ParsesCandidates_AndUsesTheApiKey()
    {
        var h = new Handler(_ => Json("""
            {"page":1,"results":[{"id":603,"title":"Matrix","original_title":"The Matrix","release_date":"1999-03-30"},
                                 {"id":604,"title":"Matrix Reloaded","original_title":"The Matrix Reloaded","release_date":""}]}
            """));
        var tmdb = new TmdbProvider(new HttpClient(h), "abc123", "es-ES");

        var list = await tmdb.SearchMovieAsync("Matrix", 1999);

        Assert.Equal(["603", "604"], list.Select(c => c.Id));
        Assert.Equal((1999, null), (list[0].Year, list[1].Year));
        var uri = h.Requests[0].RequestUri!.ToString();
        Assert.Contains("search/movie?", uri);
        Assert.Contains("api_key=abc123", uri);
        Assert.Contains("language=es-ES", uri);
        Assert.Contains("year=1999", uri);
        Assert.Null(h.Requests[0].Headers.Authorization);
    }

    [Fact]
    public async Task ExternalIds_GivesImdbAndTvdb_AndNothingWhenUnknown()
    {
        var h = new Handler(r => r.RequestUri!.AbsolutePath.EndsWith("/tv/1396/external_ids", StringComparison.Ordinal)
            ? Json("""{"id":1396,"imdb_id":"tt0903747","tvdb_id":81189}""")
            : r.RequestUri.AbsolutePath.EndsWith("/movie/603/external_ids", StringComparison.Ordinal)
                ? Json("""{"id":603,"imdb_id":"tt0133093","tvdb_id":null}""") : Json("{}", HttpStatusCode.NotFound));
        var tmdb = new TmdbProvider(new HttpClient(h), "abc123");

        Assert.Equal(["imdb:tt0903747", "tvdb:81189"], await tmdb.ExternalIdsAsync(true, "1396"));
        Assert.Equal(["imdb:tt0133093"], await tmdb.ExternalIdsAsync(false, "603"));
        Assert.Empty(await tmdb.ExternalIdsAsync(false, "0"));
    }

    [Fact]
    public async Task ReadAccessToken_GoesAsBearer_NotInTheUrl()
    {
        var h = new Handler(_ => Json("""{"results":[]}"""));
        var tmdb = new TmdbProvider(new HttpClient(h), "eyJhbGciOi.token.value");

        await tmdb.SearchShowAsync("Algo", null);

        Assert.Equal("Bearer", h.Requests[0].Headers.Authorization!.Scheme);
        Assert.DoesNotContain("api_key", h.Requests[0].RequestUri!.ToString());
    }

    [Fact]
    public async Task GetMovie_FillsTheCard_AndCompletesTheOverviewInEnglish()
    {
        var h = new Handler(r => r.RequestUri!.Query.Contains("language=en-US")
            ? Json("""{"overview":"English overview"}""")
            : Json("""
                {"id":603,"title":"Matrix","original_title":"The Matrix","release_date":"1999-03-30","overview":"",
                 "vote_average":8.2345,"runtime":136,"genres":[{"id":28,"name":"Acción"},{"id":878,"name":"Ciencia ficción"}],
                 "poster_path":"/p1.jpg","backdrop_path":null}
                """));
        var tmdb = new TmdbProvider(new HttpClient(h), "k", "es-ES");

        var m = (await tmdb.GetMovieAsync("603"))!;

        Assert.Equal(("Matrix", "The Matrix", 1999, 8.2, 136), (m.Title, m.OriginalTitle, m.Year, m.Rating, m.RuntimeMinutes));
        Assert.Equal(["Acción", "Ciencia ficción"], m.Genres);
        Assert.Equal("English overview", m.Overview);
        Assert.Equal(("/p1.jpg", null), (m.PosterPath, m.BackdropPath));
    }

    [Fact]
    public async Task GetShow_AndSeason()
    {
        var h = new Handler(r =>
        {
            var p = r.RequestUri!.AbsolutePath;
            if (p.EndsWith("/season/1", StringComparison.Ordinal)) return Json("""
                {"episodes":[{"episode_number":1,"name":"El Mandaloriano","overview":"Uno","runtime":39,"air_date":"2019-11-12"},
                             {"episode_number":2,"name":"El niño","overview":"","runtime":null,"air_date":null}]}
                """);
            if (p.EndsWith("/season/9", StringComparison.Ordinal)) return Json("{}", HttpStatusCode.NotFound);
            return Json("""
                {"id":82856,"name":"The Mandalorian","original_name":"The Mandalorian","first_air_date":"2019-11-12","overview":"Sinopsis",
                 "vote_average":0,"episode_run_time":[40],"genres":[],"poster_path":"/m.jpg"}
                """);
        });
        var tmdb = new TmdbProvider(new HttpClient(h), "k");

        var show = (await tmdb.GetShowAsync("82856"))!;
        Assert.Equal(("The Mandalorian", null, 2019, null, 40), (show.Title, show.OriginalTitle, show.Year, show.Rating, show.RuntimeMinutes));

        var season = await tmdb.GetSeasonAsync("82856", 1);
        Assert.Equal("El Mandaloriano", season[1].Title);
        Assert.Equal(new DateTime(2019, 11, 12), season[1].AirDate);
        Assert.Null(season[2].Overview);
        Assert.Empty(await tmdb.GetSeasonAsync("82856", 9));
    }

    [Fact]
    public async Task SearchShow_FlagsAnimation_AndAlternativeTitlesAreRead()
    {
        var h = new Handler(r => r.RequestUri!.AbsolutePath.EndsWith("alternative_titles", StringComparison.Ordinal)
            ? Json("""{"id":1,"results":[{"iso_3166_1":"JP","title":"Meitantei Holmes","type":""}]}""")
            : Json("""
                {"results":[{"id":21296,"name":"Sherlock Holmes","original_name":"名探偵ホームズ","first_air_date":"1984-11-06","genre_ids":[16,10759]},
                            {"id":799,"name":"Las aventuras de Sherlock Holmes","original_name":"Sherlock Holmes","first_air_date":"1984-04-24","genre_ids":[18]}]}
                """));
        var tmdb = new TmdbProvider(new HttpClient(h), "k");

        var list = await tmdb.SearchShowAsync("Sherlock Holmes", 1984);
        Assert.Equal([true, false], list.Select(c => c.IsAnimation));
        Assert.Equal(["Meitantei Holmes"], await tmdb.AlternativeTitlesAsync(true, "21296"));
        Assert.Contains("tv/21296/alternative_titles", h.Requests[1].RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task NotFound_IsNull_AndTooManyRequestsIsRetried()
    {
        Assert.Null(await new TmdbProvider(new HttpClient(new Handler(_ => Json("{}", HttpStatusCode.NotFound))), "k").GetMovieAsync("1"));

        var calls = 0;
        var h = new Handler(_ =>
        {
            if (calls++ == 0)
            {
                var busy = Json("{}", HttpStatusCode.TooManyRequests);
                busy.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.Zero);
                return busy;
            }
            return Json("""{"results":[{"id":1,"title":"A","release_date":"2000-01-01"}]}""");
        });
        var list = await new TmdbProvider(new HttpClient(h), "k").SearchMovieAsync("A", null);
        Assert.Single(list);
        Assert.Equal(2, h.Requests.Count);
    }
}
