using System.Text.Json;

namespace ChibiCast;

/// <summary>
/// Quién puede ver cada biblioteca. Una biblioteca sin ficha es de todos (así sigue todo igual hasta que el
/// administrador la reparta). Con ficha: la ven el dueño, los usuarios con los que la comparte y todos si está
/// marcada como abierta; el administrador las ve siempre. Va en <c>bibliotecas.json</c>, dato del usuario.
/// </summary>
public sealed class LibraryAccess(string? path = null)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public sealed record Entry(string? OwnerId, bool Everyone, IReadOnlyList<string> Users);

    private sealed class Data { public Dictionary<string, Entry> Libraries { get; set; } = []; }

    private readonly object gate = new();
    private Data data = new();

    public void Load()
    {
        if (path is null || !File.Exists(path)) return;
        try
        {
            using var stream = File.OpenRead(path);
            var loaded = JsonSerializer.Deserialize<Data>(stream, Json);
            if (loaded is not null) lock (gate) data = loaded;
        }
        catch (JsonException) { }
    }

    /// <summary>La ficha de la biblioteca; <c>null</c> = de todos, sin repartir.</summary>
    public Entry? Get(string libraryId) { lock (gate) return data.Libraries.GetValueOrDefault(libraryId); }

    public bool Allowed(string libraryId, string userId, bool isAdmin)
    {
        if (isAdmin) return true;
        var e = Get(libraryId);
        return e is null || e.Everyone || e.OwnerId == userId || e.Users.Contains(userId);
    }

    public bool IsOwner(string libraryId, string userId) => Get(libraryId)?.OwnerId == userId;

    /// <summary>Decide el reparto (lo hace el administrador).</summary>
    public void Set(string libraryId, string? ownerId, bool everyone, IEnumerable<string> users)
    {
        lock (gate)
        {
            data.Libraries[libraryId] = new Entry(ownerId, everyone, users.Where(u => u != ownerId).Distinct().ToList());
            Save();
        }
    }

    /// <summary>Cambia solo los usuarios con quienes se comparte (lo hace el dueño). No toca dueño ni «abierta».</summary>
    public bool SetShared(string libraryId, IEnumerable<string> users)
    {
        lock (gate)
        {
            if (!data.Libraries.TryGetValue(libraryId, out var e)) return false;
            data.Libraries[libraryId] = e with { Users = users.Where(u => u != e.OwnerId).Distinct().ToList() };
            Save();
            return true;
        }
    }

    private void Save()
    {
        if (path is null) return;
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var tmp = full + ".tmp";
        using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, data, Json);
            stream.Flush(true);
        }
        File.Move(tmp, full, overwrite: true);
    }
}
