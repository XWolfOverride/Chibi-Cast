using System.Text.Json;

namespace ChibiCast;

public sealed record PlannedMove(string? FileId, string FromRel, string ToRel, bool IsCompanion);

public sealed record OrganizationPlan(IReadOnlyList<PlannedMove> Moves)
{
    public bool IsEmpty => Moves.Count == 0;
}

public sealed record OrganizeResult(IReadOnlyList<PlannedMove> Moved, IReadOnlyList<string> Problems)
{
    public static OrganizeResult None { get; } = new([], []);
}

/// <summary>
/// Reorganiza una biblioteca de música según su plantilla (ver <c>DOC/MUSICA.md</c>). Planificar no toca el disco.
/// Aplicar es seguro ante interrupciones: cada fichero pasa primero a una zona de paso dentro de la biblioteca y de ahí a
/// su destino, con un diario que permite terminar lo que quedó a medias (<see cref="Recover"/>).
/// </summary>
public static class MusicOrganizer
{
    private const string WorkDir = ".chibicast";

    private sealed record JournalEntry(string? FileId, bool IsCompanion, string From, string To, string Stage);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    // ---- Planificación ----

    public static OrganizationPlan Plan(CatalogData data, Library library, MusicTemplate template)
    {
        var root = Path.GetFullPath(library.Path);
        var albums = data.Albums.ToDictionary(a => a.Id);
        var items = data.Files
            .Where(f => f.IsPresent && f.LibraryId == library.Id)
            .Join(data.Tracks, f => f.Id, t => t.Id, (f, t) => (File: f, Track: t))
            .OrderBy(x => x.File.RelPath, StringComparer.Ordinal)
            .ToList();

        var currentRels = items.Select(x => x.File.RelPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var targets = new Dictionary<string, string>(StringComparer.Ordinal);   // fileId -> ruta destino

        bool Foreign(string rel)
        {
            if (currentRels.Contains(rel)) return false;
            var full = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(full) || Directory.Exists(full);
        }

        string Candidate(string desired, int n)
        {
            if (n == 1) return desired;
            var ext = Path.GetExtension(desired);
            return desired[..^ext.Length] + "-" + n + ext;
        }

        // Pasa 1: quien ya está en una ruta válida para su plantilla (la base o una numerada) se queda.
        var desiredByFile = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (file, track) in items)
        {
            var album = albums.GetValueOrDefault(track.AlbumId);
            var info = new TrackInfo(track.Title, track.Artist, album?.Title, track.Year ?? album?.Year, track.Genre);
            var desired = template.Render(info) + Path.GetExtension(file.RelPath);
            desiredByFile[file.Id] = desired;

            for (var n = 1; n <= items.Count + 1; n++)
            {
                if (!string.Equals(Candidate(desired, n), file.RelPath, StringComparison.OrdinalIgnoreCase)) continue;
                if (claimed.Add(file.RelPath)) targets[file.Id] = file.RelPath;
                break;
            }
        }

        // Pasa 2: el resto, a la primera ruta libre (con -2, -3... antes de la extensión si hay coincidencia).
        foreach (var (file, _) in items)
        {
            if (targets.ContainsKey(file.Id)) continue;
            var desired = desiredByFile[file.Id];
            for (var n = 1; ; n++)
            {
                var cand = Candidate(desired, n);
                if (claimed.Contains(cand) || Foreign(cand)) continue;
                claimed.Add(cand);
                targets[file.Id] = cand;
                break;
            }
        }

        var moves = items
            .Where(x => !string.Equals(targets[x.File.Id], x.File.RelPath, StringComparison.Ordinal))
            .Select(x => new PlannedMove(x.File.Id, x.File.RelPath, targets[x.File.Id], false))
            .ToList();

        // Acompañantes: los de pista toman el nombre nuevo de su pista; los de álbum siguen a la primera pista de su carpeta.
        foreach (var group in items.GroupBy(x => Dir(x.File.RelPath)).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var lead = group.OrderBy(x => x.Track.Disc).ThenBy(x => x.Track.Number)
                .ThenBy(x => x.File.RelPath, StringComparer.Ordinal).First();
            var leadDir = Dir(targets[lead.File.Id]);
            var trackRels = group.Select(x => x.File.RelPath).ToList();

            foreach (var c in Companions.Find(root, group.Key, trackRels))
            {
                var name = c.RelPath[(c.RelPath.LastIndexOf('/') + 1)..];
                string desired;
                if (c.OwnerRelPath is not null)
                {
                    var owner = group.First(x => x.File.RelPath == c.OwnerRelPath);
                    var ownerTarget = targets[owner.File.Id];
                    var ownerStem = Path.GetFileNameWithoutExtension(c.OwnerRelPath);
                    var newStem = Path.GetFileNameWithoutExtension(ownerTarget);
                    desired = Join(Dir(ownerTarget), newStem + name[ownerStem.Length..]);
                }
                else
                {
                    desired = Join(leadDir, name);
                }

                string? chosen = null;
                for (var n = 1; n <= 1000 && chosen is null; n++)
                {
                    var cand = CompanionCandidate(desired, n);
                    if (string.Equals(cand, c.RelPath, StringComparison.OrdinalIgnoreCase) && claimed.Add(cand)) chosen = cand;
                }
                for (var n = 1; n <= 1000 && chosen is null; n++)
                {
                    var cand = CompanionCandidate(desired, n);
                    if (claimed.Contains(cand) || Foreign(cand) && !string.Equals(cand, c.RelPath, StringComparison.OrdinalIgnoreCase)) continue;
                    claimed.Add(cand);
                    chosen = cand;
                }
                if (chosen is not null && !string.Equals(chosen, c.RelPath, StringComparison.Ordinal))
                    moves.Add(new PlannedMove(null, c.RelPath, chosen, true));
            }
        }

        return new OrganizationPlan(moves);
    }

