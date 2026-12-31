using System.Globalization;
using System.Text.RegularExpressions;

namespace ChibiCast;

/// <summary>
/// Deduce un título legible a partir de un nombre de carpeta o fichero (quita etiquetas de release, calidad, idioma y
/// dominios web). Sirve para **buscar** metadatos y como respaldo mientras no los haya: la interfaz no muestra nunca
/// el nombre del fichero tal cual.
/// </summary>
public static partial class NameGuess
{
    private static readonly HashSet<string> Tags = new(StringComparer.OrdinalIgnoreCase)
    {
        "dvdrip", "dvd", "hdrip", "brrip", "bdrip", "bluray", "blu-ray", "webrip", "web-dl", "webdl", "web", "hdtv",
        "microhd", "ts-hq", "hdts", "screener", "x264", "x265", "h264", "h265", "hevc", "xvid", "divx", "ac3", "dts",
        "aac", "mp3", "hd", "fullhd", "uhd", "4k", "1080p", "720p", "480p", "2160p", "1080", "720", "castellano",
        "spanish", "español", "espanol", "latino", "subs", "subtitulada", "dual", "multi", "remux", "extended",
        "imax", "proper", "repack", "avi", "mkv", "mp4", "www", "wwww", "divxtotal", "elitetorrent", "newpct", "newpct1",
        "lokotorrents", "atomixhq", "pctnew", "descargas2020", "torrentrapid", "mejortorrent", "bdr1080", "trial",
    };


    [GeneratedRegex(@"[\[\(\{][^\]\)\}]*[\]\)\}]")]
    private static partial Regex Group();

    [GeneratedRegex(@"(?<=\S)\s*\[[^\]]*\]\s*$")]
    private static partial Regex TrailingBracket();

    [GeneratedRegex(@"(?i)\b(?:www\.)?[a-z0-9-]+\.(?:com|net|org|biz|es|info|tv|cc|io|ws)\b")]
    private static partial Regex Domain();

    [GeneratedRegex(@"[._]+")]
    private static partial Regex Dots();

    /// <summary>Un punto entre dos letras separa palabras («Perfect blue.HDrip»); entre cifras no («Evangelion 2.22»).</summary>
    [GeneratedRegex(@"(?<=\p{L})\.(?=\p{L})")]
    private static partial Regex DotBetweenLetters();

    /// <summary>Resolución pegada al nombre: «ToyStory2M1080», «BeetlejuiceM1080», «…BDR1080».</summary>
    [GeneratedRegex(@"(?i)(?<=[A-Za-z0-9])(?:m|bdr|hd|md)?(?:480|720|1080|2160)p?\b")]
    private static partial Regex GluedQuality();

    /// <summary>Resto de un corchete cuya apertura se perdió: «BDRip] La Tumba…», «A-H] Hyper Future Vision…».</summary>
    [GeneratedRegex(@"^[^\[\]\(\)]{1,30}\]\s*")]
    private static partial Regex StrayPrefix();

    [GeneratedRegex(@"(?i)^(?:cd|dvd|disc|disco|part|parte|pt)\d{1,2}$|^(?:m|bdr|hd|md)?(?:480|720|1080|2160)p?$")]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>Título limpio (nunca vacío si había texto).</summary>
    public static string Clean(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var dotted = !raw.Contains(' ');
        var s = StrayPrefix().Replace(raw, "");
        s = Group().Replace(s, m => IsTagGroup(m.Value) ? " " : m.Value);
        s = Domain().Replace(s, " ");
        // Lo que va entre corchetes al final es casi siempre el grupo que publicó el fichero.
        s = TrailingBracket().Replace(s, "");
        s = GluedQuality().Replace(s, " ");
        // Nombres con puntos o guiones bajos como separadores («La.lista.de.Schindler.cd1»).
        s = dotted ? Dots().Replace(s, " ") : DotBetweenLetters().Replace(s.Replace('_', ' '), " ");

        s = Unclosed().Replace(s, "");      // «Sherlock Holmes (anime» (el año cortó el paréntesis)
        var words = Spaces().Replace(s, " ").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        // A partir de la primera etiqueta (y no al principio) todo lo demás es ruido de release.
        for (var i = 1; i < words.Count; i++)
            if (IsTag(words[i])) { words.RemoveRange(i, words.Count - i); break; }

        var result = string.Join(' ', words).Trim(' ', '-', '–', '.', ',');
        return result.Length > 0 ? result : NameParser.Clean(raw);
    }

    [GeneratedRegex(@"(?i)\b(?:anime|animaci[oó]n|animation|cartoons?|dibujos)\b")]
    private static partial Regex AnimeWord();

    /// <summary>¿El nombre (o el de la biblioteca) dice que es animación?</summary>
    public static bool MentionsAnime(string text) => AnimeWord().IsMatch(text);

    [GeneratedRegex(@"\s*[\(\[][^\)\]]*$")]
    private static partial Regex Unclosed();

    [GeneratedRegex(@"^(?:\d{1,2}|(?:19|20)\d{2})[ .)-]+(?=\D)")]
    private static partial Regex LeadingIndex();

    [GeneratedRegex(@"(?i)\bep?\.?\s?\d{1,2}\b")]
    private static partial Regex EpisodeNumber();

    [GeneratedRegex(@"\(([^)]{3,})\)")]
    private static partial Regex Parenthesized();

    [GeneratedRegex(@"['""‘’“”]([^'""‘’“”]{3,})['""‘’“”]")]
    private static partial Regex Quoted();

    [GeneratedRegex(@"\s+\d{1,3}$")]
    private static partial Regex TrailingNumber();

    [GeneratedRegex(@"\s0\d$")]
    private static partial Regex TrailingZeroNumber();

