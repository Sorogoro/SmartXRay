using System.Security.Claims;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Caching.Memory;

namespace SmartXRay;

public sealed record Resolved(Video File, Media Media, string? Language, bool Ambiguous = false);
public sealed class Catalog(ILibraryManager library, ISessionManager sessions, IUserManager users, Store store, Tmdb tmdb) : IDisposable
{
    private readonly MemoryCache _seen = new(new MemoryCacheOptions { SizeLimit = 256 });
    private readonly object _refresh = new();
    public string[] Active() => sessions.Sessions.Where(x => x.NowPlayingItem != null && !x.PlayState.IsPaused)
        .Select(x => (Guid.TryParse(x.PlayState.MediaSourceId, out var v) ? v : x.NowPlayingItem.Id).ToString("N")).ToArray();

    public static string[] Identities(Video item)
    {
        var prefix = item is Episode ? "episode" : "movie";
        var identifiers = new List<string>();
        foreach (var provider in new[] { "Tmdb", "Imdb", "Tvdb" })
        {
            if (!item.ProviderIds.TryGetValue(provider, out var value) || string.IsNullOrEmpty(value) || value.Length > 20) continue;
            var digits = provider == "Imdb" ? (value.StartsWith("tt", StringComparison.Ordinal) ? value[2..] : "") : value;
            if (digits.Length > 0 && digits.All(char.IsAsciiDigit) && digits.Any(ch => ch != '0'))
                identifiers.Add($"{prefix}:{provider.ToLowerInvariant()}:{value}");
        }
        return identifiers.ToArray();
    }

    // Authorization is intentionally repeated before any request can hit a shared cache.
    internal bool CanPlay(Guid uid, Guid fileId) =>
        users.GetUserById(uid) is { } user && library.GetItemById<Video>(fileId,user) is { } file &&
        (file.OwnerId == Guid.Empty || library.GetItemById<Video>(file.OwnerId,user) != null);

    public Resolved? ForUser(ClaimsPrincipal caller, Guid id, bool playback)
    {
        if (!Guid.TryParse(caller.FindFirst("Jellyfin-UserId")?.Value, out var uid) || uid == Guid.Empty ||
            users.GetUserById(uid) is not { } user) return null;
        var file = library.GetItemById<Video>(id, user);
        if (file == null) return null;
        string? lang = null;
        var knownVersion = false;
        var device = caller.FindFirst("Jellyfin-DeviceId")?.Value;
        if (playback && !string.IsNullOrWhiteSpace(device))
        {
            var state = sessions.Sessions.FirstOrDefault(x => x.UserId == uid && x.DeviceId == device
                && x.NowPlayingItem?.Id == id)?.PlayState;
            knownVersion = Guid.TryParse(state?.MediaSourceId, out var version);
            if (knownVersion && version != id)
            {
                if (file.GetAlternateVersion(version) == null || library.GetItemById<Video>(version,user) is not { } alt) return null;
                file = alt;
            }
            if (state?.AudioStreamIndex is int index)
                lang = file.GetMediaStreams().FirstOrDefault(s => s.Type == MediaStreamType.Audio && s.Index == index)?.Language;
        }
        var owner = file.OwnerId == Guid.Empty ? file : library.GetItemById<Video>(file.OwnerId, user);
        if (owner == null || owner is Episode e && e.SeriesId != Guid.Empty && library.GetItemById<Series>(e.SeriesId,user) == null)
            return null;
        var resolved = Resolve(file, owner, lang, false, true);
        if (resolved != null && playback && !knownVersion && file.PrimaryVersionId == null &&
            library.GetItemIdsWithAlternateVersions([id]).Contains(id)) return resolved with { Ambiguous=true };
        return resolved;
    }

    public Resolved? Internal(Guid id, bool played)
    {
        var file = library.GetItemById<Video>(id);
        if (file == null) return null;
        var owner = file.OwnerId == Guid.Empty ? file : library.GetItemById<Video>(file.OwnerId);
        return owner == null ? null : Resolve(file, owner, null, played, played);
    }

    private Resolved? Resolve(Video file, Video title, string? lang, bool played, bool enqueue)
    {
        var s = Plugin.Options;
        if (!s.Enabled || !s.Valid() || title is not (Movie or Episode) || file.RunTimeTicks is not > 0 ||
            file.RunTimeTicks > 172800000L * TimeSpan.TicksPerMillisecond) return null;
        var folder = library.GetCollectionFolders(title).FirstOrDefault(f => s.LibraryIds.Length == 0 || s.LibraryIds.Contains(f.Id));
        if (folder == null) return null;
        var tmdbCandidate = s.Tmdb ? TmdbKeys.For(title, id => library.GetItemById<Series>(id)) : null;
        var tmdbActive = s.Tmdb && tmdbCandidate != null && tmdb.Configured;
        var key = (file.Id, file.DateModified, file.Size, file.RunTimeTicks, title.DateLastSaved, folder.Id, s, tmdbCandidate, tmdbActive);
        if (!played && _seen.TryGetValue<Media>(key, out var known) && known != null)
            return new(file,known,lang);
        var fi = !file.IsShortcut && Path.IsPathFullyQualified(file.Path) ? new FileInfo(file.Path) : null;
        long size = fi is { Exists:true } ? fi.Length : file.Size ?? -1;
        var modified = fi is { Exists:true } ? fi.LastWriteTimeUtc : file.DateModified.ToUniversalTime();
        var ids = Identities(title);
        var people = library.GetPeople(title).AsEnumerable();
        if (title is Episode { Series: { } series }) people = people.Concat(library.GetPeople(series));
        var cast = people.Where(p => p.Type is PersonKind.Actor or PersonKind.GuestStar && Importer.Text(p.Name))
            .DistinctBy(p => (p.Name, p.Role)).Take(1000).Select(p => {
                var person = library.GetPersonId(p.Name).ToString("N");
                var roleHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes(p.Role ?? "")))[..12];
                return new Credit($"jf-{person}-{roleHash}",p.Name,p.Role,ImageId:person);
            }).ToArray();
        long duration = file.RunTimeTicks.Value / TimeSpan.TicksPerMillisecond;
        var stamp = $"{size}-{modified.Ticks}-{duration}-{string.Join(',',ids)}";
        var m = new Media(file.Id.ToString("N"),stamp,duration,ids,size,modified,folder.Id.ToString("N"),cast,
            tmdbActive ? tmdbCandidate : null);
        lock (_refresh)
        {
            store.Observe(m, played, enqueue && (s.Sidecars || s.Remote || s.LocalAnalysis || tmdbActive));
            _seen.Set(key,m,new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(2) });
        }
        return new(file,m,lang);
    }

    public void Dispose() => _seen.Dispose();
}
