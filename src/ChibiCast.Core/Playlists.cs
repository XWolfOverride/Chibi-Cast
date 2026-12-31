using System.Globalization;

namespace ChibiCast;

/// <summary>Una condición de una playlist inteligente: <c>campo operador valor</c>.</summary>
public sealed record Rule(string Field, string Op, string Value);

/// <summary>
/// Reglas de una playlist inteligente. <c>Match</c> es <c>all</c> (todas) o <c>any</c> (alguna); <c>Sort</c> es
/// <c>random</c>, <c>title</c>, <c>artist</c>, <c>album</c>, <c>year</c> o <c>rating</c>; <c>Limit</c>, un máximo de pistas.
/// </summary>
public sealed record SmartRules(string Match, IReadOnlyList<Rule> Rules, string Sort = "artist", int? Limit = null);

/// <summary>
/// Lista de reproducción. Manual: <c>Tracks</c> guarda identificadores de pista (de fichero, así que sobreviven a mover
/// o renombrar). Inteligente: <c>Smart</c> guarda las reglas y las pistas se calculan al abrirla. <c>Source</c>: de dónde
/// se importó (por ejemplo <c>plex:123</c>), para actualizarla al volver a importar; <c>null</c> = creada aquí.
/// </summary>
public sealed record Playlist(
    string Id, string Name, SmartRules? Smart, IReadOnlyList<string> Tracks, IReadOnlyList<string> SharedWith,
    DateTime CreatedUtc, DateTime UpdatedUtc, string? Source = null)
{
    public bool IsSmart => Smart is not null;
}

/// <summary>Campos, operadores y evaluación de las playlists inteligentes.</summary>
public static class SmartPlaylist
{
    public static readonly IReadOnlySet<string> TextFields = new HashSet<string> { "title", "artist", "album", "genre", "format", "library" };
    public static readonly IReadOnlySet<string> NumberFields = new HashSet<string> { "year", "rating" };
    private static readonly HashSet<string> TextOps = ["contains", "notcontains", "equals", "notequals", "startswith"];
    private static readonly HashSet<string> NumberOps = ["eq", "ne", "gt", "ge", "lt", "le"];
    private static readonly HashSet<string> Sorts = ["random", "title", "artist", "album", "year", "rating"];

    public const int MaxRules = 20, MaxValueLength = 200, MaxLimit = 20000;

    /// <summary>Mensaje de lo que está mal en las reglas, o <c>null</c> si son válidas.</summary>
    public static string? Validate(SmartRules? r)
    {
        if (r is null) return "rules";
        if (r.Match is not ("all" or "any")) return "match";
        if (r.Rules.Count is 0 or > MaxRules) return "rules";
        if (!Sorts.Contains(r.Sort)) return "sort";
        if (r.Limit is < 1 or > MaxLimit) return "limit";
        foreach (var rule in r.Rules)
        {
            if (rule.Value is null || rule.Value.Length > MaxValueLength) return "value";
            if (TextFields.Contains(rule.Field))
            {
                if (!TextOps.Contains(rule.Op)) return "op";
            }
            else if (NumberFields.Contains(rule.Field))
            {
                if (!NumberOps.Contains(rule.Op)) return "op";
                if (!int.TryParse(rule.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n)
                    || (rule.Field == "rating" && n is < 0 or > 5)) return "value";
            }
            else return "field";
        }
        return null;
    }

    /// <summary>Pistas que cumplen las reglas, ordenadas y recortadas. <paramref name="rating"/> da la nota de quien mira (0 = sin nota).</summary>
    public static IReadOnlyList<Track> Evaluate(Snapshot s, SmartRules r, Func<string, int> rating, Random? rng = null)
    {
        var matches = new List<(Track T, Album A, Artist Ar, int Rating)>();
        foreach (var t in s.Tracks)
        {
            if (s.GetAlbum(t.AlbumId) is not { } album || s.GetArtist(album.ArtistId) is not { } artist) continue;
            var stars = rating(t.Id);
            bool Test(Rule rule) => Matches(s, t, album, artist, stars, rule);
            if (r.Match == "all" ? r.Rules.All(Test) : r.Rules.Any(Test)) matches.Add((t, album, artist, stars));
        }

        IEnumerable<(Track T, Album A, Artist Ar, int Rating)> ordered = r.Sort switch
        {
            "random" => matches.OrderBy(_ => (rng ?? Random.Shared).Next()),
            "title" => matches.OrderBy(m => TextFold.Fold(m.T.Title), StringComparer.Ordinal),
            "album" => matches.OrderBy(m => TextFold.Fold(m.A.Title), StringComparer.Ordinal).ThenBy(m => m.T.Disc).ThenBy(m => m.T.Number),
            "year" => matches.OrderBy(m => m.T.Year ?? m.A.Year ?? int.MaxValue),
            "rating" => matches.OrderByDescending(m => m.Rating),
            _ => matches,                                       // artist: ya vienen en orden de biblioteca
        };
        var list = ordered.Select(m => m.T);
        return (r.Limit is { } n ? list.Take(n) : list).ToList();
    }

    private static bool Matches(Snapshot s, Track t, Album album, Artist artist, int stars, Rule rule)
    {
        if (NumberFields.Contains(rule.Field))
        {
            var want = int.Parse(rule.Value, CultureInfo.InvariantCulture);
            int? have = rule.Field == "rating" ? stars : t.Year ?? album.Year;
            if (have is null) return rule.Op == "ne";           // sin año no cumple nada salvo «distinto de»
            return rule.Op switch
            {
                "eq" => have == want, "ne" => have != want, "gt" => have > want,
                "ge" => have >= want, "lt" => have < want, _ => have <= want,
            };
        }

        var value = rule.Field switch
        {
            "title" => t.Title,
            "artist" => string.IsNullOrEmpty(t.Artist) ? artist.Name : t.Artist,
            "album" => album.Title,
            "genre" => t.Genre ?? "",
            "format" => s.GetFile(t.Id) is { } f ? Path.GetExtension(f.RelPath).TrimStart('.') : "",
            _ => artist.LibraryId,                              // library
        };
        var a = TextFold.Fold(value);
        var b = TextFold.Fold(rule.Value);
        return rule.Op switch
        {
            "contains" => a.Contains(b, StringComparison.Ordinal),
            "notcontains" => !a.Contains(b, StringComparison.Ordinal),
            "equals" => a == b,
            "notequals" => a != b,
            _ => a.StartsWith(b, StringComparison.Ordinal),     // startswith
        };
    }
}
