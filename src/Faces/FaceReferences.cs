using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace SmartXRay.Faces;

/// <summary>
/// Jellyfin library seam used to map a person to a TMDB id and to obtain its primary image.
/// Production uses the real library manager; tests can replace the seam.
/// </summary>
public interface IJellyfinFaceImageSource
{
    bool Exists(Guid personId);
    int? TmdbId(Guid personId);
    Task<byte[]?> ReadPrimaryAsync(Guid personId, CancellationToken ct);
}

/// <summary>
/// Production seam: reads the primary image of a Jellyfin person and localises remote image
/// URLs through <see cref="ILibraryManager.ConvertImageToLocal"/> before returning the bytes.
/// </summary>
public sealed class JellyfinFaceImageSource(ILibraryManager library) : IJellyfinFaceImageSource
{
    public bool Exists(Guid personId) => library.GetItemById<Person>(personId) != null;

    public int? TmdbId(Guid personId)
    {
        var person = library.GetItemById<Person>(personId);
        if (person?.ProviderIds is not { } ids) return null;
        foreach (var pair in ids)
            if (string.Equals(pair.Key, "Tmdb", StringComparison.OrdinalIgnoreCase))
                return FaceReferences.TryParseTmdbId(pair.Value, out var id) ? id : null;
        return null;
    }

    public async Task<byte[]?> ReadPrimaryAsync(Guid personId, CancellationToken ct)
    {
        var person = library.GetItemById<Person>(personId);
        if (person == null) return null;
        var image = person.GetImageInfo(ImageType.Primary, 0);
        if (image == null || string.IsNullOrWhiteSpace(image.Path)) return null;
        var path = image.Path;
        if (!IsLocalPath(path))
        {
            // Jellyfin stores many person images as remote links only. This downloads the
            // original into the library and updates the person, then returns the local image.
            ct.ThrowIfCancellationRequested();
            var local = await library.ConvertImageToLocal(person, image, 0)
                .WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(false);
            path = local?.Path ?? person.GetImageInfo(ImageType.Primary, 0)?.Path ?? "";
        }
        return ReadLocalImage(path);
    }

    private static bool IsLocalPath(string path) => !string.IsNullOrEmpty(path) && Path.IsPathFullyQualified(path) &&
        !path.StartsWith(@"\\", StringComparison.Ordinal) && !path.StartsWith("//", StringComparison.Ordinal);

    private static byte[]? ReadLocalImage(string path)
    {
        if (!IsLocalPath(path)) return null;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.LinkTarget != null || info.Length is < 4 or > FaceReferenceSources.MaxReferenceBytes) return null;
            var bytes = File.ReadAllBytes(info.FullName);
            return bytes.Length is >= 4 and <= FaceReferenceSources.MaxReferenceBytes &&
                TmdbJson.ImageContentType(bytes) != null ? bytes : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }
}

public enum FaceUploadStatus { Saved, Invalid, RightsRequired, TooLarge, TooMany, NotFound }

public sealed record FaceUploadResult(FaceUploadStatus Status, FaceRefInfo? Reference = null);

/// <summary>
/// Summary of one explicit TMDB reference fetch. RetryAfter is an absolute UTC epoch second
/// (0 when no cooldown exists) and never contains any key, image or file path.
/// </summary>
public sealed record FaceFetchResult(int Saved, int Skipped, int Contacted, int Waiting, long RetryAfter);

/// <summary>
/// Resolves the reference images of a title, manages operator uploads and explicitly fetches
/// TMDB face references. It never touches TMDB HTTP for candidates or analysis; only
/// <see cref="FetchTmdbAsync"/> may download TMDB images and only when every gate is open.
/// </summary>
public sealed class FaceReferences
{
    private const int TmdbFetchPeoplePerCall = 16;
    private const long TmdbFetchRetryEmptySeconds = 24L * 60 * 60;
    private const long TmdbFetchRetryTransientSeconds = 60L * 60;
    private static readonly TimeSpan TmdbFetchCallBudget = TimeSpan.FromSeconds(60);

