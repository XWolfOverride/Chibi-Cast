using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChibiCast.Server;

/// <summary>Una biblioteca tal como se escribe en <c>config.json</c>.</summary>
public sealed class LibraryConfig
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public LibraryKind Kind { get; set; }

    public string Path { get; set; } = "";

    /// <summary>Carpetas adicionales de la misma biblioteca (como las de Plex con varias ubicaciones).</summary>
    public List<string>? Paths { get; set; }

    /// <summary>Solo música: plantilla de organización (ver <c>DOC/MUSICA.md</c>); vacío = no mover nada.</summary>
    public string? Template { get; set; }

    /// <summary>
    /// Una biblioteca interna por carpeta (la primera conserva el id y las demás son <c>id-2</c>, <c>id-3</c>...), todas del
    /// mismo grupo: para el usuario es una sola biblioteca, con todas sus carpetas. Dos entradas distintas de la
    /// configuración son dos bibliotecas separadas, aunque sean del mismo tipo.
    /// </summary>
    public IEnumerable<Library> ToLibraries(bool organize)
    {
        var name = string.IsNullOrWhiteSpace(Name) ? Id : Name;
        var template = organize && !string.IsNullOrWhiteSpace(Template) ? Template : null;
        var all = new List<string>();
        if (!string.IsNullOrWhiteSpace(Path)) all.Add(Path);
        all.AddRange((Paths ?? []).Where(p => !string.IsNullOrWhiteSpace(p)));
        for (var i = 0; i < all.Count; i++)
            yield return new Library(i == 0 ? Id : $"{Id}-{i + 1}", name, Kind, all[i], template, Group: Id);
    }
}

/// <summary>
/// Configuración del servidor, leída de <c>config.json</c> en la carpeta de datos. Las bibliotecas y el resto de ajustes
/// van en ese fichero; la única variable de entorno propia es <c>CHIBICAST_DATA</c>, que dice dónde está la carpeta de datos.
/// </summary>
public sealed class ServerConfig
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public List<LibraryConfig> Libraries { get; set; } = [];

    /// <summary>Cuenta técnica para accesos no interactivos; se lee en caliente (ver <see cref="TechnicalUser"/>).</summary>
    public TechnicalUserConfig TechnicalUser { get; set; } = new();

    /// <summary>Fuente de metadatos (carátulas, sinopsis, títulos); sin clave solo se muestran títulos deducidos.</summary>
    public MetadataConfig Metadata { get; set; } = new();

    /// <summary>Integración con el hub de identidad (solo la usa el host <c>ChibiCast.Hub</c>).</summary>
    public HubConfig? Hub { get; set; }

    /// <summary>
    /// Clave de acceso única (fase 2, un solo usuario). Vacía = sin autenticación: solo para redes de confianza.
    /// </summary>
    public string? AccessToken { get; set; }

    /// <summary>
    /// Inicio de sesión con cuentas locales (usuario y contraseña, en <c>cuentas.json</c>): sustituye a la clave única. Si el host
    /// tiene un hub de identidad configurado, manda el hub. La primera cuenta se crea con <c>user add</c> (<c>DOC/AUTENTICACION.md</c>).
    /// </summary>
    public bool LocalLogin { get; set; }

    /// <summary>Cada cuántos minutos se reescanean las bibliotecas; 0 = solo al arrancar y a petición.</summary>
    public int ScanIntervalMinutes { get; set; } = 60;

    /// <summary>Lee la configuración; si el fichero no existe, devuelve una vacía.</summary>
    public static ServerConfig Load(string path)
    {
        if (!File.Exists(path)) return new ServerConfig();
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<ServerConfig>(stream, Json) ?? new ServerConfig();
    }

    /// <summary>
    /// Reorganización automática de la música en disco (plantillas de las bibliotecas). Desactivada por defecto: sin
    /// <c>"organizeMusic": true</c> las plantillas se ignoran y no se mueve ningún fichero.
    /// </summary>
    public bool OrganizeMusic { get; set; }

    /// <summary>Ruta o nombre de ffmpeg para la transcodificación a HLS.</summary>
    public string FfmpegPath { get; set; } = "ffmpeg";

    /// <summary>Máximo de transcodificaciones simultáneas.</summary>
    public int MaxTranscodes { get; set; } = 2;

    public IReadOnlyList<Library> ToLibraries() => Libraries.SelectMany(l => l.ToLibraries(OrganizeMusic)).ToList();
}

/// <summary>Ver <see cref="TechnicalUser"/>. Sin clave de al menos 24 caracteres no hay cuenta, esté activada o no.</summary>
public sealed class TechnicalUserConfig
{
    public bool Enabled { get; set; }
    public string? Token { get; set; }

    /// <summary>Puede lanzar tareas de mantenimiento (reescanear). Por defecto solo lee.</summary>
    public bool Admin { get; set; }
}

/// <summary>Datos del hub de identidad. Sin esta sección no se usa el hub.</summary>
public sealed class HubConfig
{
    public string Authority { get; set; } = "https://id.xwolf.es/";
    public string ClientId { get; set; } = "chibicast";

    /// <summary>Dirección pública de esta aplicación (HTTPS); es a la que llama el hub.</summary>
    public string AppUrl { get; set; } = "";
}
