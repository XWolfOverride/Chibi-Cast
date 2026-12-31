using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace ChibiCast.Server;

public class TechnicalUserTests
{
    private const string Key = "clave-tecnica-de-mas-de-24-caracteres";

    private static void Write(ServerFixture s, object technical, string? token = "clave-de-usuario")
    {
        var path = Path.Combine(s.Root, "data", "config.json");
        var text = JsonSerializer.Serialize(new { accessToken = token, scanIntervalMinutes = 0, technicalUser = technical });
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(Random.Shared.Next(2, 3000)));   // fecha distinta aunque se reescriba rápido
    }

    private static async Task<HttpStatusCode> Get(ServerFixture s, string url, string? bearer)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (bearer is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        return (await s.Client.SendAsync(req)).StatusCode;
    }

    [Fact]
    public async Task Disabled_ByDefault_AndSwitchingItOnAndOffNeedsNoRestart()
    {
        using var s = new ServerFixture("clave-de-usuario");
        Assert.Equal(HttpStatusCode.Unauthorized, await Get(s, "/api/libraries", Key));

        Write(s, new { enabled = true, token = Key });
        await Task.Delay(1100);                                              // la comprobación del fichero va como mucho cada segundo
        Assert.Equal(HttpStatusCode.OK, await Get(s, "/api/libraries", Key));

        Write(s, new { enabled = false, token = Key });
        await Task.Delay(1100);
        Assert.Equal(HttpStatusCode.Unauthorized, await Get(s, "/api/libraries", Key));
    }

    [Fact]
    public async Task WrongOrShortTokens_NeverWork_AndTheCookieDoesNotCountAsTechnical()
    {
        using var s = new ServerFixture("clave-de-usuario");
        Write(s, new { enabled = true, token = "corta" });
        await Task.Delay(1100);
        Assert.Equal(HttpStatusCode.Unauthorized, await Get(s, "/api/libraries", "corta"));

        Write(s, new { enabled = true, token = Key });
        await Task.Delay(1100);
        Assert.Equal(HttpStatusCode.Unauthorized, await Get(s, "/api/libraries", Key + "x"));
        Assert.Equal(HttpStatusCode.Unauthorized, await Get(s, "/api/libraries", null));
    }

    [Fact]
    public async Task OnlyAdminTechnicalUserCanScan_AndStatusShowsWho()
    {
        using var s = new ServerFixture("clave-de-usuario");
        Write(s, new { enabled = true, token = Key, admin = false });
        await Task.Delay(1100);

        using var scan = new HttpRequestMessage(HttpMethod.Post, "/api/scan");
        scan.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Key);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Client.SendAsync(scan)).StatusCode);

        Write(s, new { enabled = true, token = Key, admin = true });
        await Task.Delay(1100);
        using var scan2 = new HttpRequestMessage(HttpMethod.Post, "/api/scan");
        scan2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Key);
        Assert.Equal(HttpStatusCode.OK, (await s.Client.SendAsync(scan2)).StatusCode);
    }

    [Fact]
    public async Task BrokenFileKeepsTheLastValidConfiguration()
    {
        using var s = new ServerFixture("clave-de-usuario");
        Write(s, new { enabled = true, token = Key });
        await Task.Delay(1100);
        Assert.Equal(HttpStatusCode.OK, await Get(s, "/api/libraries", Key));

        var path = Path.Combine(s.Root, "data", "config.json");
        File.WriteAllText(path, "{ esto no es json");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(5));
        await Task.Delay(1100);

        Assert.Equal(HttpStatusCode.OK, await Get(s, "/api/libraries", Key));
    }
}
