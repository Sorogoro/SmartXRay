namespace SmartXRay.Faces;

/// <summary>One actor resolved to the allowed reference images of the requested title.</summary>
public sealed record FaceCandidate(
    string Identity, string Name, string? Role, string Key,
    string? JellyfinId, int? TmdbId, bool InJellyfin, bool InTmdb,
    string[] Sources, Portrait[] Portraits, string[] Gaps);

/// <summary>Metadata for one usable reference image. No server path leaves the server.</summary>
public sealed record FaceRefInfo(
    long? Id, string Source, string Rights, long Bytes, long? Expires, string? Note);

/// <summary>Reference state of one actor for the admin dashboard.</summary>
public sealed record FaceActorInfo(
    string Identity, string Name, string? Role, string? Key,
    string? JellyfinId, int? TmdbId, bool InJellyfin, bool InTmdb,
    string[] Sources, FaceRefInfo[] References, string[] Gaps);

/// <summary>
/// Completed and pending local face windows of one title. Contains counters, a start offset and
/// the source label of the last result only; no image, embedding, path or free-form text.
/// </summary>
public sealed record FaceWindowSummary(
    int Pending, int Completed, int WithMatches, long? LastStartMs, int LastMatches, string? LastSource,
    string? LastOutcome, int? LastReferenceCount, int? LastReferenceTotal, int? LastUsableFrames, int? LastFrameTotal);

public sealed record FaceReferenceView(
    string ItemId, bool JellyfinEnabled, bool TmdbEnabled, bool TmdbPermitted, bool TmdbConfigured,
    int MaxReferencesPerActor, FaceActorInfo[] Actors, FaceWindowSummary Windows);

/// <summary>Operator upload. The image is base64 encoded and the rights flag is mandatory.</summary>
public sealed record FaceUpload(string Name, string? Note, string? Image, bool RightsConfirmed);

/// <summary>Stable source labels used by references, dashboard and documentation.</summary>
public static class FaceReferenceSources
{
    public const string Operator = "operator";
    public const string Tmdb = "tmdb";
    public const string Jellyfin = "jellyfin";
    public const string JellyfinCache = "jellyfin-cache";

    public const string OperatorRights = "operator-confirmed";
    public const string TmdbRights = "tmdb-written-permission-attested";
    public const string JellyfinRights = "library-origin-unverified";

    /// <summary>Environment flag that the operator must set after obtaining separate TMDB permission.</summary>
    public const string TmdbPermissionVariable = "SMARTXRAY_TMDB_FACE_REFERENCES";

    /// <summary>Self-declaration only. A written TMDB permission remains the operator's responsibility.</summary>
    public static bool TmdbPermitted(Func<string, string?>? env = null) =>
        string.Equals((env ?? Environment.GetEnvironmentVariable)(TmdbPermissionVariable)?.Trim(), "1", StringComparison.Ordinal);

    public const int MaxReferencesPerActor = 8;
    public const int MaxActors = 64;
    public const int MaxPortraits = 64;
    public const int MaxReferenceBytes = 8 * 1024 * 1024;

    /// <summary>Gap codes shown in the dashboard. Only returned when an actor has no usable reference.</summary>
    public static class Gaps
    {
        public const string NoReferences = "no_references";
        public const string JellyfinDisabled = "jellyfin_disabled";
        public const string JellyfinImageMissing = "jellyfin_image_missing";
        public const string TmdbDisabled = "tmdb_disabled";
        public const string TmdbPermission = "tmdb_permission";
        public const string TmdbKeyMissing = "tmdb_key_missing";
        public const string TmdbNotFetched = "tmdb_not_fetched";
        public const string TmdbFetchPending = "tmdb_fetch_pending";
        public const string TmdbImageMissing = "tmdb_image_missing";
    }
}
