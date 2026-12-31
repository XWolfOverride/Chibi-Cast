namespace ChibiCast.Server;

public sealed record MeDto(string Id, string Name, bool Admin);
public sealed record UserDto(string Id, string Name);

/// <summary>Pista lista para encolar en el reproductor (con lo necesario para mostrar carátula y valoración).</summary>
public sealed record QueueTrackDto(string Id, string Title, string Artist, string Album, string AlbumId, string ArtistId,
    int? Year, string? Genre, int Number, int Rating);

public sealed record RuleDto(string Field, string Op, string Value);
public sealed record SmartDto(string Match, IReadOnlyList<RuleDto> Rules, string Sort = "artist", int? Limit = null);

public sealed record PlaylistSummaryDto(string Id, string Name, bool Smart, int Tracks, bool Mine, string Owner, int SharedWith);
public sealed record PlaylistDetailDto(string Id, string Name, bool Smart, SmartDto? Rules, bool Mine, string Owner,
    IReadOnlyList<UserDto> SharedWith, IReadOnlyList<QueueTrackDto> Tracks);

public sealed record PlaylistBody(string? Name, SmartDto? Rules, IReadOnlyList<string>? Tracks);
public sealed record TracksBody(IReadOnlyList<string>? Tracks);
public sealed record ShareBody(IReadOnlyList<string>? Users);
public sealed record RatingBody(int Stars);
public sealed record WatchedBody(IReadOnlyList<string>? Ids, bool Watched);

/// <summary>
/// Usuarios, valoraciones y playlists. Todo es por usuario: las valoraciones son de quien las pone y las playlists de
/// quien las crea; una playlist se puede compartir (solo lectura) con otros usuarios ya conocidos.
/// </summary>
public static class UserApi
{
    public const int MaxPlaylists = 500, MaxTracks = 20000, MaxNameLength = 100, MaxShares = 50, MaxWatchedBatch = 5000;

    private sealed record Me(string Id, string Name);

    /// <summary>El usuario de la petición (y lo anota si es nuevo); <c>null</c> si no hay identidad.</summary>
    private static Me? Who(HttpContext ctx)
    {
        var access = ctx.RequestServices.GetRequiredService<AccessGate>();
        if (access.UserId(ctx.Request) is not { Length: > 0 } id) return null;
        var name = access.UserName(ctx.Request);
        ctx.RequestServices.GetRequiredService<UserStore>().Touch(id, name);
        return new Me(id, ctx.RequestServices.GetRequiredService<UserStore>().NameOf(id));
    }

    private static QueueTrackDto? Dto(Snapshot s, UserStore users, string userId, Track t)
    {
        if (s.GetAlbum(t.AlbumId) is not { } album || s.GetArtist(album.ArtistId) is not { } artist) return null;
        return new QueueTrackDto(t.Id, t.Title, string.IsNullOrEmpty(t.Artist) ? artist.Name : t.Artist, album.Title,
            album.Id, artist.Id, t.Year ?? album.Year, t.Genre, t.Number, users.Rating(userId, t.Id));
    }

    private static SmartDto ToDto(SmartRules r) =>
        new(r.Match, r.Rules.Select(x => new RuleDto(x.Field, x.Op, x.Value)).ToList(), r.Sort, r.Limit);

    private static SmartRules ToRules(SmartDto d) =>
        new(d.Match, (d.Rules ?? []).Select(x => new Rule(x.Field ?? "", x.Op ?? "", x.Value ?? "")).ToList(), d.Sort ?? "artist", d.Limit);

    private static List<Track> Resolve(Snapshot s, UserStore users, string viewerId, Playlist p)
    {
        if (p.Smart is { } rules) return SmartPlaylist.Evaluate(s, rules, id => users.Rating(viewerId, id)).ToList();
        // Las pistas que ya no están (fichero ausente) se saltan, pero se conservan en la lista por si vuelven.
        return p.Tracks.Select(s.GetTrack).OfType<Track>().ToList();
    }

