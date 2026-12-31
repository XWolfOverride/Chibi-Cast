using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ChibiCast.Server;

/// <summary>Un servidor de prueba con su carpeta de datos, sus bibliotecas y su cliente HTTP.</summary>
public sealed class ServerFixture : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "chibicast-srv-" + Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> factory;

    public HttpClient Client { get; }
    public FakeEncoder Encoder { get; } = new();
    public FakeSource Source { get; } = new();
    public FakePlex Plex { get; } = new();
    public IServiceProvider Services => factory.Services;

    /// <summary>Direcciones que el servidor intentó descargar para las imágenes (el servidor de prueba no sale a internet).</summary>
    public List<string> ImageDownloads { get; } = [];

    /// <param name="users">Acceso de pruebas con varios usuarios: el usuario sale de la cabecera <c>X-Test-User</c>.</param>
    /// <param name="extra">Añade una segunda carpeta a la biblioteca «pelis» (<c>pelis-b</c>) y una biblioteca de películas aparte, «otras».</param>
    public ServerFixture(string? token = null, bool organizeMusic = false, bool users = false, bool extra = false, bool localLogin = false)
    {
        Directory.CreateDirectory(Root);
        File("media/pelis/Peli (2000) 720p.mkv", "pelicula pequeña");
        File("media/pelis/Peli (2000) 1080p.mkv", "pelicula grande, mucho más larga que la otra");
        File("media/series/Mi Serie/Season 01/Mi Serie S01E01 Piloto.mkv", "episodio uno");
        File("media/series/Mi Serie/Season 01/Mi Serie S01E02.mkv", "episodio dos");
        File("media/musica/Artista/Álbum (2005)/01 - Canción Uno.mp3", "audio uno");
        File("media/musica/Artista/Álbum (2005)/02 - Canción Dos.mp3", "audio dos");

        if (extra)
        {
            File("media/pelis-b/Otra Peli (2010).mkv", "otra pelicula");
            File("media/otras/Heat (1995).mkv", "calor");
        }
        var libs = new List<object>
        {
            new { id = "pelis", name = "Películas", kind = "Movies", path = Path.Combine(Root, "media", "pelis"),
                paths = extra ? new[] { Path.Combine(Root, "media", "pelis-b") } : null },
            new { id = "series", name = "Series", kind = "Series", path = Path.Combine(Root, "media", "series"), paths = (string[]?)null },
            new { id = "musica", name = "Música", kind = "Music", path = Path.Combine(Root, "media", "musica"), paths = (string[]?)null,
                template = "${autor}/${titulo}" },
        };
        if (extra) libs.Add(new { id = "otras", name = "Otras", kind = "Movies", path = Path.Combine(Root, "media", "otras"), paths = (string[]?)null });
        var config = new
        {
            libraries = libs,
            accessToken = token,
            localLogin,
            organizeMusic,
            scanIntervalMinutes = 0,
        };
        Directory.CreateDirectory(Path.Combine(Root, "data"));
        System.IO.File.WriteAllText(Path.Combine(Root, "data", "config.json"), JsonSerializer.Serialize(config));

        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("Chibicast:DataDir", Path.Combine(Root, "data"));
            b.ConfigureTestServices(sv =>
            {
                sv.AddSingleton<IHlsEncoder>(Encoder);
                sv.AddSingleton<IMetadataProvider>(Source);
                sv.AddSingleton(sp => new PlexImportService(() => new HttpClient(Plex, disposeHandler: false),
                    sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<PlexImportService>>(), Source));
                if (users) sv.AddSingleton<IAccess, HeaderAccess>();
                sv.AddSingleton(new ImageCache(Path.Combine(Root, "data", "cache", "img"), (url, _) =>
                {
                    ImageDownloads.Add(url);
                    return Task.FromResult<byte[]?>((url.EndsWith("/w342/p1.jpg", StringComparison.Ordinal) || url.EndsWith("/w185/k.jpg", StringComparison.Ordinal)) ? [0xFF, 0xD8, 0xFF, 0xD9] : null);
                }));
            });
        });
        Client = factory.CreateClient();
        // El escaneo de arranque corre en segundo plano: se espera a que acabe para que las pruebas no compitan con él
        // por los ficheros (borrar o cambiar carpetas mientras los lee daba fallos intermitentes).
        if (!factory.Services.GetServices<IHostedService>().OfType<CatalogService>().Single().InitialPass.Wait(TimeSpan.FromSeconds(30)))
            throw new TimeoutException("El escaneo de arranque no terminó en 30 s.");
    }

    public string File(string rel, string content)
    {
        var full = Path.Combine(Root, rel.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        System.IO.File.WriteAllText(full, content);
        return full;
    }

    /// <summary>Otro cliente con su propio almacén de cookies (otra sesión).</summary>
    public HttpClient NewClient() => factory.CreateClient();

    public async Task<ScanDto> ScanAsync()
    {
        var r = await Client.PostAsync("/api/scan", null);
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<ScanDto>())!;
    }

    public async Task<T> GetAsync<T>(string url) => (await Client.GetFromJsonAsync<T>(url))!;

    public void Dispose()
    {
        Client.Dispose();
        factory.Dispose();
        try { Directory.Delete(Root, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

/// <summary>Servidor Plex de mentira: responde con JSON preparado según la ruta y recuerda las peticiones (para ver el token).</summary>
public sealed class FakePlex : HttpMessageHandler
{
    public Dictionary<string, string> Routes { get; } = [];
    /// <summary>Respuestas en bytes (para devolver UTF-8 inválido, como Plex con etiquetas antiguas).</summary>
    public Dictionary<string, byte[]> Raw { get; } = [];
    public HttpStatusCode? Fail { get; set; }
    public List<(string Url, string? Token)> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Requests.Add((request.RequestUri!.ToString(), request.Headers.TryGetValues("X-Plex-Token", out var t) ? t.First() : null));
        if (Fail is { } code) return Task.FromResult(new HttpResponseMessage(code));
        var path = request.RequestUri.AbsolutePath;
        var query = request.RequestUri.Query;
        if (Raw.TryGetValue(path, out var raw))
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(raw) { Headers = { ContentType = new("application/json") { CharSet = "utf-8" } } } });
        var key = Routes.Keys.Where(k => k.Contains('?') ? (path + query).StartsWith(k, StringComparison.Ordinal) : path == k)
            .OrderByDescending(k => k.Length).FirstOrDefault();
        return Task.FromResult(key is null ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Routes[key], System.Text.Encoding.UTF8, "application/json") });
    }
}

