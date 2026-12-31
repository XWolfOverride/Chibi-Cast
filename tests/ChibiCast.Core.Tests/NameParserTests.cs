namespace ChibiCast;

public class NameParserTests
{
    [Theory]
    [InlineData("The Matrix (1999)", "The Matrix", 1999)]
    [InlineData("The.Matrix.1999.1080p.BluRay", "The Matrix", 1999)]
    [InlineData("Blade Runner 2049 (2017)", "Blade Runner 2049", 2017)]
    [InlineData("2001 A Space Odyssey", "2001 A Space Odyssey", null)]
    [InlineData("2001 A Space Odyssey (1968)", "2001 A Space Odyssey", 1968)]
    [InlineData("Amélie", "Amélie", null)]
    [InlineData("Mr. Robot", "Mr. Robot", null)]
    [InlineData("Dr_Strangelove_[1964]", "Dr Strangelove", 1964)]
    public void ParseTitleYear(string name, string title, int? year)
    {
        Assert.Equal((title, year), NameParser.ParseTitleYear(name));
    }

    [Theory]
    [InlineData("2005 - Mi álbum", "Mi álbum", 2005)]
    [InlineData("Mi álbum (2005)", "Mi álbum", 2005)]
    [InlineData("Mi álbum", "Mi álbum", null)]
    public void ParseAlbumFolder(string name, string title, int? year)
    {
        Assert.Equal((title, year), NameParser.ParseAlbumFolder(name));
    }

    [Theory]
    [InlineData("Serie - S01E02 - El piloto", 1, 2, "El piloto")]
    [InlineData("serie.s03e10.720p", 3, 10, "720p")]
    [InlineData("Serie 2x05", 2, 5, "")]
    [InlineData("Serie S01 E04", 1, 4, "")]
    public void ParseEpisodeWithSeason(string stem, int season, int number, string title)
    {
        var p = NameParser.ParseEpisode(stem);
        Assert.NotNull(p);
        Assert.Equal(season, p.Season);
        Assert.Equal(number, p.Number);
        Assert.Equal(title, p.Title);
    }

    [Theory]
    [InlineData("[PuyaSubs!] Darling in the FranXX - 01 [1080p][743C6551]", 1)]
    [InlineData("[PuyaSubs!] Darling in the FranXX - 05 [1080p][4E3BF5A0][V2]", 5)]
    [InlineData("[Teke]_Citrus_HDTV_E01.1080p-hi8-AAC.v2", 1)]
    [InlineData("[SUBB]_KILL_la_KILL_-_01_[26D09F4F]", 1)]
    [InlineData("[Dark-Subs]Afro_Samurai_01_(Xvid_SubEsp).[1CE48717]", 1)]
    [InlineData("Black Rock Shooter 01", 1)]
    [InlineData("Golden Boy - 01", 1)]
    [InlineData("Netsuzou Trap-01", 1)]
    [InlineData("Ranma 001", 1)]
    [InlineData("Mob Psycho 100 03", 3)]
    public void ParseEpisode_LooseNumbers(string stem, int number)
    {
        var p = NameParser.ParseEpisode(stem);
        Assert.NotNull(p);
        Assert.Equal(number, p!.Number);
        Assert.Null(p.Season);
    }

    [Fact]
    public void ParseEpisode_NoNumber_IsNull()
    {
        Assert.Null(NameParser.ParseEpisode("Extra"));
        Assert.Null(NameParser.ParseEpisode("[Grupo] Película (2010) [1080p]"));
    }

    [Theory]
    [InlineData("Overlord 3x5", 3, 5)]
    [InlineData("Overlord 3x12", 3, 12)]
    public void ParseEpisode_SingleDigitEpisode(string stem, int season, int number)
    {
        var p = NameParser.ParseEpisode(stem);
        Assert.Equal(season, p!.Season);
        Assert.Equal(number, p.Number);
    }

    [Theory]
    [InlineData("Ergo Proxy 16v2", 16)]
    [InlineData("[WHW-AnaF] Ergo Proxy 23v2 [BD 1072p][5A26209D]", 23)]
    public void ParseEpisode_RevisionSuffix(string stem, int number) =>
        Assert.Equal(number, NameParser.ParseEpisode(stem)!.Number);

    [Theory]
    [InlineData("Hyouka 11.5 Ova")]
    [InlineData("Elfen Lied 10.5 OVA")]
    [InlineData("Hyouka Ending")]
    public void ParseEpisode_HalfEpisodesAndExtras_AreNotMistakenForAWholeNumber(string stem) =>
        Assert.Null(NameParser.ParseEpisode(stem));

    [Theory]
    [InlineData("02", 2)]
    [InlineData("1", 1)]
    [InlineData("Season 3", 3)]
    [InlineData("00", 0)]
    public void ParseSeasonFolder_BareNumbers(string name, int season) =>
        Assert.Equal(season, NameParser.ParseSeasonFolder(name));

    [Fact]
    public void ParseEpisodeWithOnlyNumber()
    {
        var p = NameParser.ParseEpisode("07 - Un título");
        Assert.NotNull(p);
        Assert.Null(p.Season);
        Assert.Equal(7, p.Number);
        Assert.Equal("Un título", p.Title);
    }

    [Fact]
    public void ParseEpisodeWithoutNumberIsNull()
    {
        Assert.Null(NameParser.ParseEpisode("Resumen"));
        Assert.Null(NameParser.ParseEpisode("2001"));
    }

    [Theory]
    [InlineData("Season 02", 2)]
    [InlineData("Temporada 3", 3)]
    [InlineData("S4", 4)]
    [InlineData("Specials", 0)]
    [InlineData("Extras", null)]
    [InlineData("Serie", null)]
    public void ParseSeasonFolder(string name, int? expected)
    {
        Assert.Equal(expected, NameParser.ParseSeasonFolder(name));
    }

    [Theory]
    [InlineData("CD1", 1)]
    [InlineData("Disc 2", 2)]
    [InlineData("Disco-3", 3)]
    [InlineData("Bonus", null)]
    public void ParseDiscFolder(string name, int? expected)
    {
        Assert.Equal(expected, NameParser.ParseDiscFolder(name));
    }

    [Theory]
    [InlineData("01 - Canción", null, 1, "Canción")]
    [InlineData("01. Canción", null, 1, "Canción")]
    [InlineData("1-02 - Canción", 1, 2, "Canción")]
    [InlineData("2.10 Canción", 2, 10, "Canción")]
    [InlineData("03-Canción", null, 3, "Canción")]
    [InlineData("Sin número", null, 0, "Sin número")]
    public void ParseTrack(string stem, int? disc, int number, string title)
    {
        var t = NameParser.ParseTrack(stem);
        Assert.Equal(disc, t.Disc);
        Assert.Equal(number, t.Number);
        Assert.Equal(title, t.Title);
    }
}
