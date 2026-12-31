namespace ChibiCast;

/// <summary>
/// Único punto de entrada al catálogo. Las lecturas usan siempre la instantánea vigente, sin bloqueos; los cambios
/// (reescaneos, ediciones, huellas completas) se hacen de uno en uno y publican la instantánea nueva de golpe.
/// </summary>
public sealed class CatalogEngine
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly string? storePath;
    private readonly ScanOptions options;
    private volatile Snapshot current = Snapshot.Empty;

    /// <param name="storePath">Fichero JSON del catálogo; <c>null</c> = solo en memoria. Es un dato del usuario.</param>
    /// <param name="options">Opciones del escaneo (huellas, generador de identificadores, retención).</param>
    public CatalogEngine(string? storePath = null, ScanOptions? options = null)
    {
        this.storePath = storePath;
        this.options = options ?? new ScanOptions();
    }

    public Snapshot Current => current;

    private sealed class ViewCache(Snapshot source)
    {
        public Snapshot Source { get; } = source;
        public System.Collections.Concurrent.ConcurrentDictionary<string, Snapshot> Views { get; } = new();
    }

    private volatile ViewCache viewCache = new(Snapshot.Empty);

    /// <summary>
    /// La instantánea limitada a unas bibliotecas (lo que ve un usuario). <c>null</c> = todas. Se guarda una por conjunto
    /// de bibliotecas y se descarta al publicarse un catálogo nuevo.
    /// </summary>
    public Snapshot View(IReadOnlySet<string>? libraryIds)
    {
        var cur = current;
        if (libraryIds is null) return cur;
        var cache = viewCache;
        if (!ReferenceEquals(cache.Source, cur)) viewCache = cache = new ViewCache(cur);
        var key = string.Join('|', libraryIds.Order(StringComparer.Ordinal));
        return cache.Views.GetOrAdd(key, _ => cur.Restricted(libraryIds));
    }

    /// <summary>Carga el catálogo guardado si existe y es válido. Devuelve si se cargó algo.</summary>
    public bool Load()
    {
        if (storePath is null) return false;
        var data = CatalogStore.TryLoad(storePath);
        if (data is null) return false;
        current = new Snapshot(data);
        return true;
    }

    /// <summary>Reescanea las bibliotecas indicadas, publica la instantánea nueva y guarda el catálogo.</summary>
    public async Task<ScanResult> RescanAsync(IEnumerable<Library> libraries, CancellationToken ct = default)
    {
        var libs = libraries.ToList();
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var previous = current.Data;
            var result = await Task.Run(() =>
            {
                // Si un corte dejó una reorganización a medias, se termina antes de mirar el disco.
                foreach (var lib in libs.Where(l => l.Kind == LibraryKind.Music && Directory.Exists(l.Path)))
                    MusicOrganizer.Recover(lib.Path);
                return LibraryScanner.Scan(libs, previous, DateTime.UtcNow, options);
            }, ct).ConfigureAwait(false);
            Publish(result.Data);

            var problems = result.Problems.ToList();
            foreach (var lib in result.Data.Libraries.Where(l => l.Kind == LibraryKind.Music && l.Template is not null))
                problems.AddRange(await Task.Run(() => OrganizeLocked(lib.Id).Problems, ct).ConfigureAwait(false));
            return problems.Count == result.Problems.Count ? result : result with { Problems = problems };
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Reescanea las bibliotecas de la instantánea vigente.</summary>
    public Task<ScanResult> RescanAsync(CancellationToken ct = default) => RescanAsync(current.Libraries, ct);

    /// <summary>Reorganiza una biblioteca de música según su plantilla. Sin plantilla, no hace nada.</summary>
    public async Task<OrganizeResult> OrganizeAsync(string libraryId, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Task.Run(() => OrganizeLocked(libraryId), ct).ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Cambia las etiquetas de una pista **en el propio fichero** y en el catálogo; si la biblioteca tiene plantilla,
    /// reorganiza (el fichero puede cambiar de carpeta). Devuelve si se pudo escribir.
    /// </summary>
    public async Task<bool> EditTrackTagsAsync(string trackId, TrackTags tags, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var snap = current;
            var file = snap.GetFile(trackId);
            var path = snap.ResolvePath(trackId);
            if (file is null || path is null || snap.GetTrack(trackId) is null) return false;
            if (!options.Tags.Write(path, tags)) return false;

            // Escribir cambia los bytes: se actualiza la identidad física del fichero sin tocar su identificador.
            var info = new FileInfo(path);
            var quick = options.Hasher.Quick(path);
            var files = snap.Data.Files.Select(f => f.Id == trackId
                ? f with { Size = info.Length, ModifiedUtc = info.LastWriteTimeUtc, QuickHash = quick, Sha1 = null }
                : f).ToList();
            Publish(CatalogEdits.SetTrackTags(snap.Data with { Files = files }, trackId, tags));

            await Task.Run(() => OrganizeLocked(file.LibraryId), ct).ConfigureAwait(false);
            return true;
        }
        finally
        {
            gate.Release();
        }
    }

    private OrganizeResult OrganizeLocked(string libraryId)
    {
        var lib = current.GetLibrary(libraryId);
        if (lib is null || lib.Kind != LibraryKind.Music || lib.Template is null) return OrganizeResult.None;

        var template = MusicTemplate.TryParse(lib.Template, out var error);
        if (template is null) return new OrganizeResult([], [$"Plantilla de la biblioteca '{lib.Id}' no válida: {error}"]);

        var plan = MusicOrganizer.Plan(current.Data, lib, template);
        if (plan.IsEmpty) return OrganizeResult.None;

        var result = MusicOrganizer.Apply(lib.Path, plan);
        var newPaths = result.Moved.Where(m => !m.IsCompanion && m.FileId is not null)
            .ToDictionary(m => m.FileId!, m => m.ToRel);
        if (newPaths.Count > 0)
        {
            var files = current.Data.Files.Select(f => newPaths.TryGetValue(f.Id, out var rel) ? f with { RelPath = rel } : f).ToList();
            Publish(current.Data with { Files = files });
        }
        return result;
    }

    /// <summary>Aplica un cambio del usuario (ver <see cref="CatalogEdits"/>), lo publica y lo guarda.</summary>
    public async Task EditAsync(Func<CatalogData, CatalogData> change, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var data = change(current.Data);
            if (!ReferenceEquals(data, current.Data)) Publish(data);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Calcula el SHA-1 de los ficheros que aún no lo tienen. La lectura se hace sin tomar el turno (puede tardar
    /// mucho) y el resultado se aplica después solo a los ficheros que no cambiaron mientras tanto.
    /// Devuelve cuántos SHA-1 se guardaron.
    /// </summary>
    public async Task<int> HashPendingAsync(int max = int.MaxValue, CancellationToken ct = default)
    {
        var pending = current.Data.Files
            .Where(f => f.IsPresent && f.Sha1 is null && current.GetLibrary(f.LibraryId) is not null)
            .Take(max).ToList();
        var computed = new List<(MediaFile File, string Sha1)>();

        foreach (var f in pending)
        {
            ct.ThrowIfCancellationRequested();
            var lib = current.GetLibrary(f.LibraryId);
            if (lib is null) continue;
            var path = Path.Combine(lib.Path, f.RelPath.Replace('/', Path.DirectorySeparatorChar));
            try
            {
                var sha = await Task.Run(() => options.Hasher.Sha1(path), ct).ConfigureAwait(false);
                computed.Add((f, sha));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        if (computed.Count == 0) return 0;

        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var byId = computed.ToDictionary(c => c.File.Id);
            var applied = 0;
            var files = current.Data.Files.Select(f =>
            {
                if (f.Sha1 is null && byId.TryGetValue(f.Id, out var c)
                    && c.File.Size == f.Size && c.File.ModifiedUtc == f.ModifiedUtc)
                {
                    applied++;
                    return f with { Sha1 = c.Sha1 };
                }
                return f;
            }).ToList();

            if (applied > 0) Publish(current.Data with { Files = files });
            return applied;
        }
        finally
        {
            gate.Release();
        }
    }

    private void Publish(CatalogData data)
    {
        current = new Snapshot(data);
        if (storePath is not null) CatalogStore.Save(data, storePath);
    }
}
