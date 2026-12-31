namespace ChibiCast;

/// <summary>
/// Cambios del usuario sobre el catálogo, como funciones puras que devuelven datos nuevos. Si el cambio no se puede
/// aplicar (identificador desconocido, tipos distintos) devuelven los mismos datos sin tocar.
/// </summary>
public static class CatalogEdits
{
    /// <summary>Fija (o quita, con <c>null</c>) la variante preferida de una película o episodio.</summary>
    public static CatalogData SetPreferred(CatalogData data, string workId, string? fileId)
    {
        if (fileId is not null && !data.Files.Any(f => f.Id == fileId && f.WorkId == workId)) return data;

        if (data.Movies.Any(m => m.Id == workId))
            return data with { Movies = Replace(data.Movies, m => m.Id == workId, m => m with { PreferredFileId = fileId }) };
        if (data.Episodes.Any(e => e.Id == workId))
            return data with { Episodes = Replace(data.Episodes, e => e.Id == workId, e => e with { PreferredFileId = fileId }) };
        return data;
    }

    /// <summary>Vincula una obra con una fuente externa (<c>tvdb</c>, <c>tmdb</c>...); valor vacío = quitar el vínculo.</summary>
    public static CatalogData SetExternal(CatalogData data, string workId, string source, string value)
    {
        IReadOnlyDictionary<string, string> With(IReadOnlyDictionary<string, string> current)
        {
            var d = new Dictionary<string, string>(current);
            if (value.Length == 0) d.Remove(source); else d[source] = value;
            return d;
        }

        if (data.Movies.Any(m => m.Id == workId))
            return data with { Movies = Replace(data.Movies, m => m.Id == workId, m => m with { External = With(m.External) }) };
        if (data.Episodes.Any(e => e.Id == workId))
            return data with { Episodes = Replace(data.Episodes, e => e.Id == workId, e => e with { External = With(e.External) }) };
        if (data.Shows.Any(s => s.Id == workId))
            return data with { Shows = Replace(data.Shows, s => s.Id == workId, s => s with { External = With(s.External) }) };
        return data;
    }

    /// <summary>
    /// Une dos obras del mismo tipo: los ficheros de <paramref name="absorbedId"/> pasan a <paramref name="keepId"/>
    /// (como variantes) y sus claves de coincidencia quedan como alias, para que los ficheros futuros se unan igual.
    /// </summary>
    public static CatalogData Merge(CatalogData data, string keepId, string absorbedId)
    {
        if (keepId == absorbedId) return data;

        var files = data.Files.Select(f => f.WorkId == absorbedId ? f with { WorkId = keepId } : f).ToList();

        var km = data.Movies.FirstOrDefault(m => m.Id == keepId);
        var am = data.Movies.FirstOrDefault(m => m.Id == absorbedId);
        if (km is not null && am is not null)
        {
            var keys = km.MatchKeys.Concat(am.MatchKeys).Distinct().ToList();
            var movies = data.Movies.Where(m => m.Id != absorbedId)
                .Select(m => m.Id == keepId ? m with { MatchKeys = keys } : m).ToList();
            return data with { Files = files, Movies = movies };
        }

        var ke = data.Episodes.FirstOrDefault(e => e.Id == keepId);
        var ae = data.Episodes.FirstOrDefault(e => e.Id == absorbedId);
        if (ke is not null && ae is not null)
        {
            var keys = ke.MatchKeys.Concat(ae.MatchKeys).Distinct().ToList();
            var episodes = data.Episodes.Where(e => e.Id != absorbedId)
                .Select(e => e.Id == keepId ? e with { MatchKeys = keys } : e).ToList();
            return data with { Files = files, Episodes = episodes };
        }

        return data;
    }


    /// <summary>
    /// Refleja en el catálogo unas etiquetas ya escritas en el fichero: actualiza la pista y, si cambian el autor del álbum
    /// o el título del álbum, la cambia de álbum (creándolo si hace falta). Los campos <c>null</c> no se tocan.
    /// </summary>
    public static CatalogData SetTrackTags(CatalogData data, string trackId, TrackTags tags)
    {
        var track = data.Tracks.FirstOrDefault(t => t.Id == trackId);
        var file = data.Files.FirstOrDefault(f => f.Id == trackId);
        var album = track is null ? null : data.Albums.FirstOrDefault(a => a.Id == track.AlbumId);
        var artist = album is null ? null : data.Artists.FirstOrDefault(a => a.Id == album.ArtistId);
        if (track is null || file is null || album is null || artist is null) return data;

        var artistName = tags.AlbumArtist ?? tags.Artist ?? artist.Name;
        var albumTitle = tags.Album ?? album.Title;
        var artistId = Ids.Derive("artist", file.LibraryId, TextFold.Fold(artistName));
        var albumId = Ids.Derive("album", file.LibraryId, TextFold.Fold(artistName) + "\0" + TextFold.Fold(albumTitle));

        var artists = data.Artists.ToList();
        if (artists.All(a => a.Id != artistId)) artists.Add(new Artist(artistId, file.LibraryId, artistName));
        var albums = data.Albums.ToList();
        if (albums.All(a => a.Id != albumId)) albums.Add(new Album(albumId, artistId, albumTitle, tags.Year ?? album.Year));

        var changed = track with
        {
            AlbumId = albumId,
            Title = tags.Title ?? track.Title,
            Artist = tags.Artist ?? track.Artist,
            Genre = tags.Genre ?? track.Genre,
            Year = tags.Year ?? track.Year,
            Disc = tags.Disc ?? track.Disc,
            Number = tags.Number ?? track.Number,
        };
        return data with
        {
            Artists = artists, Albums = albums,
            Tracks = data.Tracks.Select(t => t.Id == trackId ? changed : t).ToList(),
        };
    }
    private static List<T> Replace<T>(IEnumerable<T> items, Func<T, bool> match, Func<T, T> change) =>
        items.Select(x => match(x) ? change(x) : x).ToList();
}
