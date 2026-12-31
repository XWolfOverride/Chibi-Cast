using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChibiCast;

/// <summary>
/// Persistencia del catálogo en un fichero JSON. Escritura atómica (fichero temporal y sustitución) con copia
/// previa en <c>.bak</c>; al leer, si el principal falta o está roto se prueba la copia.
/// </summary>
public static class CatalogStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    public static void Save(CatalogData data, string path)
    {
        var full = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(full)!;
        Directory.CreateDirectory(dir);

        var tmp = full + ".tmp";
        using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, data, Json);
            stream.Flush(true);
        }

        if (File.Exists(full)) File.Replace(tmp, full, full + ".bak");
        else File.Move(tmp, full);
    }

    /// <summary>JSON del catálogo tal como se guarda (para pruebas y diagnóstico).</summary>
    internal static string ToJson(CatalogData data) => JsonSerializer.Serialize(data, Json);

    /// <summary>Lee el catálogo, o <c>null</c> si no hay fichero válido (ni copia) o es de otra versión.</summary>
    public static CatalogData? TryLoad(string path)
    {
        var full = Path.GetFullPath(path);
        return TryRead(full) ?? TryRead(full + ".bak");
    }

    private static CatalogData? TryRead(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            using var stream = File.OpenRead(file);
            var data = JsonSerializer.Deserialize<CatalogData>(stream, Json);
            return data is { Version: CatalogData.CurrentVersion } ? data : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