    private static readonly Regex ManagedFileName = new(@"^[0-9a-f]{32}\.(?:jpg|png|webp)$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private readonly Store _store;
    private readonly Tmdb _tmdb;
    private readonly ILogger<FaceReferences> _log;
    private readonly IJellyfinFaceImageSource _jellyfin;
    private readonly string _referencesDir;
    private readonly string _legacyDir;
    private readonly Func<string, string?> _env;
    private readonly Func<long> _now;
    private long _lastMaintenance;

    public FaceReferences(Store store, ILibraryManager library, IApplicationPaths paths, Tmdb tmdb, ILogger<FaceReferences> log)
        : this(store, paths.DataPath, new JellyfinFaceImageSource(library), tmdb, log) { }

    /// <summary>String-path constructor for tests with injectable environment and clock.</summary>
    public FaceReferences(Store store, string dataPath, IJellyfinFaceImageSource jellyfin, Tmdb tmdb, ILogger<FaceReferences> log,
        Func<string, string?>? env = null, Func<long>? now = null)
    {
        _store = store;
        _tmdb = tmdb;
        _log = log;
        _jellyfin = jellyfin;
        var root = Path.GetFullPath(Path.Combine(dataPath, "smart-xray"));
        _referencesDir = Path.Combine(root, "references");
        _legacyDir = Path.Combine(root, "portraits");
        _env = env ?? Environment.GetEnvironmentVariable;
        _now = now ?? (() => Store.Now);
    }

    /// <summary>Jellyfin/legacy portraits are enabled in the saved settings.</summary>
    public bool JellyfinEnabled => Plugin.Options.FaceJellyfinReferences;

    /// <summary>TMDB reference images are enabled in the saved settings.</summary>
    public bool TmdbEnabled => Plugin.Options.FaceTmdbReferences;

    /// <summary>A supported TMDB key exists, regardless of its current acceptance.</summary>
    public bool TmdbConfigured => _tmdb.Configured;

    /// <summary>Settings, environment attestation and a TMDB key are all present.</summary>
    public bool TmdbPermitted => TmdbPermittedFor(Plugin.Options);

    /// <summary>Complete gate for a specific settings snapshot: setting AND environment AND key.</summary>
    public bool TmdbPermittedFor(Settings settings) =>
        settings.FaceTmdbReferences && FaceReferenceSources.TmdbPermitted(_env) && _tmdb.Configured;

    /// <summary>The eight operator/TMDB references of an identity are administrative data and deletable.</summary>
    public bool IsManagedSource(string source) =>
        source is FaceReferenceSources.Operator or FaceReferenceSources.Tmdb;

    internal static bool TryParseTmdbId(string? value, out int id)
    {
        id = 0;
        if (string.IsNullOrWhiteSpace(value)) return false;
        var text = value.Trim();
        return text.Length is > 0 and <= 10 && text.All(char.IsAsciiDigit) &&
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0;
    }

    private static string NameHash(string name)
    {
        var normalized = TmdbJson.NormalizeName(name);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..32].ToLowerInvariant();
    }

    private static int SourcePriority(string source) => source switch
    {
        FaceReferenceSources.Operator => 0,
        FaceReferenceSources.Tmdb => 1,
        FaceReferenceSources.Jellyfin => 2,
        FaceReferenceSources.JellyfinCache => 3,
        _ => 4
    };

    private static bool SourceUsable(string source, bool jellyfinEnabled, bool tmdbActive) => source switch
    {
        FaceReferenceSources.Operator => true,
        FaceReferenceSources.Tmdb => tmdbActive,
        FaceReferenceSources.Jellyfin or FaceReferenceSources.JellyfinCache => jellyfinEnabled,
        _ => false
    };

    private static string[] SourceLabels(IEnumerable<FaceReferenceRow> rows) =>
        rows.Select(r => r.Source).Distinct().OrderBy(SourcePriority).ToArray();

    private static string[] GapsFor(bool inJellyfin, bool inTmdb, bool jellyfinEnabled, bool tmdbEnabled,
        bool tmdbPermission, bool tmdbConfigured, bool tmdbActive, FaceFetchState? fetch, int tmdbReferences)
    {
        // Gaps are returned only when no usable reference exists. Only sources that could
        // actually supply this actor are explained: Jellyfin gaps for local actors, TMDB gaps
        // for actors with a TMDB id. A TMDB-only extra never reports a Jellyfin gap.
        var gaps = new List<string> { FaceReferenceSources.Gaps.NoReferences };
        if (inJellyfin)
            gaps.Add(jellyfinEnabled ? FaceReferenceSources.Gaps.JellyfinImageMissing : FaceReferenceSources.Gaps.JellyfinDisabled);
        if (inTmdb)
        {
            if (!tmdbEnabled) gaps.Add(FaceReferenceSources.Gaps.TmdbDisabled);
            else if (!tmdbPermission) gaps.Add(FaceReferenceSources.Gaps.TmdbPermission);
            else if (!tmdbConfigured) gaps.Add(FaceReferenceSources.Gaps.TmdbKeyMissing);
            else if (!tmdbActive) gaps.Add(FaceReferenceSources.Gaps.TmdbDisabled);
            else if (tmdbReferences > 0) gaps.Add(FaceReferenceSources.Gaps.TmdbFetchPending);
            else if (fetch == null) gaps.Add(FaceReferenceSources.Gaps.TmdbNotFetched);
            else if (fetch.Profiles == 0) gaps.Add(FaceReferenceSources.Gaps.TmdbImageMissing);
            else gaps.Add(FaceReferenceSources.Gaps.TmdbFetchPending);
        }
        return gaps.ToArray();
    }

    private static FaceRefInfo RefInfo(FaceReferenceRow row) => new(
        row.Source is FaceReferenceSources.Operator or FaceReferenceSources.Tmdb ? row.Id : null,
        row.Source, row.Rights, row.Bytes, row.Expires, row.Note);

