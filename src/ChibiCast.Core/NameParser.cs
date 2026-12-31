using System.Globalization;
using System.Text.RegularExpressions;

namespace ChibiCast;

internal sealed record ParsedEpisode(int? Season, int Number, string Title);

internal sealed record ParsedTrack(int? Disc, int Number, string Title);

/// <summary>Deduce títulos, años y números a partir de los nombres de ficheros y carpetas.</summary>
internal static partial class NameParser
{
    [GeneratedRegex(@"[\(\[](?<y>(?:19|20)\d{2})[\)\]]")]
    private static partial Regex BracketYear();

    [GeneratedRegex(@"(?<![0-9A-Za-z])(?<y>(?:19|20)\d{2})(?![0-9A-Za-z])")]
    private static partial Regex PlainYear();

    [GeneratedRegex(@"^(?<y>(?:19|20)\d{2})\s*[-.]\s*(?<t>.+)$")]
    private static partial Regex LeadingYear();

    [GeneratedRegex(@"(?<![A-Za-z0-9])[Ss](?<s>\d{1,2})[ ._-]?[Ee](?<e>\d{1,3})(?!\d)")]
    private static partial Regex SeasonEpisode();

    [GeneratedRegex(@"(?<![0-9])(?<s>\d{1,2})[xX](?<e>\d{1,3})(?![0-9])")]
    private static partial Regex NxMM();

    [GeneratedRegex(@"^\s*(?<e>\d{1,3})(?![0-9])[\s._-]*(?<t>.*)$")]
    private static partial Regex LeadingNumber();

    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)")]
    private static partial Regex Bracketed();

    [GeneratedRegex(@"(?<![0-9A-Za-z])(?<!\d\.)[Ee]?(?<e>\d{1,3})(?:[vV]\d{1,2})?(?![0-9A-Za-z])(?!\.\d{1,2}(?![0-9A-Za-z]))")]
    private static partial Regex LooseNumber();

    [GeneratedRegex(@"^(?:(?:season|temporada|series|saison|s)[\s._-]*)?(?<n>\d{1,2})$", RegexOptions.IgnoreCase)]
    private static partial Regex SeasonFolder();

    [GeneratedRegex(@"^(?:specials?|especiales)$", RegexOptions.IgnoreCase)]
    private static partial Regex SpecialsFolder();

    [GeneratedRegex(@"^(?:cd|disc|disco|disk)[\s._-]*(?<n>\d{1,2})$", RegexOptions.IgnoreCase)]
    private static partial Regex DiscFolder();

    [GeneratedRegex(@"^(?:(?<d>\d{1,2})[-.](?<n>\d{1,3})|(?<n2>\d{1,3}))[\s._-]+(?<t>.+)$")]
    private static partial Regex TrackName();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>Título y año de un nombre de película, serie o álbum (sin extensión).</summary>
    public static (string Title, int? Year) ParseTitleYear(string stem)
    {
        int? year = null;
        var title = stem;

        var bracket = BracketYear().Matches(stem);
        if (bracket.Count > 0)
        {
            var m = bracket[^1];
            year = int.Parse(m.Groups["y"].Value, CultureInfo.InvariantCulture);
            title = stem[..m.Index];
        }
        else
        {
            foreach (Match m in PlainYear().Matches(stem))
            {
                if (m.Index == 0) continue;
                year = int.Parse(m.Groups["y"].Value, CultureInfo.InvariantCulture);
                title = stem[..m.Index];
                break;
            }
        }

        title = Clean(title);
        if (title.Length == 0) title = Clean(stem);
        return (title, year);
    }

    /// <summary>Carpeta de álbum: admite «2005 - Título» además de «Título (2005)».</summary>
    public static (string Title, int? Year) ParseAlbumFolder(string name)
    {
        var lead = LeadingYear().Match(name);
        if (lead.Success)
            return (Clean(lead.Groups["t"].Value), int.Parse(lead.Groups["y"].Value, CultureInfo.InvariantCulture));
        return ParseTitleYear(name);
    }

    /// <summary>
    /// Lo que va delante de la marca de episodio («The Mandalorian 1x01» → «The Mandalorian»), o vacío. Sirve para
    /// recuperar los espacios de un título que la carpeta escribe junto («TheMandalorian»).
    /// </summary>
    public static string EpisodePrefix(string stem)
    {
        foreach (var rx in new[] { SeasonEpisode(), NxMM() })
        {
            var m = rx.Match(stem);
            if (m.Success) return Clean(stem[..m.Index]);
        }
        return "";
    }

    public static ParsedEpisode? ParseEpisode(string stem)
    {
        foreach (var rx in new[] { SeasonEpisode(), NxMM() })
        {
            var m = rx.Match(stem);
            if (!m.Success) continue;
            return new ParsedEpisode(
                int.Parse(m.Groups["s"].Value, CultureInfo.InvariantCulture),
                int.Parse(m.Groups["e"].Value, CultureInfo.InvariantCulture),
                Clean(stem[(m.Index + m.Length)..]));
        }

        var lead = LeadingNumber().Match(stem);
        if (lead.Success)
            return new ParsedEpisode(
                null, int.Parse(lead.Groups["e"].Value, CultureInfo.InvariantCulture), Clean(lead.Groups["t"].Value));
        // Último recurso (nombres de fansub y similares): «Serie 01», «Serie - 01 [1080p][CRC]», «Serie_E01.v2».
        // Se ignora lo que va entre corchetes o paréntesis y se toma el último número de 1 a 3 cifras.
        var bare = Bracketed().Replace(stem, " ");
        Match? last = null;
        foreach (Match m in LooseNumber().Matches(bare)) last = m;
        if (last is not null)
            return new ParsedEpisode(null, int.Parse(last.Groups["e"].Value, CultureInfo.InvariantCulture), "");
        return null;
    }

    /// <summary>Número de temporada de una carpeta («Season 02», «Temporada 2», «S2»); 0 para especiales.</summary>
    public static int? ParseSeasonFolder(string name)
    {
        var m = SeasonFolder().Match(name);
        if (m.Success) return int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture);
        return SpecialsFolder().IsMatch(name) ? 0 : null;
    }

    public static int? ParseDiscFolder(string name)
    {
        var m = DiscFolder().Match(name);
        return m.Success ? int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture) : null;
    }

    public static ParsedTrack ParseTrack(string stem)
    {
        var m = TrackName().Match(stem);
        if (!m.Success) return new ParsedTrack(null, 0, Clean(stem));

        int? disc = m.Groups["d"].Success ? int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture) : null;
        var number = int.Parse(
            m.Groups["n"].Success ? m.Groups["n"].Value : m.Groups["n2"].Value, CultureInfo.InvariantCulture);
        return new ParsedTrack(disc, number, Clean(m.Groups["t"].Value));
    }

    /// <summary>Quita separadores sobrantes; si el nombre no tiene espacios, los puntos y guiones bajos son espacios.</summary>
    public static string Clean(string s)
    {
        if (!s.Contains(' ')) s = s.Replace('.', ' ').Replace('_', ' ');
        s = Spaces().Replace(s, " ");
        return s.Trim(' ', '-', '.', '_', '(', '[');
    }
}
