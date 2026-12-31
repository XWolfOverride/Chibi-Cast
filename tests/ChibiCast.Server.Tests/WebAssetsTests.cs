using System.Net;

namespace ChibiCast.Server;

public class WebAssetsTests
{
    [Fact]
    public void Version_ChangesWithContentOrNames_AndIsStableOtherwise()
    {
        var dir = Path.Combine(Path.GetTempPath(), "chibicast-web-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "app.js"), "uno");
            var v1 = new WebAssets(dir).Version;
            Assert.Equal(v1, new WebAssets(dir).Version);
            File.WriteAllText(Path.Combine(dir, "app.js"), "dos");
            var v2 = new WebAssets(dir).Version;
            Assert.NotEqual(v1, v2);
            File.WriteAllText(Path.Combine(dir, "extra.css"), "x");
            Assert.NotEqual(v2, new WebAssets(dir).Version);
            Assert.Equal("none", new WebAssets(Path.Combine(dir, "no-existe")).Version);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task Status_ReportsTheWebVersion_ToAnyone()
    {
        using var s = new ServerFixture(token: "clave");
        var status = await s.GetAsync<StatusDto>("/api/status");               // abierta: no hace falta clave
        Assert.False(string.IsNullOrEmpty(status.WebVersion));
        Assert.Equal(status.WebVersion, (await s.GetAsync<StatusDto>("/api/status")).WebVersion);
    }

    [Fact]
    public async Task AppFiles_AreAlwaysRevalidated_AndTheAppIsInstallable()
    {
        using var s = new ServerFixture();
        foreach (var path in new[] { "/app.js", "/index.html", "/sw.js", "/manifest.webmanifest" })
        {
            var r = await s.Client.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Contains("no-cache", r.Headers.CacheControl?.ToString());
        }
        Assert.Contains("manifest", await s.Client.GetStringAsync("/"));
        Assert.Contains("\"icons\"", await s.Client.GetStringAsync("/manifest.webmanifest"));
        Assert.Equal(HttpStatusCode.OK, (await s.Client.GetAsync("/icon-512.png")).StatusCode);
    }
}
