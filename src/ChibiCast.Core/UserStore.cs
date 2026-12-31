using System.Text.Json;

namespace ChibiCast;

/// <summary>
/// Datos de cada usuario (<c>usuarios.json</c>): valoraciones y playlists, siempre por identificadores de pista, que son
/// los del fichero y no cambian al mover o renombrar. Es un dato del usuario, no una caché: va en las copias de seguridad.
/// En memoria, con escritura atómica en cada cambio.
/// </summary>
public sealed class UserStore(string? path = null)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public sealed record KnownUser(string Id, string Name);
    public sealed record SharedPlaylist(string OwnerId, string OwnerName, Playlist Playlist);

    private sealed class UserRecord
    {
        public string Name { get; set; } = "";
        public Dictionary<string, int> Ratings { get; set; } = [];
        public Dictionary<string, Playlist> Playlists { get; set; } = [];

        /// <summary>Películas y episodios vistos (por identificador de obra) y cuándo.</summary>
        public Dictionary<string, DateTime> Watched { get; set; } = [];
    }

    private sealed class Data
    {
        public Dictionary<string, UserRecord> Users { get; set; } = [];
    }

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

    private UserRecord User(string id)
    {
        if (!data.Users.TryGetValue(id, out var u)) data.Users[id] = u = new UserRecord { Name = id };
        return u;
    }

    /// <summary>Anota al usuario (y su nombre) la primera vez que se le ve o si cambia de nombre.</summary>
    public void Touch(string id, string? name)
    {
        lock (gate)
        {
            var known = data.Users.TryGetValue(id, out var u);
            var newName = string.IsNullOrWhiteSpace(name) ? (known ? u!.Name : id) : name.Trim();
            if (known && u!.Name == newName) return;
            User(id).Name = newName;
            SaveLocked();
        }
    }

    public IReadOnlyList<KnownUser> Users()
    {
        lock (gate)
            return data.Users.Select(kv => new KnownUser(kv.Key, kv.Value.Name))
                .OrderBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public string NameOf(string id) { lock (gate) return data.Users.TryGetValue(id, out var u) ? u.Name : id; }
    public bool Knows(string id) { lock (gate) return data.Users.ContainsKey(id); }

    // ---- Valoraciones (de 1 a 5; 0 = sin valorar) ----

    public int Rating(string userId, string trackId)
    {
        lock (gate) return data.Users.TryGetValue(userId, out var u) && u.Ratings.TryGetValue(trackId, out var r) ? r : 0;
    }

    public void SetRating(string userId, string trackId, int stars)
    {
        if (stars is < 0 or > 5) throw new ArgumentOutOfRangeException(nameof(stars));
        lock (gate)
        {
            var u = User(userId);
            if (stars == 0) u.Ratings.Remove(trackId); else u.Ratings[trackId] = stars;
            SaveLocked();
        }
    }

    // ---- Vistos (películas y episodios) ----

    /// <summary>Copia de los identificadores vistos por el usuario.</summary>
    public IReadOnlySet<string> WatchedIds(string userId)
    {
        lock (gate) return data.Users.TryGetValue(userId, out var u) ? u.Watched.Keys.ToHashSet() : [];
    }

    /// <summary>Marca o desmarca como vistas esas obras. Devuelve cuántas cambiaron.</summary>
    public int SetWatched(string userId, IEnumerable<string> ids, bool watched, DateTime? whenUtc = null)
    {
        lock (gate)
        {
            var u = User(userId);
            var changed = 0;
            foreach (var id in ids.Distinct())
            {
                if (watched) { if (u.Watched.TryAdd(id, whenUtc ?? DateTime.UtcNow)) changed++; }
                else if (u.Watched.Remove(id)) changed++;
            }
            if (changed > 0) SaveLocked();
            return changed;
        }
    }

    /// <summary>Marca como vistas (con su fecha, si se conoce) las que aún no lo estaban. Una sola escritura.</summary>
    public int AddWatched(string userId, IReadOnlyDictionary<string, DateTime?> items)
    {
        lock (gate)
        {
            var u = User(userId);
            var changed = 0;
            foreach (var (id, when) in items)
                if (u.Watched.TryAdd(id, when ?? DateTime.UtcNow)) changed++;
            if (changed > 0) SaveLocked();
            return changed;
        }
    }

    /// <summary>Pone las valoraciones que el usuario aún no tiene (no pisa las suyas). Una sola escritura.</summary>
    public int AddRatings(string userId, IReadOnlyDictionary<string, int> stars)
    {
        lock (gate)
        {
            var u = User(userId);
            var changed = 0;
            foreach (var (id, n) in stars)
                if (n is >= 1 and <= 5 && !u.Ratings.ContainsKey(id)) { u.Ratings[id] = n; changed++; }
            if (changed > 0) SaveLocked();
            return changed;
        }
    }

    /// <summary>
    /// Crea o actualiza una playlist importada de otra aplicación. Se reconoce por <paramref name="source"/>: volver a
    /// importar la actualiza en vez de duplicarla, y nunca toca las playlists que no vienen de ahí.
    /// </summary>
    public (Playlist Playlist, bool Created) UpsertImported(string userId, string source, string name, SmartRules? smart, IEnumerable<string> tracks)
    {
        lock (gate)
        {
            var u = User(userId);
            var now = DateTime.UtcNow;
            var list = tracks.ToList();
            var existing = u.Playlists.Values.FirstOrDefault(p => p.Source == source);
            if (existing is not null)
            {
                var updated = existing with { Name = name, Smart = smart, Tracks = smart is null ? list : [], UpdatedUtc = now };
                u.Playlists[existing.Id] = updated;
                SaveLocked();
                return (updated, false);
            }
            var p = new Playlist(Guid.NewGuid().ToString("N")[..16], name, smart, smart is null ? list : [], [], now, now, source);
            u.Playlists[p.Id] = p;
            SaveLocked();
            return (p, true);
        }
    }

    // ---- Playlists ----

    public IReadOnlyList<Playlist> Playlists(string userId)
    {
        lock (gate)
            return data.Users.TryGetValue(userId, out var u)
                ? u.Playlists.Values.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList() : [];
    }

    /// <summary>Playlists de otros que se han compartido con este usuario.</summary>
    public IReadOnlyList<SharedPlaylist> SharedWith(string userId)
    {
        lock (gate)
            return data.Users.Where(kv => kv.Key != userId)
                .SelectMany(kv => kv.Value.Playlists.Values.Where(p => p.SharedWith.Contains(userId))
                    .Select(p => new SharedPlaylist(kv.Key, kv.Value.Name, p)))
                .OrderBy(x => x.Playlist.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>La playlist y su dueño, si el usuario puede verla (es suya o se la han compartido).</summary>
    public (string OwnerId, string OwnerName, Playlist Playlist)? Find(string viewerId, string playlistId)
    {
        lock (gate)
            foreach (var (ownerId, u) in data.Users)
                if (u.Playlists.TryGetValue(playlistId, out var p) && (ownerId == viewerId || p.SharedWith.Contains(viewerId)))
                    return (ownerId, u.Name, p);
        return null;
    }

    public Playlist Create(string ownerId, string name, SmartRules? smart, IEnumerable<string>? tracks = null)
    {
        lock (gate)
        {
            var now = DateTime.UtcNow;
            var p = new Playlist(Guid.NewGuid().ToString("N")[..16], name, smart, tracks?.ToList() ?? [], [], now, now);
            User(ownerId).Playlists[p.Id] = p;
            SaveLocked();
            return p;
        }
    }

    /// <summary>Cambia una playlist de este usuario (solo el dueño escribe). <c>null</c> si no existe o no es suya.</summary>
    public Playlist? Update(string ownerId, string playlistId, Func<Playlist, Playlist> change)
    {
        lock (gate)
        {
            if (!data.Users.TryGetValue(ownerId, out var u) || !u.Playlists.TryGetValue(playlistId, out var p)) return null;
            var updated = change(p) with { Id = p.Id, UpdatedUtc = DateTime.UtcNow };
            u.Playlists[p.Id] = updated;
            SaveLocked();
            return updated;
        }
    }

    public bool Delete(string ownerId, string playlistId)
    {
        lock (gate)
        {
            if (!data.Users.TryGetValue(ownerId, out var u) || !u.Playlists.Remove(playlistId)) return false;
            SaveLocked();
            return true;
        }
    }

    private void SaveLocked()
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