    private sealed class ActorState
    {
        public string Identity = "", Name = "", Key = "";
        public string? Role, JellyfinId;
        public int? TmdbId;
        public bool InJellyfin, InTmdb;
        public List<FaceReferenceRow> Refs = [];
        public List<Portrait> Portraits = [];
        public string[] Gaps = [];
    }

    private int? SafeTmdbId(Guid personId)
    {
        try
        {
            var id = _jellyfin.TmdbId(personId);
            return id is int value && value > 0 ? value : null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _log.LogWarning("Smart X-Ray Jellyfin person lookup failed ({Type})", ex.GetType().Name);
            return null;
        }
    }

    private async Task<List<ActorState>> ResolveAsync(Media media, Settings settings, CancellationToken ct)
    {
        var now = _now();
        bool outOfDate = CleanupExpired(now);
        bool jellyfinEnabled = settings.FaceJellyfinReferences;
        bool tmdbEnabled = settings.FaceTmdbReferences;
        bool tmdbPermission = FaceReferenceSources.TmdbPermitted(_env);
        bool tmdbConfigured = _tmdb.Configured;
        bool tmdbActive = tmdbEnabled && tmdbPermission && tmdbConfigured;

        var actors = new List<ActorState>();
        var byIdentity = new Dictionary<string, ActorState>(StringComparer.Ordinal);
        var tmdbByPerson = new Dictionary<Guid, int?>();
        foreach (var credit in media.Cast)
        {
            ct.ThrowIfCancellationRequested();
            Guid? personId = Guid.TryParse(credit.ImageId, out var parsed) && parsed != Guid.Empty ? parsed : null;
            int? tmdbId = null;
            if (personId is Guid pid)
            {
                if (!tmdbByPerson.TryGetValue(pid, out tmdbId))
                {
                    tmdbId = SafeTmdbId(pid);
                    tmdbByPerson[pid] = tmdbId;
                }
            }
            var identity = tmdbId is int tmdb
                ? "tmdb:" + tmdb.ToString(CultureInfo.InvariantCulture)
                : personId is Guid person
                    ? "jf:" + person.ToString("N")
                    : "name:" + NameHash(credit.Name);
            if (byIdentity.TryGetValue(identity, out var known))
            {
                // The first credit is canonical. Further credits of the same actor (for example
                // a second role) stay in media.Cast for display but never become extra candidates.
                known.JellyfinId ??= personId?.ToString("N");
                known.TmdbId ??= tmdbId;
                known.InTmdb |= tmdbId != null;
                continue;
            }
            var actor = new ActorState
            {
                Identity = identity,
                Name = credit.Name,
                Role = credit.Role,
                Key = credit.Key,
                JellyfinId = personId?.ToString("N"),
                TmdbId = tmdbId,
                InJellyfin = true,
                InTmdb = tmdbId != null
            };
            byIdentity[identity] = actor;
            actors.Add(actor);
        }

        // TMDB extras are read from the already cached display credits only, and only while the
        // complete TMDB gate is open (setting, environment permission and key). Without that
        // permission TMDB extras remain display-only: no tm- candidate and no TMDB metadata in
        // the face path. Local Jellyfin actors with a TMDB id stay ordinary local candidates.
        var localNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var credit in media.Cast) localNames.Add(TmdbJson.NormalizeName(credit.Name));
        var localTmdb = new HashSet<int>();
        foreach (var actor in actors) if (actor.TmdbId is int id) localTmdb.Add(id);
        if (tmdbActive && settings.Tmdb && _store.TmdbCredits(media.TmdbKey, now) is { Length: > 0 } display)
        {
            var pairs = new HashSet<(string Name, string? Role)>();
            foreach (var extra in display)
            {
                if (extra.PersonId <= 0) continue;
                var normalized = TmdbJson.NormalizeName(extra.Name);
                if (normalized.Length == 0 || localNames.Contains(normalized) || localTmdb.Contains(extra.PersonId)) continue;
                var role = string.IsNullOrWhiteSpace(extra.Role) ? null : extra.Role.Trim();
                if (role != null && !Importer.Text(role, 300)) continue;
                // Mirror the display merge: one extra per person and per normalised name/role.
                if (!pairs.Add((normalized, role))) continue;
                var identity = "tmdb:" + extra.PersonId.ToString(CultureInfo.InvariantCulture);
                if (byIdentity.ContainsKey(identity)) continue;
                var key = TmdbJson.ExtraKey(extra.PersonId, role);
                if (!Importer.KeyPattern().IsMatch(key)) continue;
                var actor = new ActorState
                {
                    Identity = identity, Name = extra.Name, Role = role, Key = key,
                    TmdbId = extra.PersonId, InJellyfin = false, InTmdb = true
                };
                byIdentity[identity] = actor;
                actors.Add(actor);
            }
        }
        if (actors.Count > FaceReferenceSources.MaxActors)
            actors.RemoveRange(FaceReferenceSources.MaxActors, actors.Count - FaceReferenceSources.MaxActors);