    private static string CompanionCandidate(string desired, int n)
    {
        if (n == 1) return desired;
        var ext = Path.GetExtension(desired);
        return desired[..^ext.Length] + "-" + n + ext;
    }

    private static string Dir(string rel)
    {
        var i = rel.LastIndexOf('/');
        return i < 0 ? "" : rel[..i];
    }

    private static string Join(string dir, string name) => dir.Length == 0 ? name : dir + "/" + name;

    // ---- Aplicación con diario ----

    private static string JournalPath(string root) => Path.Combine(root, WorkDir, "journal.json");

    private static string StageDir(string root) => Path.Combine(root, WorkDir, "stage");

    /// <summary>Aplica un plan: escribe el diario, mueve cada fichero a la zona de paso y de ahí a su destino.</summary>
    public static OrganizeResult Apply(string libraryRoot, OrganizationPlan plan) => Apply(libraryRoot, plan, false);

    /// <param name="stopAfterStaging">Solo para pruebas: simula una interrupción tras la primera fase.</param>
    internal static OrganizeResult Apply(string libraryRoot, OrganizationPlan plan, bool stopAfterStaging)
    {
        if (plan.IsEmpty) return OrganizeResult.None;

        var root = Path.GetFullPath(libraryRoot);
        var entries = plan.Moves
            .Select((m, i) => new JournalEntry(m.FileId, m.IsCompanion, m.FromRel, m.ToRel, $"{WorkDir}/stage/{i:D6}"))
            .ToList();

        Directory.CreateDirectory(Path.Combine(root, WorkDir));
        var journal = JournalPath(root);
        var tmp = journal + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(entries, Json));
        File.Move(tmp, journal, overwrite: true);

        return Run(root, entries, stopAfterStaging);
    }

    /// <summary>Termina lo que quedó a medias si el diario existe (tras un corte). Si no hay diario, no hace nada.</summary>
    public static OrganizeResult Recover(string libraryRoot)
    {
        var root = Path.GetFullPath(libraryRoot);
        var journal = JournalPath(root);
        if (!File.Exists(journal)) return OrganizeResult.None;

        List<JournalEntry>? entries;
        try { entries = JsonSerializer.Deserialize<List<JournalEntry>>(File.ReadAllText(journal)); }
        catch (JsonException) { entries = null; }
        if (entries is null)
            return new OrganizeResult([], [$"El diario de organización está dañado: {journal}"]);

        return Run(root, entries, false);
    }

    private static OrganizeResult Run(string root, List<JournalEntry> entries, bool stopAfterStaging)
    {
        var problems = new List<string>();
        string Full(string rel) => Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));

        // Fase 1: todo a la zona de paso (así no importa el orden: nada pisa nada, ni siquiera en cambios de mayúsculas).
        foreach (var e in entries)
        {
            var src = Full(e.From);
            var stage = Full(e.Stage);
            if (!File.Exists(src) || File.Exists(stage)) continue;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(stage)!);
                File.Move(src, stage);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problems.Add($"No se pudo mover {e.From}: {ex.Message}");
            }
        }

        if (stopAfterStaging) return new OrganizeResult([], problems);

        // Fase 2: de la zona de paso a su destino.
        var moved = new List<PlannedMove>();
        foreach (var e in entries)
        {
            var stage = Full(e.Stage);
            var target = Full(e.To);
            try
            {
                if (File.Exists(stage))
                {
                    if (File.Exists(target))
                    {
                        problems.Add($"El destino ya existe, {e.From} queda en la zona de paso: {e.To}");
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Move(stage, target);
                    moved.Add(new PlannedMove(e.FileId, e.From, e.To, e.IsCompanion));
                }
                else if (File.Exists(target) && !File.Exists(Full(e.From)))
                {
                    moved.Add(new PlannedMove(e.FileId, e.From, e.To, e.IsCompanion));   // ya estaba hecho
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problems.Add($"No se pudo mover {e.From} a {e.To}: {ex.Message}");
            }
        }

        if (problems.Count == 0)
        {
            DeleteIfExists(JournalPath(root));
            Cleanup(root, entries);
        }
        return new OrganizeResult(moved, problems);
    }

    private static void DeleteIfExists(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>Quita la zona de paso y las carpetas de origen que quedaron vacías (sin salir de la biblioteca).</summary>
    private static void Cleanup(string root, List<JournalEntry> entries)
    {
        TryDeleteEmpty(StageDir(root));
        TryDeleteEmpty(Path.Combine(root, WorkDir));
        foreach (var e in entries)
        {
            for (var dir = Dir(e.From); dir.Length > 0; dir = Dir(dir))
            {
                var full = Path.Combine(root, dir.Replace('/', Path.DirectorySeparatorChar));
                if (!TryDeleteEmpty(full)) break;
            }
        }
    }

    private static bool TryDeleteEmpty(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return true;
            if (Directory.EnumerateFileSystemEntries(dir).Any()) return false;
            Directory.Delete(dir);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