    public static void MapUserApi(this RouteGroupBuilder api)
    {
        api.MapGet("/me", (HttpContext ctx, AccessGate access) =>
            Who(ctx) is { } me ? Results.Ok(new MeDto(me.Id, me.Name, access.IsAdmin(ctx.Request))) : Results.Unauthorized());

        api.MapGet("/users", (HttpContext ctx, UserStore users) =>
            Who(ctx) is { } me ? Results.Ok(users.Users().Where(u => u.Id != me.Id).Select(u => new UserDto(u.Id, u.Name)))
                : Results.Unauthorized());

        api.MapPut("/ratings/{trackId}", (HttpContext ctx, UserCatalog catalog, UserStore users, RatingBody body, string trackId) =>
        {
            if (Who(ctx) is not { } me) return Results.Unauthorized();
            if (catalog.Current.GetTrack(trackId) is null) return Results.NotFound();
            if (body.Stars is < 0 or > 5) return Results.BadRequest();
            users.SetRating(me.Id, trackId, body.Stars);
            return Results.NoContent();
        });

        // Marca o desmarca como vistas películas y episodios (a mano o al terminar de verlos). Una película con varias
        // versiones se marca entera. Los identificadores de bibliotecas que el usuario no ve no existen para él (400).
        api.MapPut("/watched", (HttpContext ctx, UserCatalog catalog, UserStore users, MetaView view, WatchedBody body) =>
        {
            if (Who(ctx) is not { } me) return Results.Unauthorized();
            var ids = (body.Ids ?? []).Distinct().ToList();
            if (ids.Count == 0 || ids.Count > MaxWatchedBatch) return Results.BadRequest();
            var s = catalog.Current;
            var groups = view.Groups(s);
            var all = new List<string>();
            foreach (var id in ids)
            {
                if (s.GetMovie(id) is not null) all.AddRange(groups.Members(id));
                else if (s.GetEpisode(id) is not null) all.Add(id);
                else return Results.BadRequest();
            }
            users.SetWatched(me.Id, all, body.Watched);
            return Results.NoContent();
        });

        // Toda la biblioteca de música, para «reproducir todo» (en orden de biblioteca o mezclada).
        api.MapGet("/music/tracks", (HttpContext ctx, UserCatalog catalog, UserStore users, string? order, int? limit, string? library) =>
        {
            if (Who(ctx) is not { } me) return Results.Unauthorized();
            var s = catalog.Scope(library);
            IEnumerable<Track> tracks = order == "random" ? s.Tracks.OrderBy(_ => Random.Shared.Next()) : s.Tracks;
            if (limit is > 0) tracks = tracks.Take(limit.Value);
            return Results.Ok(tracks.Select(t => Dto(s, users, me.Id, t)).OfType<QueueTrackDto>().ToList());
        });

        // ---- Playlists ----

        api.MapGet("/playlists", (HttpContext ctx, UserCatalog catalog, UserStore users) =>
        {
            if (Who(ctx) is not { } me) return Results.Unauthorized();
            var s = catalog.Current;
            PlaylistSummaryDto Sum(Playlist p, bool mine, string owner) =>
                new(p.Id, p.Name, p.IsSmart, Resolve(s, users, me.Id, p).Count, mine, owner, p.SharedWith.Count);
            var mineList = users.Playlists(me.Id).Select(p => Sum(p, true, me.Name));
            var shared = users.SharedWith(me.Id).Select(x => Sum(x.Playlist, false, x.OwnerName));
            return Results.Ok(mineList.Concat(shared).ToList());
        });

        api.MapPost("/playlists", (HttpContext ctx, UserCatalog catalog, UserStore users, PlaylistBody body) =>
        {
            if (Who(ctx) is not { } me) return Results.Unauthorized();
            var name = body.Name?.Trim() ?? "";
            if (name.Length is 0 or > MaxNameLength) return Results.BadRequest();
            if (users.Playlists(me.Id).Count >= MaxPlaylists) return Results.StatusCode(StatusCodes.Status409Conflict);

            SmartRules? rules = null;
            if (body.Rules is { } d)
            {
                rules = ToRules(d);
                if (SmartPlaylist.Validate(rules) is not null) return Results.BadRequest();
            }
            var ids = (body.Tracks ?? []).ToList();
            if (rules is not null && ids.Count > 0) return Results.BadRequest();         // una inteligente no lleva pistas fijas
            if (ids.Count > MaxTracks || ids.Any(i => catalog.Current.GetTrack(i) is null)) return Results.BadRequest();
            var p = users.Create(me.Id, name, rules, ids);
            return Results.Created($"/api/playlists/{p.Id}", new PlaylistSummaryDto(p.Id, p.Name, p.IsSmart, ids.Count, true, me.Name, 0));
        });

        api.MapGet("/playlists/{id}", (HttpContext ctx, UserCatalog catalog, UserStore users, string id) =>
        {
            if (Who(ctx) is not { } me) return Results.Unauthorized();
            if (users.Find(me.Id, id) is not { } found) return Results.NotFound();
            var s = catalog.Current;
            var p = found.Playlist;
            var mine = found.OwnerId == me.Id;
            var tracks = Resolve(s, users, me.Id, p).Select(t => Dto(s, users, me.Id, t)).OfType<QueueTrackDto>().ToList();
            var sharedWith = mine ? p.SharedWith.Select(u => new UserDto(u, users.NameOf(u))).ToList() : [];
            return Results.Ok(new PlaylistDetailDto(p.Id, p.Name, p.IsSmart, p.Smart is null ? null : ToDto(p.Smart), mine,
                found.OwnerName, sharedWith, tracks));
        });

        // Cambia el nombre y, en las inteligentes, las reglas.
        api.MapPut("/playlists/{id}", (HttpContext ctx, UserStore users, PlaylistBody body, string id) =>
        {
            if (Who(ctx) is not { } me) return Results.Unauthorized();
            if (users.Find(me.Id, id) is not { OwnerId: var owner, Playlist: var existing } || owner != me.Id) return Results.NotFound();
            var name = body.Name is null ? existing.Name : body.Name.Trim();
            if (name.Length is 0 or > MaxNameLength) return Results.BadRequest();
            var rules = existing.Smart;
            if (body.Rules is { } d)
            {
                if (!existing.IsSmart) return Results.BadRequest();
                rules = ToRules(d);
                if (SmartPlaylist.Validate(rules) is not null) return Results.BadRequest();
            }
            users.Update(me.Id, id, p => p with { Name = name, Smart = rules });
            return Results.NoContent();
        });

        api.MapPut("/playlists/{id}/tracks", (HttpContext ctx, UserCatalog catalog, UserStore users, TracksBody body, string id) =>
            EditTracks(ctx, catalog, users, id, body, append: false));

        api.MapPost("/playlists/{id}/tracks", (HttpContext ctx, UserCatalog catalog, UserStore users, TracksBody body, string id) =>
            EditTracks(ctx, catalog, users, id, body, append: true));

        api.MapPut("/playlists/{id}/share", (HttpContext ctx, UserStore users, ShareBody body, string id) =>
        {
            if (Who(ctx) is not { } me) return Results.Unauthorized();
            if (users.Find(me.Id, id) is not { OwnerId: var owner } || owner != me.Id) return Results.NotFound();
            var wanted = (body.Users ?? []).Distinct().Where(u => u != me.Id && users.Knows(u)).Take(MaxShares).ToList();
            users.Update(me.Id, id, p => p with { SharedWith = wanted });
            return Results.NoContent();
        });

        // El dueño la borra; con quien se la compartieron, solo deja de verla.
        api.MapDelete("/playlists/{id}", (HttpContext ctx, UserStore users, string id) =>
        {
            if (Who(ctx) is not { } me) return Results.Unauthorized();
            if (users.Find(me.Id, id) is not { } found) return Results.NotFound();
            if (found.OwnerId == me.Id) users.Delete(me.Id, id);
            else users.Update(found.OwnerId, id, p => p with { SharedWith = p.SharedWith.Where(u => u != me.Id).ToList() });
            return Results.NoContent();
        });
    }

    private static IResult EditTracks(HttpContext ctx, UserCatalog catalog, UserStore users, string id, TracksBody body, bool append)
    {
        if (Who(ctx) is not { } me) return Results.Unauthorized();
        if (users.Find(me.Id, id) is not { OwnerId: var owner, Playlist: var existing } || owner != me.Id) return Results.NotFound();
        if (existing.IsSmart) return Results.BadRequest();                              // las inteligentes se calculan
        var ids = (body.Tracks ?? []).ToList();
        if (ids.Any(i => catalog.Current.GetTrack(i) is null)) return Results.BadRequest();
        var result = append ? existing.Tracks.Concat(ids).ToList() : ids;
        if (result.Count > MaxTracks) return Results.BadRequest();
        users.Update(me.Id, id, p => p with { Tracks = result });
        return Results.NoContent();
    }
}