        bool referencesChanged = outOfDate;
        foreach (var actor in actors)
        {
            ct.ThrowIfCancellationRequested();
            var rows = LoadRows(actor.Identity, now, out var dropped);
            if (dropped) referencesChanged = true;
            int before = rows.Count;
            if (jellyfinEnabled && Guid.TryParse(actor.JellyfinId, out var personId) && personId != Guid.Empty)
            {
                if (rows.Count < FaceReferenceSources.MaxReferencesPerActor &&
                    !rows.Any(r => r.Source == FaceReferenceSources.JellyfinCache))
                    ImportLegacy(actor, personId, rows, now);
                if (rows.Count < FaceReferenceSources.MaxReferencesPerActor &&
                    !rows.Any(r => r.Source == FaceReferenceSources.Jellyfin))
                    rows = await LocalizeAsync(actor, personId, rows, now, ct).ConfigureAwait(false);
            }
            if (rows.Count > before) referencesChanged = true;
            var usable = rows.Where(r => SourceUsable(r.Source, jellyfinEnabled, tmdbActive))
                .OrderBy(r => SourcePriority(r.Source)).ThenBy(r => r.Id).ToList();
            actor.Refs = usable;
            var fetch = actor.TmdbId is int ? _store.FaceFetch(actor.Identity) : null;
            var tmdbReferences = actor.TmdbId is int
                ? _store.FaceReferenceSourceCount(actor.Identity, FaceReferenceSources.Tmdb, now) : 0;
            actor.Gaps = usable.Count > 0 ? [] : GapsFor(actor.InJellyfin, actor.InTmdb, jellyfinEnabled, tmdbEnabled,
                tmdbPermission, tmdbConfigured, tmdbActive, fetch, tmdbReferences);
        }
        // A newly imported Jellyfin/legacy portrait, an expired reference or a broken row changes
        // the usable references. Only completed windows are stale now; pending/running windows
        // are kept and will use the new reference. Invalidate only when the set really changed,
        // so repeated reads do not loop.
        if (referencesChanged) _store.DiscardCompletedFaces();
        return actors;
    }

    private void Distribute(List<ActorState> actors)
    {
        int total = 0;
        for (int round = 0; round < FaceReferenceSources.MaxReferencesPerActor && total < FaceReferenceSources.MaxPortraits; round++)
        {
            foreach (var actor in actors)
            {
                if (total >= FaceReferenceSources.MaxPortraits) break;
                if (round >= actor.Refs.Count) continue;
                var path = ManagedPath(actor.Refs[round]);
                if (!File.Exists(path)) continue;
                actor.Portraits.Add(new Portrait(actor.Key, path));
                total++;
            }
        }
    }

    /// <summary>
    /// Resolves candidates for one title: local cast grouped per actor (first credit is
    /// canonical), TMDB extras from the cached display credits, stored operator/TMDB/Jellyfin
    /// references, and at most 64 actors with up to 64 images distributed round-robin.
    /// </summary>
    public async Task<FaceCandidate[]> CandidatesAsync(Media media, Settings settings, CancellationToken ct = default)
    {
        var actors = await ResolveAsync(media, settings, ct).ConfigureAwait(false);
        Distribute(actors);
        return actors.Select(a => new FaceCandidate(a.Identity, a.Name, a.Role, a.Key, a.JellyfinId, a.TmdbId,
            a.InJellyfin, a.InTmdb, SourceLabels(a.Refs), a.Portraits.ToArray(), a.Gaps)).ToArray();
    }

    /// <summary>Reference state for the admin dashboard. Contains metadata only, no paths or bytes.</summary>
    public async Task<FaceReferenceView> DescribeAsync(Media media, Settings settings, CancellationToken ct = default)
    {
        var actors = await ResolveAsync(media, settings, ct).ConfigureAwait(false);
        return new FaceReferenceView(media.Id, settings.FaceJellyfinReferences, settings.FaceTmdbReferences,
            FaceReferenceSources.TmdbPermitted(_env), _tmdb.Configured, FaceReferenceSources.MaxReferencesPerActor,
            actors.Select(a => new FaceActorInfo(a.Identity, a.Name, a.Role, a.Key, a.JellyfinId, a.TmdbId,
                a.InJellyfin, a.InTmdb, SourceLabels(a.Refs), a.Refs.Select(RefInfo).ToArray(), a.Gaps)).ToArray(),
            _store.FaceWindowSummary(media.Id));
    }

    /// <summary>
    /// Explicit TMDB fetch for missing or incomplete references. Returns (0, 0) without any HTTP
    /// unless settings, environment attestation and a key are all present. At most 16 eligible
    /// candidates with a TMDB id are contacted per call. A persistent per-identity attempt state
    /// rotates failed/empty candidates out of the next 16 so later candidates are reached, and
    /// lets a partially downloaded gallery be topped up after its short retry window.
    /// </summary>
    public async Task<(int Saved, int Skipped)> FetchTmdbAsync(Media media, Settings settings, CancellationToken ct = default)
    {
        var result = await FetchTmdbDetailedAsync(media, settings, ct).ConfigureAwait(false);
        return (result.Saved, result.Skipped);
    }

    /// <summary>
    /// Same as <see cref="FetchTmdbAsync"/> but returns the full operator-facing summary.
    /// The call has an overall 60 s budget in addition to the per-person and per-image limits.
    /// </summary>
    public async Task<FaceFetchResult> FetchTmdbDetailedAsync(Media media, Settings settings, CancellationToken ct = default)
    {
        if (!TmdbPermittedFor(settings)) return new(0, 0, 0, 0, 0);
        var now = _now();
        var actors = await ResolveAsync(media, settings, ct).ConfigureAwait(false);
        var eligible = new List<(ActorState Actor, FaceFetchState? State, int Index)>();
        int waiting = 0;
        long nextRetry = 0;
        for (int index = 0; index < actors.Count; index++)
        {
            var actor = actors[index];
            if (actor.TmdbId is not int) continue;
            // A full identity or a complete TMDB gallery is not part of the fetch. Actors with
            // operator/Jellyfin references remain eligible while a TMDB top-up still fits.
            if (_store.FaceReferenceCount(actor.Identity, now) >= FaceReferenceSources.MaxReferencesPerActor) continue;
            int tmdbCount = _store.FaceReferenceSourceCount(actor.Identity, FaceReferenceSources.Tmdb, now);
            if (tmdbCount >= 6) continue;
            var state = _store.FaceFetch(actor.Identity);
            bool needed = true;
            bool ready = true;
            if (state != null)
            {
                if (state.Profiles < 0)
                {
                    ready = now >= state.RetryAfter;
                }
                else if (state.Profiles == 0)
                {
                    // Empty gallery: retry after the cooldown. Keeping needed=true lets the
                    // waiting/next-retry summary explain why this actor is not contacted now.
                    ready = now >= state.RetryAfter;
                }
                else
                {
                    int target = Math.Min(6, state.Profiles);
                    if (tmdbCount < target)
                    {
                        ready = now >= state.RetryAfter;
                    }
                    else
                    {
                        // The advertised gallery is complete for this identity. No automatic
                        // periodic refresh: deleting references or expiry makes it eligible again.
                        needed = false;
                    }
                }
            }
            if (!needed) continue;
            if (!ready)
            {
                waiting++;
                if (state is { RetryAfter: > 0 } && (nextRetry == 0 || state.RetryAfter < nextRetry))
                    nextRetry = state.RetryAfter;
                continue;
            }
            eligible.Add((actor, state, index));
        }
        var ordered = eligible
            .OrderBy(x => x.Actor.Refs.Count == 0 ? 0 : 1)
            .ThenBy(x => x.State == null ? 0 : 1)
            .ThenBy(x => x.Actor.InJellyfin ? 0 : 1)
            .ThenBy(x => x.State?.LastAttempt ?? 0)
            .ThenBy(x => x.Index)
            .ToList();
        var pending = ordered.Take(TmdbFetchPeoplePerCall).ToList();
        int saved = 0, savedActors = 0, contacted = 0;
        using var callBudget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        callBudget.CancelAfter(TmdbFetchCallBudget);
        foreach (var (actor, _, _) in pending)
        {
            if (actor.TmdbId is not int personId) continue;
            ct.ThrowIfCancellationRequested();
            if (callBudget.IsCancellationRequested) break;
            TmdbFaceFetch fetch;
            try
            {
                fetch = await _tmdb.FetchFaceImagesDetailedAsync(personId, callBudget.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (OperationCanceledException)
            {
                // The whole admin call reached its overall budget; leave this candidate for
                // the next click without recording it as a failed personal attempt.
                break;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _log.LogWarning("Smart X-Ray TMDB face image request failed ({Type})", ex.GetType().Name);
                fetch = new([], 0, TmdbFaceFetchOutcome.Failed);
            }
            contacted++;
            int added = 0;
            foreach (var image in fetch.Images)
            {
                if (_store.FaceReferenceCount(actor.Identity, now) >= FaceReferenceSources.MaxReferencesPerActor) break;
                try
                {
                    var add = AddManaged(actor.Identity, actor.Name, FaceReferenceSources.Tmdb, image.Bytes, now,
                        now + Store.FaceReferenceTmdbMaxAgeSeconds, null);
                    if (add.Status == FaceReferenceAdd.Added) added++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
                {
                    _log.LogWarning("Smart X-Ray TMDB reference image could not be stored ({Type})", ex.GetType().Name);
                    break;
                }
            }
            if (added > 0)
            {
                saved += added;
                savedActors++;
            }

            // Persist why this identity is (not) eligible next time. A successful complete
            // gallery needs no retry. Empty galleries wait 24 h, incomplete image downloads retry
            // after an hour, and transport/auth errors keep the existing shared auth backoff.
            // No key, path or image data is stored here.
            int? profiles = null;
            long retry = 0;
            switch (fetch.Outcome)
            {
                case TmdbFaceFetchOutcome.Ok:
                    profiles = fetch.Profiles;
                    int desired = Math.Min(6, fetch.Profiles);
                    if (fetch.Profiles == 0) retry = now + TmdbFetchRetryEmptySeconds;
                    else if (fetch.Images.Length < desired) retry = now + TmdbFetchRetryTransientSeconds;
                    break;
                case TmdbFaceFetchOutcome.NotFound:
                    profiles = 0;
                    retry = now + TmdbFetchRetryEmptySeconds;
                    break;
                case TmdbFaceFetchOutcome.Unauthorized:
                    // The shared __auth__ row already blocks the whole TMDB path for 24 h.
                    // Do not add a second per-person cooldown: a corrected key (different
                    // fingerprint) must make this actor eligible immediately after restart.
                    retry = 0;
                    break;
                case TmdbFaceFetchOutcome.Unavailable:
                    retry = now + (long)Math.Ceiling((fetch.RetryAfter ?? TimeSpan.FromSeconds(60)).TotalSeconds);
                    break;
                case TmdbFaceFetchOutcome.Failed:
                case TmdbFaceFetchOutcome.NoKey:
                    retry = now + TmdbFetchRetryTransientSeconds;
                    break;
            }
            _store.SaveFaceFetch(actor.Identity, now, profiles, added, retry);
            if (retry > now)
            {
                waiting++;
                if (nextRetry == 0 || retry < nextRetry) nextRetry = retry;
            }
            // Stop on transport, rate-limit or credential problems so one bad response does not
            // turn into 16 failed listings. Empty/not-found answers are per-person and rotate.
            if (fetch.Outcome is TmdbFaceFetchOutcome.Unauthorized or TmdbFaceFetchOutcome.Unavailable
                or TmdbFaceFetchOutcome.Failed or TmdbFaceFetchOutcome.NoKey) break;
        }
        // skipped counts currently eligible candidates for which this call stored no new image:
        // beyond the 16-per-call cap, no image available, a full identity or a storage failure.
        // Candidates without a TMDB id or with a complete gallery are not part of the fetch.
        var skipped = ordered.Count - savedActors;
        if (saved > 0) Reset();
        return new(saved, skipped, contacted, waiting, nextRetry);
    }

    /// <summary>
    /// Stores an operator upload. The image must be base64-encoded JPEG/PNG/WebP up to 8 MiB,
    /// the rights confirmation is mandatory, and at most eight references are kept per actor.
    /// </summary>
    public Task<FaceUploadResult> SaveOperatorAsync(string identity, FaceUpload upload, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!Store.TryNormalizeFaceIdentity(identity, out var normalized))
            return Task.FromResult(new FaceUploadResult(FaceUploadStatus.Invalid));
        if (upload == null) return Task.FromResult(new FaceUploadResult(FaceUploadStatus.Invalid));
        if (!upload.RightsConfirmed) return Task.FromResult(new FaceUploadResult(FaceUploadStatus.RightsRequired));
        var name = upload.Name?.Trim() ?? "";
        if (!Importer.Text(name)) return Task.FromResult(new FaceUploadResult(FaceUploadStatus.Invalid));
        var note = string.IsNullOrWhiteSpace(upload.Note) ? null : upload.Note.Trim();
        if (note != null && !Importer.Text(note, 300)) return Task.FromResult(new FaceUploadResult(FaceUploadStatus.Invalid));
        if (normalized.StartsWith("jf:", StringComparison.Ordinal))
        {
            if (!Guid.TryParseExact(normalized[3..], "N", out var personId))
                return Task.FromResult(new FaceUploadResult(FaceUploadStatus.Invalid));
            bool exists;
            try { exists = _jellyfin.Exists(personId); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _log.LogWarning("Smart X-Ray Jellyfin person lookup failed ({Type})", ex.GetType().Name);
                exists = false;
            }
            if (!exists) return Task.FromResult(new FaceUploadResult(FaceUploadStatus.NotFound));
        }
        if (string.IsNullOrEmpty(upload.Image)) return Task.FromResult(new FaceUploadResult(FaceUploadStatus.Invalid));
        // Reject absurd payloads before decoding; Convert.FromBase64String tolerates whitespace.
        var maxEncoded = ((FaceReferenceSources.MaxReferenceBytes + 2L) / 3L) * 4L + 4096L;
        if (upload.Image.Length > maxEncoded) return Task.FromResult(new FaceUploadResult(FaceUploadStatus.TooLarge));
        byte[] bytes;
        try { bytes = Convert.FromBase64String(upload.Image); }
        catch (FormatException) { return Task.FromResult(new FaceUploadResult(FaceUploadStatus.Invalid)); }
        if (bytes.Length > FaceReferenceSources.MaxReferenceBytes)
            return Task.FromResult(new FaceUploadResult(FaceUploadStatus.TooLarge));
        if (bytes.Length < 4 || TmdbJson.ImageContentType(bytes) == null)
            return Task.FromResult(new FaceUploadResult(FaceUploadStatus.Invalid));
        var now = _now();
        if (CleanupExpired(now)) _store.DiscardCompletedFaces();
        if (_store.FaceReferenceCount(normalized, now) >= FaceReferenceSources.MaxReferencesPerActor)
            return Task.FromResult(new FaceUploadResult(FaceUploadStatus.TooMany));
        var add = AddManaged(normalized, name, FaceReferenceSources.Operator, bytes, now, null, note);
        if (add.Status == FaceReferenceAdd.Limit)
            return Task.FromResult(new FaceUploadResult(FaceUploadStatus.TooMany));
        if (add.Row == null)
            return Task.FromResult(new FaceUploadResult(add.Status == FaceReferenceAdd.Invalid
                ? FaceUploadStatus.Invalid : FaceUploadStatus.TooMany));
        if (add.Status == FaceReferenceAdd.Added) Reset();
        return Task.FromResult(new FaceUploadResult(FaceUploadStatus.Saved, RefInfo(add.Row)));
    }

    /// <summary>Deletes an operator or TMDB reference including its managed file. Other sources are read-only.</summary>
    public bool DeleteManaged(string identity, long id)
    {
        if (!Store.TryNormalizeFaceIdentity(identity, out var normalized)) return false;
        var row = _store.FaceReference(normalized, id);
        if (row == null || !IsManagedSource(row.Source)) return false;
        var removed = _store.RemoveFaceReference(normalized, id);
        if (removed == null) return false;
        TryDeleteManagedFile(removed.FileName);
        if (removed.Source == FaceReferenceSources.Tmdb) _store.ClearFaceFetch(normalized);
        Reset();
        return true;
    }

    /// <summary>
    /// Admin reset: discards all face windows (pending and completed) and invalidates cached
    /// views, so a running window cannot complete with references that were just revoked.
    /// </summary>
    public void Reset() => _store.ResetFaceResults();

    /// <summary>
    /// Removes every TMDB reference (rows and managed files) and resets all face results.
    /// Intended for a revoked TMDB written permission; operator and Jellyfin references stay.
    /// </summary>
    public int DeleteAllTmdbReferences()
    {
        var rows = _store.RemoveFaceReferencesBySource(FaceReferenceSources.Tmdb);
        foreach (var row in rows) TryDeleteManagedFile(row.FileName);
        _store.ClearAllFaceFetches();
        if (rows.Length > 0) Reset();
        return rows.Length;
    }

    private bool CleanupExpired(long now)
    {
        var removed = _store.PurgeExpiredFaceReferences(now);
        foreach (var row in removed) TryDeleteManagedFile(row.FileName);
        return removed.Length > 0;
    }

    /// <summary>
    /// Background/startup maintenance for the 150-day reference lifetime. The worker calls this
    /// even while no title is opened, so expired TMDB images cannot remain on disk indefinitely.
    /// Throttled to once per ten minutes unless <paramref name="force"/> is set at startup.
    /// </summary>
    public bool Maintenance(bool force = false)
    {
        var now = _now();
        if (!force && _lastMaintenance != 0 && now >= _lastMaintenance && now - _lastMaintenance < 600)
            return false;
        _lastMaintenance = now;
        if (!CleanupExpired(now)) return false;
        _store.DiscardCompletedFaces();
        return true;
    }

    private string ManagedPath(FaceReferenceRow row) => Path.Combine(_referencesDir, row.FileName);

    private List<FaceReferenceRow> LoadRows(string identity, long now, out bool removed)
    {
        removed = false;
        var valid = new List<FaceReferenceRow>();
        foreach (var row in _store.FaceReferences(identity))
        {
            if (row.Expires is long expires && expires <= now)
            {
                _store.RemoveFaceReference(identity, row.Id);
                TryDeleteManagedFile(row.FileName);
                removed = true;
                continue;
            }
            var state = row.Bytes is <= 0 or > FaceReferenceSources.MaxReferenceBytes
                ? ManagedFileState.Broken : CheckManagedFile(row);
            if (state == ManagedFileState.Unavailable) continue; // keep the row; try again on the next call
            if (state == ManagedFileState.Broken)
            {
                // A row whose managed image is broken can never produce a match. Removing the
                // row lets the source be imported again; the read-only legacy directory is untouched.
                _store.RemoveFaceReference(identity, row.Id);
                TryDeleteManagedFile(row.FileName);
                removed = true;
                continue;
            }
            valid.Add(row);
        }
        return valid;
    }

    private enum ManagedFileState { Valid, Broken, Unavailable }

    private ManagedFileState CheckManagedFile(FaceReferenceRow row)
    {
        if (!ManagedFileName.IsMatch(row.FileName)) return ManagedFileState.Broken;
        var path = ManagedPath(row);
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.LinkTarget != null || info.Length != row.Bytes ||
                info.Length is <= 0 or > FaceReferenceSources.MaxReferenceBytes) return ManagedFileState.Broken;
            return FileMagic(path) != null ? ManagedFileState.Valid : ManagedFileState.Broken;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Transient sharing/access trouble must not delete a valid operator reference.
            return ManagedFileState.Unavailable;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            return ManagedFileState.Broken;
        }
    }

    private static string? FileMagic(string path)
    {
        Span<byte> head = stackalloc byte[12];
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
            12, FileOptions.SequentialScan);
        int read = 0;
        while (read < head.Length)
        {
            int n = stream.Read(head[read..]);
            if (n <= 0) break;
            read += n;
        }
        return TmdbJson.ImageContentType(head[..read]);
    }

    private void ImportLegacy(ActorState actor, Guid personId, List<FaceReferenceRow> rows, long now)
    {
        try
        {
            var legacy = new FileInfo(Path.Combine(_legacyDir, personId.ToString("N") + ".jpg"));
            if (!legacy.Exists || legacy.LinkTarget != null ||
                legacy.Length is < 4 or > FaceReferenceSources.MaxReferenceBytes) return;
            var bytes = File.ReadAllBytes(legacy.FullName);
            if (bytes.Length is < 4 or > FaceReferenceSources.MaxReferenceBytes) return;
            // Only read the legacy portrait; the managed copy under references/ is what can be deleted.
            var add = AddManaged(actor.Identity, actor.Name, FaceReferenceSources.JellyfinCache, bytes, now, null, null);
            if (add.Status == FaceReferenceAdd.Added && add.Row is { } row) rows.Add(row);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            _log.LogWarning("Smart X-Ray legacy reference image unavailable ({Type})", ex.GetType().Name);
        }
    }

    private async Task<List<FaceReferenceRow>> LocalizeAsync(ActorState actor, Guid personId, List<FaceReferenceRow> rows,
        long now, CancellationToken ct)
    {
        byte[]? bytes;
        try
        {
            bytes = await _jellyfin.ReadPrimaryAsync(personId, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _log.LogWarning("Smart X-Ray Jellyfin reference image unavailable ({Type})", ex.GetType().Name);
            return rows;
        }
        if (bytes == null || bytes.Length is < 4 or > FaceReferenceSources.MaxReferenceBytes) return rows;
        try
        {
            var add = AddManaged(actor.Identity, actor.Name, FaceReferenceSources.Jellyfin, bytes, now, null, null);
            if (add.Status == FaceReferenceAdd.Added && add.Row is { } row) rows.Add(row);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            _log.LogWarning("Smart X-Ray Jellyfin reference image could not be stored ({Type})", ex.GetType().Name);
        }
        return rows;
    }

    private FaceReferenceAddResult AddManaged(string identity, string name, string source, byte[] bytes, long now,
        long? expires, string? note)
    {
        if (bytes.Length is < 4 or > FaceReferenceSources.MaxReferenceBytes) return new(FaceReferenceAdd.Invalid);
        var type = TmdbJson.ImageContentType(bytes);
        var extension = type switch { "image/jpeg" => ".jpg", "image/png" => ".png", "image/webp" => ".webp", _ => null };
        var rights = Store.FaceReferenceRightsFor(source);
        if (extension == null || rights == null) return new(FaceReferenceAdd.Invalid);
        var fileName = Guid.NewGuid().ToString("N") + extension;
        var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        WriteManaged(fileName, bytes);
        FaceReferenceAddResult add;
        try
        {
            add = _store.AddFaceReference(new FaceReferenceRow(0, identity, name, source, fileName, sha, bytes.Length,
                now, expires, rights, note));
        }
        catch
        {
            // Never leave an unreferenced managed file behind when the database write fails.
            TryDeleteManagedFile(fileName);
            throw;
        }
        if (add.Status != FaceReferenceAdd.Added) TryDeleteManagedFile(fileName);
        return add;
    }

    private void WriteManaged(string fileName, byte[] bytes)
    {
        if (!ManagedFileName.IsMatch(fileName)) throw new InvalidDataException("Invalid managed reference file name.");
        var directory = new DirectoryInfo(_referencesDir);
        if (directory.Exists && directory.LinkTarget != null) throw new InvalidDataException("Reference directory is a link.");
        Directory.CreateDirectory(_referencesDir);
        var target = Path.Combine(_referencesDir, fileName);
        var temp = Path.Combine(_referencesDir, "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.WriteThrough))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }
            // Atomic on the same volume: the final name appears only with complete content.
            File.Move(temp, target, overwrite: false);
        }
        finally
        {
            if (File.Exists(temp))
            {
                try { File.Delete(temp); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    private void TryDeleteManagedFile(string fileName)
    {
        if (!ManagedFileName.IsMatch(fileName)) return;
        try
        {
            var info = new FileInfo(Path.Combine(_referencesDir, fileName));
            if (info.Exists && info.LinkTarget == null) info.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning("Smart X-Ray reference file cleanup failed ({Type})", ex.GetType().Name);
        }
    }
}
