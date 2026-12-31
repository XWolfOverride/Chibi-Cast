namespace ChibiCast;

public class MusicTemplateTests
{
    private const string Decade = "${decada}-${genero}/${album}/${titulo}";

    private static MusicTemplate Parse(string text)
    {
        var t = MusicTemplate.TryParse(text, out var error);
        Assert.True(t is not null, error);
        return t;
    }

    [Fact]
    public void Render_DecadeGenreAlbumTitle()
    {
        var path = Parse(Decade).Render(new TrackInfo("Canción", "Artista", "Álbum", 1994, "Rock"));
        Assert.Equal("1990-Rock/Álbum/Canción", path);
    }

    [Fact]
    public void Render_UnknownFields_UseUnknown_AndDecadeUsesXxxx()
    {
        var path = Parse(Decade).Render(new TrackInfo(null, null, "", null, "  "));
        Assert.Equal("xxxx-unknown/unknown/unknown", path);
    }

    [Theory]
    [InlineData(2003, "2000")]
    [InlineData(1999, "1990")]
    [InlineData(2010, "2010")]
    [InlineData(1950, "1950")]
    [InlineData(987, "0980")]
    public void Decade_IsFourDigits(int year, string expected)
    {
        Assert.Equal(expected, Parse("${decada}").Render(new TrackInfo("t", "a", "b", year, "g")));
    }

    [Fact]
    public void Render_AnyLiteralWorksAsSeparator_AndYearHasTwoSpellings()
    {
        var info = new TrackInfo("Título", "Artista", "Álbum", 2001, "Pop");
        Assert.Equal("Artista - Título", Parse("${autor} - ${titulo}").Render(info));
        Assert.Equal("2001/Artista", Parse("${año}/${autor}").Render(info));
        Assert.Equal("2001/Artista", Parse("${ano}/${autor}").Render(info));
        Assert.Equal("Pop/Álbum (2001)/Título", Parse("${genero}/${album} (${año})/${titulo}").Render(info));
    }

