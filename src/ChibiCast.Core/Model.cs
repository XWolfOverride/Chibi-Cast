using System.Text.Json.Serialization;

namespace ChibiCast;

/// <summary>Tipo de contenido de una biblioteca.</summary>
public enum LibraryKind
{
    Movies,
    Series,
    Music,
}

/// <summary>
/// Una carpeta de medios configurada. <c>Id</c> lo elige quien configura (minúsculas, cifras, - y _).
/// <c>Template</c> (solo música): plantilla de organización en disco, por ejemplo <c>${decada}-${genero}/${album}/${titulo}</c>;
/// <c>null</c> = el servidor no mueve nada (ver <c>DOC/MUSICA.md</c>).
/// <c>Group</c>: la biblioteca que ve el usuario. Una biblioteca de la configuración puede tener varias carpetas y cada una
/// es un <see cref="Library"/> interno (así los identificadores relativos no se mezclan), todas con el mismo grupo;
/// <c>null</c> = ella misma. El acceso, el nombre y la navegación van por grupo; dos bibliotecas separadas no se unen aunque
/// sean del mismo tipo.
/// </summary>
public sealed record Library(string Id, string Name, LibraryKind Kind, string Path, string? Template = null, string? Group = null)
{
    [JsonIgnore]
    public string GroupId => Group ?? Id;
}

/// <summary>
/// Un fichero de vídeo o audio. <c>Id</c> se asigna al verlo por primera vez y lo acompaña aunque se mueva o renombre
/// (ver <c>DOC/IDENTIDAD.md</c>). <c>RelPath</c> es relativo a la biblioteca y con '/'.
/// </summary>
/// <param name="QuickHash">MD5 (hex) del primer MiB del fichero; junto con el tamaño es la comprobación rápida.</param>
/// <param name="Sha1">SHA-1 (hex) del fichero entero; se calcula en segundo plano y puede ser <c>null</c>.</param>
/// <param name="WorkId">Película o episodio al que pertenece (en vídeo); <c>null</c> en música.</param>
/// <param name="MissingSinceUtc">Desde cuándo no aparece en disco; <c>null</c> si está presente.</param>
public sealed record MediaFile(
    string Id, string LibraryId, string RelPath, long Size, DateTime ModifiedUtc,
    string QuickHash, string? Sha1, string? WorkId, DateTime? MissingSinceUtc)
{
    [JsonIgnore]
    public bool IsPresent => MissingSinceUtc is null;
}

/// <summary>Identificadores en fuentes externas por nombre de fuente (<c>tvdb</c>, <c>tmdb</c>...).</summary>
public static class ExternalIds
{
    public static IReadOnlyDictionary<string, string> None { get; } = new Dictionary<string, string>();
}

// Las obras guardan sus claves de coincidencia (lista, por si se fusionan obras) y, si el usuario la fijó, la
// variante preferida.

public sealed record Movie(
    string Id, string LibraryId, string Title, int? Year, IReadOnlyList<string> MatchKeys,
    IReadOnlyDictionary<string, string> External, string? PreferredFileId);

public sealed record Series(
    string Id, string LibraryId, string Title, int? Year, IReadOnlyList<string> MatchKeys,
    IReadOnlyDictionary<string, string> External);

/// <summary><c>Number</c> 0 = no se pudo deducir del nombre; <c>Title</c> puede ir vacío.</summary>
public sealed record Episode(
    string Id, string SeriesId, int Season, int Number, string Title, IReadOnlyList<string> MatchKeys,
    IReadOnlyDictionary<string, string> External, string? PreferredFileId);

/// <summary>Los identificadores de artista y álbum salen de sus nombres: no dependen de dónde estén los ficheros.</summary>
public sealed record Artist(string Id, string LibraryId, string Name);

/// <summary><c>Title</c> vacío = pistas sin álbum.</summary>
public sealed record Album(string Id, string ArtistId, string Title, int? Year);

/// <summary>
/// La pista es su fichero: <c>Id</c> es el identificador del <see cref="MediaFile"/>. Los datos son una copia de las
/// etiquetas del fichero. <c>Artist</c> es el de la pista (puede diferir del del álbum).
/// </summary>
public sealed record Track(
    string Id, string AlbumId, int Disc, int Number, string Title, string Artist, string? Genre, int? Year);

/// <summary>Todo el catálogo en una forma serializable. Es un dato del usuario (identificadores, vínculos, correcciones).</summary>
public sealed record CatalogData(
    int Version,
    DateTime ScannedUtc,
    IReadOnlyList<Library> Libraries,
    IReadOnlyList<MediaFile> Files,
    IReadOnlyList<Movie> Movies,
    IReadOnlyList<Series> Shows,
    IReadOnlyList<Episode> Episodes,
    IReadOnlyList<Artist> Artists,
    IReadOnlyList<Album> Albums,
    IReadOnlyList<Track> Tracks)
{
    public const int CurrentVersion = 2;

    public static CatalogData Empty { get; } = new(
        CurrentVersion, new DateTime(0, DateTimeKind.Utc), [], [], [], [], [], [], [], []);
}

public enum HitKind
{
    Movie,
    Series,
    Episode,
    Artist,
    Album,
    Track,
}

public sealed record SearchHit(HitKind Kind, string Id, string Title, string? Subtitle);

/// <summary>Resultado de escanear: el catálogo y los problemas encontrados (carpeta que falta, id inválido...).</summary>
public sealed record ScanResult(CatalogData Data, IReadOnlyList<string> Problems);
