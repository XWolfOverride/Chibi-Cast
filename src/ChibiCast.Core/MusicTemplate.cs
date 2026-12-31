using System.Text;

namespace ChibiCast;

/// <summary>Datos de una pista que alimentan la plantilla. Un campo vacío o <c>null</c> es «desconocido».</summary>
public sealed record TrackInfo(string? Title, string? Artist, string? Album, int? Year, string? Genre);

/// <summary>
/// Plantilla de organización de una biblioteca de música: <c>${decada}-${genero}/${album}/${titulo}</c>.
/// Variables: genero, autor, año (o ano), decada, titulo, album. El resto es texto literal; <c>/</c> separa carpetas.
/// El resultado no incluye la extensión. Ver <c>DOC/MUSICA.md</c>.
/// </summary>
public sealed class MusicTemplate
{
    public const string Unknown = "unknown";
    public const string UnknownDecade = "xxxx";
    private const int MaxComponent = 120;

    private static readonly string[] Reserved =
    [
        "con", "prn", "aux", "nul", "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
        "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9",
    ];

    private readonly List<(bool IsVariable, string Text)> parts;

    private MusicTemplate(string source, List<(bool, string)> parts)
    {
        Source = source;
        this.parts = parts;
    }

    public string Source { get; }

    /// <summary>Analiza una plantilla; devuelve <c>null</c> y el motivo en <paramref name="error"/> si no es válida.</summary>
    public static MusicTemplate? TryParse(string? text, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "La plantilla está vacía.";
            return null;
        }
        if (text.Contains('\\') || text.StartsWith('/'))
        {
            error = "La plantilla no puede empezar por '/' ni usar '\\'.";
            return null;
        }

        var parts = new List<(bool, string)>();
        var literal = new StringBuilder();
        var variables = 0;
        for (var i = 0; i < text.Length;)
        {
            if (text[i] == '$' && i + 1 < text.Length && text[i + 1] == '{')
            {
                var end = text.IndexOf('}', i + 2);
                if (end < 0)
                {
                    error = "Falta '}' al cerrar una variable.";
                    return null;
                }
                var name = text[(i + 2)..end].ToLowerInvariant();
                if (name is not ("genero" or "autor" or "año" or "ano" or "decada" or "titulo" or "album"))
                {
                    error = $"Variable desconocida: ${{{name}}}.";
                    return null;
                }
                if (literal.Length > 0) { parts.Add((false, literal.ToString())); literal.Clear(); }
                parts.Add((true, name == "ano" ? "año" : name));
                variables++;
                i = end + 1;
            }
            else
            {
                literal.Append(text[i++]);
            }
        }
        if (literal.Length > 0) parts.Add((false, literal.ToString()));

        if (variables == 0)
        {
            error = "La plantilla necesita al menos una variable.";
            return null;
        }
        if (parts.Where(p => !p.Item1).SelectMany(p => p.Item2.Split('/')).Any(s => s.Trim() is "." or ".."))
        {
            error = "La plantilla no puede contener '.' ni '..' como carpeta.";
            return null;
        }

        return new MusicTemplate(text, parts);
    }

    /// <summary>Ruta relativa (con '/', sin extensión) que corresponde a una pista.</summary>
    public string Render(TrackInfo info)
    {
        var sb = new StringBuilder();
        foreach (var (isVariable, text) in parts)
            sb.Append(isVariable ? Clean(Value(text, info)) : text);

        var components = sb.ToString().Split('/')
            .Select(Component).Where(c => c.Length > 0).ToList();
        return components.Count == 0 ? Unknown : string.Join('/', components);
    }

    private static string Value(string variable, TrackInfo i) => variable switch
    {
        "genero" => Or(i.Genre),
        "autor" => Or(i.Artist),
        "album" => Or(i.Album),
        "titulo" => Or(i.Title),
        "año" => i.Year is > 0 ? i.Year.Value.ToString("D4") : Unknown,
        "decada" => i.Year is > 0 ? (i.Year.Value / 10 * 10).ToString("D4") : UnknownDecade,
        _ => Unknown,
    };

    private static string Or(string? s) => string.IsNullOrWhiteSpace(s) ? Unknown : s.Trim();

    /// <summary>Un valor de variable nunca introduce carpetas: sus separadores se sustituyen.</summary>
    private static string Clean(string value) => value.Replace('/', '_');

    /// <summary>Hace válido para el sistema de ficheros un componente de ruta ya partido.</summary>
    private static string Component(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        foreach (var c in raw)
            sb.Append(c < ' ' || c is '<' or '>' or ':' or '"' or '|' or '?' or '*' or '\\' ? '_' : c);

        var s = sb.ToString().Trim().TrimEnd('.', ' ');
        if (s.Length > MaxComponent) s = s[..MaxComponent].TrimEnd('.', ' ');
        if (s.Length == 0) return Unknown;
        return Reserved.Contains(s.Split('.')[0].ToLowerInvariant()) ? s + "_" : s;
    }
}