    [Fact]
    public void Render_SanitisesValues_WithoutCreatingFolders()
    {
        var path = Parse("${autor}/${titulo}").Render(new TrackInfo("Back: in? <Black>", "AC/DC", "x", 1980, "g"));
        Assert.Equal("AC_DC/Back_ in_ _Black_", path);
        Assert.Equal("CON_", Parse("${album}").Render(new TrackInfo("t", "a", "CON", 1, "g")));
        Assert.Equal("Fin", Parse("${album}").Render(new TrackInfo("t", "a", "Fin...", 1, "g")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("sin variables")]
    [InlineData("/${titulo}")]
    [InlineData("${desconocida}")]
    [InlineData("${titulo")]
    [InlineData("../${titulo}")]
    [InlineData("a\\b/${titulo}")]
    public void Parse_RejectsInvalidTemplates(string text)
    {
        Assert.Null(MusicTemplate.TryParse(text, out var error));
        Assert.False(string.IsNullOrEmpty(error));
    }
}

public class MusicOrganizerTests
{
    private const string Template = "${decada}-${genero}/${album}/${titulo}";

    private static (FakeTags Tags, Library Lib) Setup(TempDir t, string template = Template)
    {
        t.Dir("musica");
        return (new FakeTags(), new Library("musica", "Música", LibraryKind.Music, System.IO.Path.Combine(t.Path, "musica"), template));
    }

    private static CatalogData Scan(TempDir t, Library lib, FakeTags tags, CatalogData? previous = null) =>
        T.Scan(t, [lib], previous, T.Options(tags: tags));

    private static string Abs(TempDir t, string rel) => System.IO.Path.Combine(t.Path, "musica", rel.Replace('/', System.IO.Path.DirectorySeparatorChar));

    private static OrganizationPlan Plan(CatalogData data, Library lib) =>
        MusicOrganizer.Plan(data, lib, MusicTemplate.TryParse(lib.Template, out _)!);

    [Fact]
    public void Scanner_PrefersTagsAndFallsBackToThePath()
    {
        using var t = new TempDir();
        var (tags, lib) = Setup(t);
        t.File("musica/Carpeta/Disco/01 - Nombre de fichero.mp3", "k1");
        t.File("musica/Carpeta/Disco/02 - Solo ruta.mp3", "k2");
        tags.ByContent["k1"] = new TrackTags("Título real", "Artista real", null, "Álbum real", 1994, "Rock", 1, 7);

        var data = Scan(t, lib, tags);
        var snap = new Snapshot(data);

        var withTags = snap.Search("real").Single(h => h.Kind == HitKind.Track);
        var tr = snap.GetTrack(withTags.Id)!;
        Assert.Equal(("Título real", "Artista real", "Rock", 1994, 7), (tr.Title, tr.Artist, tr.Genre, tr.Year, tr.Number));
        Assert.Equal("Álbum real", snap.GetAlbum(tr.AlbumId)!.Title);
        var plain = data.Tracks.Single(x => x.Id != tr.Id);
        Assert.Equal(("Solo ruta", "Carpeta"), (plain.Title, plain.Artist));
    }

    [Fact]
    public void Plan_MovesTracksToTheirTemplatePath_AndIsIdempotent()
    {
        using var t = new TempDir();
        var (tags, lib) = Setup(t);
        t.File("musica/Mezcla/a.mp3", "k1");
        t.File("musica/Mezcla/b.flac", "k2");
        t.File("musica/Mezcla/c.mp3", "k3");
        tags.ByContent["k1"] = new TrackTags("Uno", "X", null, "Disco A", 1994, "Rock");
        tags.ByContent["k2"] = new TrackTags("Dos", "X", null, "Disco A", 1994, "Rock");
        tags.ByContent["k3"] = new TrackTags("Tres", null, null, null, null, null);
        var data = Scan(t, lib, tags);

        var plan = Plan(data, lib);
        var result = MusicOrganizer.Apply(lib.Path, plan);

        Assert.Empty(result.Problems);
        Assert.Equal(3, result.Moved.Count);
        Assert.True(File.Exists(Abs(t, "1990-Rock/Disco A/Uno.mp3")));
        Assert.True(File.Exists(Abs(t, "1990-Rock/Disco A/Dos.flac")));
        Assert.True(File.Exists(Abs(t, "xxxx-unknown/unknown/Tres.mp3")));
        Assert.False(Directory.Exists(Abs(t, "Mezcla")));                        // carpeta vacía: se borra
        Assert.False(Directory.Exists(Abs(t, ".chibicast")));                    // zona de paso y diario: se limpian

        var moved = data with
        {
            Files = data.Files.Select(f => f with { RelPath = result.Moved.Single(m => m.FileId == f.Id).ToRel }).ToList(),
        };
        Assert.True(Plan(moved, lib).IsEmpty);
    }

    [Fact]
    public void Plan_NumbersCollisions_AndKeepsExistingNumbersStable()
    {
        using var t = new TempDir();
        var (tags, lib) = Setup(t);
        t.File("musica/A/uno.mp3", "k1");
        t.File("musica/B/dos.mp3", "k2");
        t.File("musica/C/tres.mp3", "k3");
        foreach (var k in new[] { "k1", "k2", "k3" }) tags.ByContent[k] = new TrackTags("Igual", "X", null, "Alb", 2000, "Pop");
        var data = Scan(t, lib, tags);

        var plan = Plan(data, lib);
        var result = MusicOrganizer.Apply(lib.Path, plan);
        Assert.Equal(
            ["2000-Pop/Alb/Igual-2.mp3", "2000-Pop/Alb/Igual-3.mp3", "2000-Pop/Alb/Igual.mp3"],
            result.Moved.Select(m => m.ToRel).Order());

        // Un fichero nuevo que choca con ellos recibe el siguiente número; los demás no se mueven.
        var current = data with
        {
            Files = data.Files.Select(f => f with { RelPath = result.Moved.Single(m => m.FileId == f.Id).ToRel }).ToList(),
        };
        t.File("musica/Nueva/x.mp3", "k4");
        tags.ByContent["k4"] = new TrackTags("Igual", "X", null, "Alb", 2000, "Pop");
        var next = Scan(t, lib, tags, current);
        var plan2 = Plan(next, lib);

        var only = Assert.Single(plan2.Moves);
        Assert.Equal("2000-Pop/Alb/Igual-4.mp3", only.ToRel);
    }

    [Fact]
    public void Plan_MovesCompanions_TrackOnesRenamedAndAlbumOnesFollowingTheFirstTrack()
    {
        using var t = new TempDir();
        var (tags, lib) = Setup(t);
        t.File("musica/Viejo/01 - Canción.mp3", "k1");
        t.File("musica/Viejo/01 - Canción.lrc", "letra");
        t.File("musica/Viejo/cover.jpg", "carátula");
        t.File("musica/Viejo/disco.cue", "cue");
        t.File("musica/Viejo/.oculto", "oculto");
        tags.ByContent["k1"] = new TrackTags("Canción", "Art", null, "Alb", 1994, "Rock");
        var data = Scan(t, lib, tags);

        var plan = Plan(data, lib);
        var companions = plan.Moves.Where(m => m.IsCompanion).ToList();
        Assert.Equal(
            ["Viejo/01 - Canción.lrc", "Viejo/cover.jpg", "Viejo/disco.cue"],
            companions.Select(m => m.FromRel).Order());

        var result = MusicOrganizer.Apply(lib.Path, plan);
        Assert.Empty(result.Problems);
        Assert.True(File.Exists(Abs(t, "1990-Rock/Alb/Canción.mp3")));
        Assert.True(File.Exists(Abs(t, "1990-Rock/Alb/Canción.lrc")));          // toma el nombre nuevo de su pista
        Assert.True(File.Exists(Abs(t, "1990-Rock/Alb/cover.jpg")));            // conserva su nombre
        Assert.True(File.Exists(Abs(t, "1990-Rock/Alb/disco.cue")));
        Assert.True(File.Exists(Abs(t, "Viejo/.oculto")));                       // lo oculto no se toca (y la carpeta se queda)
    }

    [Theory]
    [InlineData("portada.JPG", CompanionKind.Cover)]
    [InlineData("a.lrc", CompanionKind.Lyrics)]
    [InlineData("a.cue", CompanionKind.CueSheet)]
    [InlineData("a.m3u8", CompanionKind.Playlist)]
    [InlineData("leeme.nfo", CompanionKind.Other)]
    public void CompanionKinds(string name, CompanionKind kind) => Assert.Equal(kind, Companions.KindOf(name));

    [Fact]
    public void Interrupted_ApplyIsCompletedByRecover()
    {
        using var t = new TempDir();
        var (tags, lib) = Setup(t);
        t.File("musica/Viejo/a.mp3", "k1");
        t.File("musica/Viejo/b.mp3", "k2");
        tags.ByContent["k1"] = new TrackTags("Uno", "X", null, "Alb", 1994, "Rock");
        tags.ByContent["k2"] = new TrackTags("Dos", "X", null, "Alb", 1994, "Rock");
        var data = Scan(t, lib, tags);

        var partial = MusicOrganizer.Apply(lib.Path, Plan(data, lib), stopAfterStaging: true);
        Assert.Empty(partial.Moved);
        Assert.False(File.Exists(Abs(t, "Viejo/a.mp3")));                        // todo está en la zona de paso
        Assert.True(File.Exists(Abs(t, ".chibicast/journal.json")));

        var recovered = MusicOrganizer.Recover(lib.Path);

        Assert.Empty(recovered.Problems);
        Assert.Equal(2, recovered.Moved.Count);
        Assert.True(File.Exists(Abs(t, "1990-Rock/Alb/Uno.mp3")));
        Assert.True(File.Exists(Abs(t, "1990-Rock/Alb/Dos.mp3")));
        Assert.False(Directory.Exists(Abs(t, ".chibicast")));
        Assert.Equal(OrganizeResult.None, MusicOrganizer.Recover(lib.Path));      // sin diario no hay nada que hacer
    }

    [Fact]
    public void OccupiedTarget_NeverOverwritesAndKeepsTheJournal()
    {
        using var t = new TempDir();
        var (tags, lib) = Setup(t);
        t.File("musica/Viejo/a.mp3", "k1");
        tags.ByContent["k1"] = new TrackTags("Uno", "X", null, "Alb", 1994, "Rock");
        var plan = Plan(Scan(t, lib, tags), lib);

        t.File("musica/1990-Rock/Alb/Uno.mp3", "otro");                         // aparece después de planificar
        var result = MusicOrganizer.Apply(lib.Path, plan);

        Assert.Single(result.Problems);
        Assert.Equal("otro", File.ReadAllText(Abs(t, "1990-Rock/Alb/Uno.mp3")));
        Assert.True(File.Exists(Abs(t, ".chibicast/stage/000000")));             // el fichero sigue a salvo
        Assert.True(File.Exists(Abs(t, ".chibicast/journal.json")));
    }

    [Fact]
    public async Task Engine_OrganizesOnRescan_KeepsIdsAndIsStable()
    {
        using var t = new TempDir();
        var (tags, lib) = Setup(t);
        t.File("musica/Mezcla/a.mp3", "k1");
        t.File("musica/Mezcla/a.lrc", "letra");
        tags.ByContent["k1"] = new TrackTags("Uno", "X", null, "Alb", 1994, "Rock");
        var engine = new CatalogEngine(options: T.Options(tags: tags));

        var first = await engine.RescanAsync([lib]);
        Assert.Empty(first.Problems);
        var id = engine.Current.Data.Files.Single().Id;
        Assert.Equal("1990-Rock/Alb/Uno.mp3", engine.Current.GetFile(id)!.RelPath);
        Assert.True(File.Exists(Abs(t, "1990-Rock/Alb/Uno.lrc")));

        var second = await engine.RescanAsync();                                 // nada que mover, mismas identidades
        Assert.Empty(second.Problems);
        Assert.Equal(id, engine.Current.Data.Files.Single().Id);
        Assert.Equal("1990-Rock/Alb/Uno.mp3", engine.Current.GetFile(id)!.RelPath);
        Assert.NotEmpty(engine.Current.Search("uno"));
    }

    [Fact]
    public async Task Engine_ChangingTheTemplateReorganisesEverything()
    {
        using var t = new TempDir();
        var (tags, lib) = Setup(t);
        t.File("musica/x/a.mp3", "k1");
        tags.ByContent["k1"] = new TrackTags("Uno", "Artista", null, "Alb", 1994, "Rock");
        var engine = new CatalogEngine(options: T.Options(tags: tags));
        await engine.RescanAsync([lib]);
        var id = engine.Current.Data.Files.Single().Id;

        await engine.RescanAsync([lib with { Template = "${autor}/${album}/${titulo}" }]);

        Assert.Equal("Artista/Alb/Uno.mp3", engine.Current.GetFile(id)!.RelPath);
        Assert.True(File.Exists(Abs(t, "Artista/Alb/Uno.mp3")));
        Assert.False(Directory.Exists(Abs(t, "1990-Rock")));
    }

    [Fact]
    public async Task Engine_EditingTags_WritesTheFileAndMovesIt()
    {
        using var t = new TempDir();
        var (tags, lib) = Setup(t);
        t.File("musica/x/a.mp3", "k1");
        tags.ByContent["k1"] = new TrackTags("Uno", "Artista", null, "Alb", 1994, "Rock");
        var engine = new CatalogEngine(options: T.Options(tags: tags));
        await engine.RescanAsync([lib]);
        var id = engine.Current.Data.Files.Single().Id;

        var ok = await engine.EditTrackTagsAsync(id, new TrackTags(Year: 2003, Genre: "Pop", Title: "Nuevo"));

        Assert.True(ok);
        Assert.Equal(new TrackTags("Nuevo", "Artista", null, "Alb", 2003, "Pop"), tags.ByContent["k1"]);   // «escrito» en el fichero
        var track = engine.Current.GetTrack(id)!;
        Assert.Equal(("Nuevo", "Pop", 2003), (track.Title, track.Genre, track.Year));
        Assert.Equal("2000-Pop/Alb/Nuevo.mp3", engine.Current.GetFile(id)!.RelPath);
        Assert.True(File.Exists(Abs(t, "2000-Pop/Alb/Nuevo.mp3")));
        Assert.False(File.Exists(Abs(t, "1990-Rock/Alb/Uno.mp3")));
        Assert.False(await engine.EditTrackTagsAsync("desconocido", new TrackTags(Title: "x")));
    }

    [Fact]
    public async Task Engine_EditingAlbumTags_MovesTheTrackToAnotherAlbum()
    {
        using var t = new TempDir();
        var (tags, lib) = Setup(t, template: "${album}/${titulo}");
        t.File("musica/x/a.mp3", "k1");
        tags.ByContent["k1"] = new TrackTags("Uno", "Artista", null, "Viejo", 1994, "Rock");
        var engine = new CatalogEngine(options: T.Options(tags: tags));
        await engine.RescanAsync([lib]);
        var id = engine.Current.Data.Files.Single().Id;

        await engine.EditTrackTagsAsync(id, new TrackTags(Album: "Nuevo"));

        var album = engine.Current.GetAlbum(engine.Current.GetTrack(id)!.AlbumId)!;
        Assert.Equal("Nuevo", album.Title);
        Assert.Single(engine.Current.Artists);
        Assert.Equal("Nuevo/Uno.mp3", engine.Current.GetFile(id)!.RelPath);
        Assert.DoesNotContain(engine.Current.Search("viejo"), h => h.Kind == HitKind.Album);
    }

    [Fact]
    public async Task Engine_LibraryWithoutTemplate_NeverMovesFiles_AndBadTemplateIsReported()
    {
        using var t = new TempDir();
        var (tags, lib) = Setup(t, template: "${titulo}");
        t.File("musica/x/a.mp3", "k1");
        tags.ByContent["k1"] = new TrackTags("Uno", "A", null, "B", 1994, "Rock");
        var engine = new CatalogEngine(options: T.Options(tags: tags));

        await engine.RescanAsync([lib with { Template = null }]);
        Assert.True(File.Exists(Abs(t, "x/a.mp3")));

        var bad = await engine.RescanAsync([lib with { Template = "sin variables" }]);
        Assert.Single(bad.Problems);
        Assert.True(File.Exists(Abs(t, "x/a.mp3")));
    }

    [Fact]
    public void Trackers_AreRecognisedAsMusic()
    {
        using var t = new TempDir();
        var (tags, lib) = Setup(t, template: "${titulo}");
        t.File("musica/Compositor/Módulos/01 - Tema.xm", "modulo");
        t.File("musica/Compositor/Módulos/02 - Otro.mod", "modulo2");

        var data = Scan(t, lib with { Template = null }, tags);

        Assert.Equal(2, data.Tracks.Count);
    }
}

public class AtlTagStoreTests
{
    /// <summary>WAV mínimo y válido (silencio) para probar la lectura y escritura reales de etiquetas.</summary>
    private static byte[] Wav()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        const int dataLen = 800;
        w.Write("RIFF"u8); w.Write(36 + dataLen); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(8000); w.Write(8000 * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(dataLen); w.Write(new byte[dataLen]);
        return ms.ToArray();
    }

    [Fact]
    public void WritesAndReadsRealTags()
    {
        using var t = new TempDir();
        var path = System.IO.Path.Combine(t.Path, "a.wav");
        File.WriteAllBytes(path, Wav());
        var store = new AtlTagStore();

        Assert.True(store.Write(path, new TrackTags(Title: "Título", Artist: "Artista", Album: "Álbum", Year: 1994, Genre: "Rock")));
        var back = store.Read(path);

        Assert.NotNull(back);
        Assert.Equal("Título", back.Title);
        Assert.Equal("Artista", back.Artist);
        Assert.Equal("Álbum", back.Album);
        Assert.Equal(1994, back.Year);
        Assert.Equal("Rock", back.Genre);
    }

    [Fact]
    public void WritingOnlySomeFields_KeepsTheOthers()
    {
        using var t = new TempDir();
        var path = System.IO.Path.Combine(t.Path, "a.wav");
        File.WriteAllBytes(path, Wav());
        var store = new AtlTagStore();
        store.Write(path, new TrackTags(Title: "Uno", Artist: "A"));

        store.Write(path, new TrackTags(Title: "Dos"));

        var back = store.Read(path)!;
        Assert.Equal(("Dos", "A"), (back.Title, back.Artist));
    }

    [Fact]
    public void UnreadableOrUnknownFiles_ReturnNull()
    {
        using var t = new TempDir();
        var store = new AtlTagStore();
        Assert.Null(store.Read(System.IO.Path.Combine(t.Path, "no-existe.mp3")));
        Assert.False(store.Write(System.IO.Path.Combine(t.Path, "no-existe.mp3"), new TrackTags(Title: "x")));
    }
}

public class CoverArtTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 7, 7];