/// <summary>ffmpeg de mentira: escribe de inmediato una lista con un segmento y recuerda cómo se le llamó.</summary>
public sealed class FakeEncoder : IHlsEncoder
{
    public bool Available { get; set; } = true;
    public bool FailToProduce { get; set; }
    public List<(string Input, int? Height)> Calls { get; } = [];
    public List<FakeJob> Jobs { get; } = [];

    public IHlsJob Start(string input, string outDir, int? maxHeight)
    {
        Calls.Add((input, maxHeight));
        var job = new FakeJob { HasExited = FailToProduce };
        Jobs.Add(job);
        if (!FailToProduce)
        {
            File.WriteAllText(Path.Combine(outDir, "seg00000.ts"), "segmento-uno");
            File.WriteAllText(Path.Combine(outDir, "index.m3u8"), "#EXTM3U\n#EXT-X-VERSION:3\n#EXTINF:6.0,\nseg00000.ts\n");
        }
        return job;
    }
}

public sealed class FakeJob : IHlsJob
{
    public bool HasExited { get; set; }
    public bool Stopped { get; private set; }
    public void Stop() { Stopped = true; HasExited = true; }
    public void Dispose() => Stop();
}

/// <summary>Acceso de pruebas: entra cualquiera y el usuario es el de la cabecera <c>X-Test-User</c> (administrador solo «root»).</summary>
public sealed class HeaderAccess : IAccess
{
    public string Mode => "test";
    public bool Required => true;
    public bool IsAuthorized(HttpRequest request) => request.Headers.ContainsKey("X-Test-User");
    public bool IsAdmin(HttpRequest request) => request.Headers["X-Test-User"] == "root";
    public string? UserName(HttpRequest request) => request.Headers.TryGetValue("X-Test-Name", out var n) ? n.ToString() : null;
    public string? UserId(HttpRequest request) => request.Headers.TryGetValue("X-Test-User", out var u) ? u.ToString() : null;
}