    [GeneratedRegex(@"(?<=[a-z])(?=[A-Z])")]
    private static partial Regex CamelHump();

    [GeneratedRegex(@"(?<=[A-Za-z])(?=\d+(?:\s|$))")]
    private static partial Regex LetterDigit();

    /// <summary>
    /// Textos con los que buscar una obra, del más fiel al más recortado. TMDB y las demás fuentes reciben una sola
    /// cadena y la comparan con los títulos de cada obra, así que hay que ir probando versiones más limpias: sin número
    /// de lista o año delante, con las palabras pegadas separadas («ToyStory2»), con los numerales alternativos
    /// («Alien 3», «Alien III», «Alien³»), por cada trozo entre guiones, con lo que va entre paréntesis o comillas,
    /// y por fin quitando palabras del final.
    /// </summary>
    public static IReadOnlyList<string> Queries(string raw)
    {
        var first = Clean(raw);
        var list = new List<string> { first };
        void Add(string s)
        {
            s = Spaces().Replace(s, " ").Trim(' ', '-', '–', ',', '.');
            if (s.Length >= 3 && !list.Contains(s, StringComparer.OrdinalIgnoreCase)) list.Add(s);
        }

        var noIndex = LeadingIndex().Replace(first, "");
        Add(noIndex);
        var bases = new List<string> { first };
        if (noIndex != first) bases.Add(noIndex);

        // Palabras pegadas: «ToyStory2» → «Toy Story 2».
        foreach (var b in bases.ToList())
        {
            var glued = LetterDigit().Replace(CamelHump().Replace(b, " "), " ");
            if (glued != b) { Add(glued); bases.Add(glued); }
        }

        foreach (var basis in bases)
        {
            var dash = basis.IndexOf(" - ", StringComparison.Ordinal);
            if (dash > 0) Add(basis[..dash]);
            var paren = basis.IndexOf('(');
            if (paren > 0) Add(basis[..paren]);
            Add(EpisodeNumber().Replace(basis, " "));
            Add(TrailingZeroNumber().Replace(basis, ""));          // «Clerks 01» → «Clerks»

            foreach (Match m in Parenthesized().Matches(basis)) Add(m.Groups[1].Value);        // «Pritiazhenie (Attraction)»
            foreach (Match m in Quoted().Matches(basis)) Add(m.Groups[1].Value);               // «… Film- 'Robot On The Road'»
            foreach (var part in basis.Split(" - ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (part != basis) Add(TrailingNumber().Replace(part, ""));                    // «Hyper Future Vision - Gunnm 02»
        }

        // Sin ningún grupo entre corchetes o paréntesis: «Depredador [Reparado] by JAVI0210» → «Depredador by JAVI0210».
        foreach (var basis in bases.ToList())
        {
            var bare = Group().Replace(basis, " ");
            if (bare != basis) { Add(bare); bases.Add(Spaces().Replace(bare, " ").Trim()); }
        }

        // «Alien 3» se llama «Alien III» o «Alien³»; «Rocky IV», «Rocky 4».
        foreach (var basis in bases)
        {
            var arabic = TrailingArabic().Match(basis);
            if (arabic.Success && int.Parse(arabic.Groups["n"].Value, CultureInfo.InvariantCulture) is >= 2 and <= 10 and var n)
            {
                Add($"{arabic.Groups["t"].Value} {Roman[n]}");
                if (n is 2 or 3) Add($"{arabic.Groups["t"].Value}{(n == 2 ? '²' : '³')}");
            }
            var roman = TrailingRoman().Match(basis);
            if (roman.Success && Array.IndexOf(Roman, roman.Groups["n"].Value.ToUpperInvariant()) is >= 2 and var r)
                Add($"{roman.Groups["t"].Value} {r}");
            // Sin numerales sueltos ni puntuación: «Alien IV, Resurreccion» → «Alien Resurreccion».
            Add(Punctuation().Replace(RomanToken().Replace(basis, " "), " "));
        }

        // Último recurso: recortar palabras del final («KUNG FURY Official Movie» → «KUNG FURY», «Depredador by X» →
        // «Depredador»), hasta tres; una sola palabra solo si es larga.
        var core = bases[^1];
        foreach (var stop in new[] { " - ", "(" })
            if (core.IndexOf(stop, StringComparison.Ordinal) is > 0 and var at) core = core[..at];
        var words = Spaces().Replace(core, " ").Trim().Split(' ');
        for (var cut = 1; cut <= 3 && words.Length - cut >= 1; cut++)
        {
            var kept = words[..^cut];
            if (kept.Length == 1 && kept[0].Length < 5) break;
            Add(string.Join(' ', kept));
        }
        return list;
    }


    private static readonly string[] Roman = ["", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X"];

    [GeneratedRegex(@"^(?<t>.+?)\s+(?<n>\d{1,2})$")]
    private static partial Regex TrailingArabic();

    [GeneratedRegex(@"^(?<t>.+?)\s+(?<n>(?:II|III|IV|V|VI|VII|VIII|IX|X))$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingRoman();

    [GeneratedRegex(@"\b(?:II|III|IV|V|VI|VII|VIII|IX|X)\b")]
    private static partial Regex RomanToken();

    [GeneratedRegex(@"[,;:¡!¿?]+")]
    private static partial Regex Punctuation();

    private static bool IsTagGroup(string group)
    {
        var inner = group[1..^1];
        if (Domain().IsMatch(inner)) return true;
        return Spaces().Replace(Dots().Replace(inner, " "), " ").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Any(IsTag);
    }

    private static bool IsTag(string word)
    {
        var w = word.Trim('-', ',', '.', '[', ']', '(', ')');
        return Tags.Contains(w) || TagPattern().IsMatch(w);
    }
}