    private static byte[] Wav()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        const int dataLen = 800;
        w.Write("RIFF"u8); w.Write(36 + dataLen); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(8000); w.Write(8000 * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(dataLen); w.Write(new byte[dataLen]);
        return ms.ToArray();
    }

    [Fact]
    public void FolderImage_IsFound_WithAnyCaseOfTheName()
    {
        using var t = new TempDir();
        var track = t.File("A/Disco/01 Uno.mp3", "x");
        File.WriteAllBytes(System.IO.Path.Combine(t.Path, "A", "Disco", "Folder.JPG"), Jpeg);
        var found = CoverArt.Find(track);
        Assert.Equal("image/jpeg", found!.ContentType);
        Assert.Equal(Jpeg, found.Bytes);
    }

    [Fact]
    public void FolderFile_ThatIsNotAnImage_IsIgnored()
    {
        using var t = new TempDir();
        var track = t.File("A/Disco/01 Uno.mp3", "x");
        t.File("A/Disco/cover.jpg", "<html>no soy una imagen</html>");
        Assert.Null(CoverArt.Find(track));
    }

    [Fact]
    public void EmbeddedPicture_IsUsed_WhenTheFolderHasNone()
    {
        using var t = new TempDir();
        var path = System.IO.Path.Combine(t.Dir("A/Disco"), "01.wav");
        File.WriteAllBytes(path, Wav());
        var atl = new ATL.Track(path);
        atl.EmbeddedPictures.Add(ATL.PictureInfo.fromBinaryData(Png, ATL.PictureInfo.PIC_TYPE.Front));
        Assert.True(atl.Save());

        var found = CoverArt.Find(path);
        Assert.NotNull(found);
        Assert.Equal("image/png", found.ContentType);
        Assert.Equal(Png, found.Bytes);
    }

    [Fact]
    public void NoCover_ReturnsNull_AndUnknownHeadersAreRejected()
    {
        using var t = new TempDir();
        Assert.Null(CoverArt.Find(t.File("A/Disco/01.mp3", "x")));
        Assert.Null(CoverArt.Find(System.IO.Path.Combine(t.Path, "no-existe.mp3")));
        Assert.Null(CoverArt.Check("GIF89a"u8.ToArray()));
        Assert.Null(CoverArt.Check([]));
    }
}
