namespace ChibiCast;

/// <summary>
/// Etiquetas de una pista. Al leer, un campo que el fichero no tiene es <c>null</c>; al escribir, <c>null</c> significa
/// «no tocar». <c>Disc</c> y <c>Number</c> valen <c>null</c> si no están o son 0.
/// </summary>
public sealed record TrackTags(
    string? Title = null, string? Artist = null, string? AlbumArtist = null, string? Album = null,
    int? Year = null, string? Genre = null, int? Disc = null, int? Number = null);

/// <summary>Lectura y escritura de las etiquetas reales del fichero según su formato. Es una interfaz para las pruebas.</summary>
public interface ITagStore
{
    /// <summary>Etiquetas del fichero, o <c>null</c> si no se pudo leer.</summary>
    TrackTags? Read(string path);

    /// <summary>Escribe en el fichero los campos no nulos. Devuelve si se guardó.</summary>
    bool Write(string path, TrackTags tags);
}

/// <summary>Implementación con ATL.NET (MP3, FLAC, OGG, M4A, WAV, formatos tracker MOD/XM/IT/S3M, etc.).</summary>
public sealed class AtlTagStore : ITagStore
{
    public TrackTags? Read(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var t = new ATL.Track(path);
            // Sin etiqueta de título, ATL devuelve el nombre del fichero: eso no es una etiqueta.
            var title = Text(t.Title);
            if (string.Equals(title, Path.GetFileNameWithoutExtension(path), StringComparison.Ordinal)) title = null;
            return new TrackTags(
                title, Text(t.Artist), Text(t.AlbumArtist), Text(t.Album),
                Number(t.Year), Text(t.Genre), Number(t.DiscNumber), Number(t.TrackNumber));
        }
        catch (Exception)
        {
            return null;   // formato no reconocido o fichero ilegible: se usará el nombre
        }
    }

    public bool Write(string path, TrackTags tags)
    {
        if (!File.Exists(path)) return false;
        try
        {
            var t = new ATL.Track(path);
            if (tags.Title is not null) t.Title = tags.Title;
            if (tags.Artist is not null) t.Artist = tags.Artist;
            if (tags.AlbumArtist is not null) t.AlbumArtist = tags.AlbumArtist;
            if (tags.Album is not null) t.Album = tags.Album;
            if (tags.Year is not null) t.Year = tags.Year.Value;
            if (tags.Genre is not null) t.Genre = tags.Genre;
            if (tags.Disc is not null) t.DiscNumber = tags.Disc.Value;
            if (tags.Number is not null) t.TrackNumber = tags.Number.Value;
            return t.Save();
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string? Text(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static int? Number(int? n) => n is > 0 ? n : null;
}
