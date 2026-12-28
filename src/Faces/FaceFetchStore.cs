namespace SmartXRay;

/// <summary>
/// Persisted attempt state for the explicit TMDB portrait fetch. It contains no key, no image,
/// no path and no biometric value: only counters and the next eligible attempt time per identity.
/// Without this state a batch of 16 candidates that have no TMDB portraits would be retried on
/// every click and permanently block every later candidate.
/// </summary>
public sealed record FaceFetchState(
    string Identity, int Attempted, long LastAttempt, long RetryAfter, int Profiles, int LastSaved);

public sealed partial class Store
{
    private void InitFaceFetches()
    {
        Exec("""
            CREATE TABLE IF NOT EXISTS face_reference_fetches(
              identity TEXT PRIMARY KEY,
              attempted INTEGER NOT NULL DEFAULT 0,
              lastAttempt INTEGER NOT NULL DEFAULT 0,
              retryAfter INTEGER NOT NULL DEFAULT 0,
              profiles INTEGER NOT NULL DEFAULT -1,
              lastSaved INTEGER NOT NULL DEFAULT 0);
            PRAGMA user_version=5;
            """);
    }

    public FaceFetchState? FaceFetch(string identity)
    {
        lock (_gate)
        {
            using var c = Command(
                "SELECT identity,attempted,lastAttempt,retryAfter,profiles,lastSaved FROM face_reference_fetches WHERE identity=@p0",
                identity);
            using var r = c.ExecuteReader();
            return r.Read()
                ? new(r.GetString(0), r.GetInt32(1), r.GetInt64(2), r.GetInt64(3), r.GetInt32(4), r.GetInt32(5))
                : null;
        }
    }

    /// <summary>All recorded attempt states. Metadata only; used by diagnostics and tests.</summary>
    public FaceFetchState[] FaceFetches()
    {
        lock (_gate)
        {
            var states = new List<FaceFetchState>();
            using var c = Command(
                "SELECT identity,attempted,lastAttempt,retryAfter,profiles,lastSaved FROM face_reference_fetches ORDER BY identity");
            using var r = c.ExecuteReader();
            while (r.Read())
                states.Add(new(r.GetString(0), r.GetInt32(1), r.GetInt64(2), r.GetInt64(3), r.GetInt32(4), r.GetInt32(5)));
            return states.ToArray();
        }
    }

    /// <summary>
    /// Records one completed attempt. <paramref name="profiles"/> is null when the listing failed
    /// and the previous knowledge must be kept. The stored profiles count is the number of valid
    /// TMDB profile entries advertised by the listing (not the number of downloaded images).
    /// </summary>
    public void SaveFaceFetch(string identity, long now, int? profiles, int saved, long retryAfter)
    {
        lock (_gate)
        {
            Exec("""
                INSERT INTO face_reference_fetches(identity,attempted,lastAttempt,retryAfter,profiles,lastSaved)
                VALUES(@p0,1,@p1,@p2,COALESCE(@p3,-1),@p4)
                ON CONFLICT(identity) DO UPDATE SET attempted=attempted+1,lastAttempt=excluded.lastAttempt,
                  retryAfter=excluded.retryAfter,profiles=COALESCE(@p3,profiles),lastSaved=excluded.lastSaved
                """, identity, now, retryAfter, profiles, saved);
        }
    }

    /// <summary>Forgets fetch attempt state, e.g. after a manual TMDB reference delete or revoke.</summary>
    public void ClearFaceFetch(string identity)
    {
        lock (_gate) Exec("DELETE FROM face_reference_fetches WHERE identity=@p0", identity);
    }

    public void ClearAllFaceFetches()
    {
        lock (_gate) Exec("DELETE FROM face_reference_fetches");
    }
}
