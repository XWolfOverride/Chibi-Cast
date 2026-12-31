namespace ChibiCast.Server;

public sealed record LibraryDto(string Id, string Name, string Kind, bool Everyone = true, string? OwnerId = null,
    string? Owner = null, bool Mine = false, bool CanManage = false, bool CanShare = false,
    IReadOnlyList<UserDto>? SharedWith = null);

public sealed record LibraryAccessBody(string? Owner, bool Everyone, IReadOnlyList<string>? Users);

/// <summary>
/// El catálogo tal como lo ve quien hace la petición: solo las bibliotecas que puede ver (el administrador, todas).
/// Todo lo que lee contenido usa esto y no el motor, de modo que lo ajeno no existe para el usuario: ni en listas, ni
/// en búsquedas, ni por identificador, ni para reproducir.
/// </summary>
public sealed class UserCatalog(CatalogEngine engine, LibraryAccess access, AccessGate gate, IHttpContextAccessor http)
{
    private Snapshot? snapshot;

    public string UserId => gate.UserId(http.HttpContext!.Request) ?? "local";
    public bool IsAdmin => gate.IsAdmin(http.HttpContext!.Request);

    public Snapshot Current => snapshot ??= Resolve();

    private Snapshot Resolve()
    {
        if (IsAdmin) return engine.Current;
        var user = UserId;
        var allowed = engine.Current.Libraries.Where(l => access.Allowed(l.GroupId, user, false)).Select(l => l.Id).ToHashSet();
        return engine.View(allowed);
    }

    /// <summary>
    /// Solo lo de una biblioteca (por su identificador de grupo) si se pide una; si no, todo lo visible. Una biblioteca que
    /// no existe o que no se puede ver da un catálogo vacío.
    /// </summary>
    public Snapshot Scope(string? library)
    {
        if (string.IsNullOrWhiteSpace(library)) return Current;
        var ids = Current.Libraries.Where(l => l.GroupId == library).Select(l => l.Id).ToHashSet();
        return engine.View(ids);
    }
}

/// <summary>Quién ve cada biblioteca: el administrador la reparte y el dueño la comparte con otros usuarios.</summary>
public static class LibraryApi
{
    public static void MapLibraries(this RouteGroupBuilder api)
    {
        api.MapGet("/libraries", (UserCatalog catalog, LibraryAccess access, UserStore users) =>
        {
            var me = catalog.UserId;
            // Una por entrada de la configuración (con todas sus carpetas), en el orden en que se dieron de alta.
            return catalog.Current.Libraries.DistinctBy(l => l.GroupId).Select(l =>
            {
                var e = access.Get(l.GroupId);
                var owner = e?.OwnerId;
                var canShare = catalog.IsAdmin || (owner is not null && owner == me);
                return new LibraryDto(l.GroupId, l.Name, l.Kind.ToString(), e is null || e.Everyone, owner,
                    owner is null ? null : users.NameOf(owner), owner == me, catalog.IsAdmin, canShare,
                    canShare && e is not null ? e.Users.Select(u => new UserDto(u, users.NameOf(u))).ToList() : null);
            }).ToList();
        });

        // Solo el administrador decide quién es el dueño y si la biblioteca está abierta a todos.
        api.MapPut("/libraries/{id}/access", (UserCatalog catalog, LibraryAccess access, UserStore users, LibraryAccessBody body, string id) =>
        {
            if (!catalog.IsAdmin) return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (!catalog.Current.Libraries.Any(l => l.GroupId == id)) return Results.NotFound();
            if (body.Owner is not null && !users.Knows(body.Owner)) return Results.BadRequest();
            access.Set(id, body.Owner, body.Everyone, (body.Users ?? []).Where(users.Knows).Take(UserApi.MaxShares));
            return Results.NoContent();
        });

        // El dueño (o el administrador) comparte la biblioteca con usuarios ya conocidos.
        api.MapPut("/libraries/{id}/share", (UserCatalog catalog, LibraryAccess access, UserStore users, ShareBody body, string id) =>
        {
            if (!catalog.Current.Libraries.Any(l => l.GroupId == id)) return Results.NotFound();
            if (!catalog.IsAdmin && !access.IsOwner(id, catalog.UserId)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var wanted = (body.Users ?? []).Where(users.Knows).Take(UserApi.MaxShares).ToList();
            // Sin ficha todavía: pasa a ser del administrador que la comparte, abierta solo a esos usuarios.
            if (access.Get(id) is null) access.Set(id, catalog.UserId, false, wanted);
            else access.SetShared(id, wanted);
            return Results.NoContent();
        });
    }
}
