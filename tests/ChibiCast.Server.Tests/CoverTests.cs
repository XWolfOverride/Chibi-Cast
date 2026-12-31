using System.Net;

namespace ChibiCast.Server;

public class CoverTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 5, 6, 7, 8];

    private static async Task<string> FirstAlbum(ServerFixture s)
    {
        await s.ScanAsync();
        var artist = (await s.GetAsync<ArtistDto[]>("/api/artists")).First();
        return (await s.GetAsync<ArtistDetailDto>($"/api/artists/{artist.Id}")).Albums.First().Id;
    }

    [Fact]
    public async Task AlbumCover_ComesFromTheFolder_AndIsCached()
    {
        using var s = new ServerFixture();
        var folder = Path.Combine(s.Root, "media", "musica", "Artista", "Álbum (2005)");
        File.WriteAllBytes(Path.Combine(folder, "cover.jpg"), Jpeg);
        var album = await FirstAlbum(s);

        var r = await s.Client.GetAsync($"/api/covers/{album}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("image/jpeg", r.Content.Headers.ContentType!.MediaType);
        Assert.Equal(Jpeg, await r.Content.ReadAsByteArrayAsync());

        File.Delete(Path.Combine(folder, "cover.jpg"));                    // la segunda vez sale de la caché
        Assert.Equal(HttpStatusCode.OK, (await s.Client.GetAsync($"/api/covers/{album}")).StatusCode);
    }

    [Fact]
    public async Task AlbumWithoutCover_Is404_AndUnknownAlbumsToo()
    {
        using var s = new ServerFixture();
        var album = await FirstAlbum(s);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync($"/api/covers/{album}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync($"/api/covers/{album}")).StatusCode);   // «sin carátula» también se recuerda
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync("/api/covers/nada")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync("/api/covers/..%2F..%2Fconfig")).StatusCode);
    }

    private static byte[] WavWith(byte[]? picture)
    {
        var path = Path.Combine(Path.GetTempPath(), "cc-" + Guid.NewGuid().ToString("N") + ".wav");
        try
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                const int dataLen = 800;
                w.Write("RIFF"u8); w.Write(36 + dataLen); w.Write("WAVE"u8);
                w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
                w.Write(8000); w.Write(8000 * 2); w.Write((short)2); w.Write((short)16);
                w.Write("data"u8); w.Write(dataLen); w.Write(new byte[dataLen]);
                File.WriteAllBytes(path, ms.ToArray());
            }
            if (picture is not null)
            {
                var atl = new ATL.Track(path);
                atl.EmbeddedPictures.Add(ATL.PictureInfo.fromBinaryData(picture, ATL.PictureInfo.PIC_TYPE.Front));
                Assert.True(atl.Save());
            }
            return File.ReadAllBytes(path);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task EachTrack_HasItsOwnCoverFromItsTags_AndEqualImagesAreStoredOnce()
    {
        using var s = new ServerFixture();
        var folder = Path.Combine(s.Root, "media", "musica", "Otro", "Disco");
        Directory.CreateDirectory(folder);
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 1];
        File.WriteAllBytes(Path.Combine(folder, "01 Uno.wav"), WavWith(png));
        File.WriteAllBytes(Path.Combine(folder, "02 Dos.wav"), WavWith(png));                 // la misma imagen
        File.WriteAllBytes(Path.Combine(folder, "03 Tres.wav"), WavWith(Jpeg));               // otra distinta
        File.WriteAllBytes(Path.Combine(folder, "04 Cuatro.wav"), WavWith(null));             // sin imagen
        await s.ScanAsync();

        var artist = (await s.GetAsync<ArtistDto[]>("/api/artists")).Single(a => a.Name == "Otro");
        var album = (await s.GetAsync<ArtistDetailDto>($"/api/artists/{artist.Id}")).Albums.Single();
        var tracks = (await s.GetAsync<AlbumDetailDto>($"/api/albums/{album.Id}")).Tracks.OrderBy(t => t.Number).ToList();

        async Task<(HttpStatusCode, string?, byte[])> Cover(string id)
        {
            var r = await s.Client.GetAsync($"/api/track-covers/{id}");
            return (r.StatusCode, r.Content.Headers.ContentType?.MediaType, await r.Content.ReadAsByteArrayAsync());
        }
        var (c1, t1, b1) = await Cover(tracks[0].Id);
        var (_, _, b2) = await Cover(tracks[1].Id);
        var (_, t3, b3) = await Cover(tracks[2].Id);
        Assert.Equal((HttpStatusCode.OK, "image/png"), (c1, t1));
        Assert.Equal(png, b1);
        Assert.Equal(png, b2);
        Assert.Equal("image/jpeg", t3);
        Assert.Equal(Jpeg, b3);
        Assert.Equal(HttpStatusCode.NotFound, (await Cover(tracks[3].Id)).Item1);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(s.Root, "data", "cache", "cover", "blob"), "*.img").Length);   // 2 imágenes distintas, no 3
    }

    [Fact]
    public async Task TrackCovers_RejectUnknownIdsAndBadHashes()
    {
        using var s = new ServerFixture();
        await s.ScanAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync("/api/track-covers/nada")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync("/api/cover-blobs/..%2F..%2Fconfig")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync($"/api/cover-blobs/{new string('a', 40)}")).StatusCode);
    }

    [Fact]
    public async Task Covers_RequireAccess()
    {
        using var s = new ServerFixture(token: "clave");
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.GetAsync("/api/covers/x")).StatusCode);
    }
}
