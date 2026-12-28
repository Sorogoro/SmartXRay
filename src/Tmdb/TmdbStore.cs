namespace SmartXRay;

/// <summary>
/// Additive TMDB cache. There is no job table: the existing media jobs trigger
/// <see cref="Tmdb.EnsureAsync"/> and this cache only stores fetched credits or backoff state.
/// </summary>
public sealed partial class Store
{
    public const long TmdbFreshSeconds = 30L * 24 * 60 * 60;
    public const long TmdbMaxAgeSeconds = 180L * 24 * 60 * 60;
    public const long TmdbNegativeSeconds = 24L * 60 * 60;

    private void InitTmdb()
    {
        Exec("""
            CREATE TABLE IF NOT EXISTS tmdb_cache(
              key TEXT PRIMARY KEY,
              state TEXT NOT NULL,
              doc TEXT,
              fetched INTEGER NOT NULL,
              nextAttempt INTEGER NOT NULL,
              attempts INTEGER NOT NULL DEFAULT 0);
            PRAGMA user_version=3;
            """);
    }

    private TmdbRow? TmdbRowLocked(string key)
    {
        using var c = Command("SELECT state,doc,fetched,nextAttempt,attempts FROM tmdb_cache WHERE key=@p0", key);
        using var r = c.ExecuteReader();
        return r.Read() ? new(r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1), r.GetInt64(2), r.GetInt64(3), r.GetInt32(4)) : null;
    }

    public TmdbRow? Tmdb(string key)
    {
        lock (_gate) return TmdbRowLocked(key);
    }

    /// <summary>Stores a successful credits or portrait fetch. The fetched timestamp starts the hard 180-day limit.</summary>
    public void SaveTmdbOk(string key, string doc, long now)
    {
        lock (_gate)
        {
            Exec("""
                INSERT INTO tmdb_cache(key,state,doc,fetched,nextAttempt,attempts) VALUES(@p0,'ok',@p1,@p2,@p3,0)
                ON CONFLICT(key) DO UPDATE SET state='ok',doc=excluded.doc,fetched=excluded.fetched,
                  nextAttempt=excluded.nextAttempt,attempts=0
                """, key, doc, now, now + TmdbFreshSeconds);
            _viewVersion++;
        }
    }

    /// <summary>
    /// Records a negative or transient failure. A still-valid cached document is kept while the
    /// retry time/attempt counter are updated, so refresh failures do not erase usable stale data.
    /// Once the old document is older than 180 days it is discarded and replaced by the failure state.
    /// </summary>
    public void SaveTmdbFailure(string key, string state, long now, long nextAttempt, int attempts)
    {
        lock (_gate)
        {
            var current = TmdbRowLocked(key);
            if (current is { State: "ok", Doc: not null } && now - current.Fetched <= TmdbMaxAgeSeconds)
                Exec("UPDATE tmdb_cache SET nextAttempt=@p1,attempts=@p2 WHERE key=@p0", key, nextAttempt, attempts);
            else
                Exec("""
                    INSERT INTO tmdb_cache(key,state,doc,fetched,nextAttempt,attempts) VALUES(@p0,@p1,NULL,@p2,@p3,@p4)
                    ON CONFLICT(key) DO UPDATE SET state=excluded.state,doc=NULL,fetched=excluded.fetched,
                      nextAttempt=excluded.nextAttempt,attempts=excluded.attempts
                    """, key, state, now, nextAttempt, attempts);
            _viewVersion++;
        }
    }

    public void SaveTmdbAuth(string source, long now, long nextAttempt)
    {
        lock (_gate)
        {
            Exec("""
                INSERT INTO tmdb_cache(key,state,doc,fetched,nextAttempt,attempts) VALUES('__auth__','auth',@p0,@p1,@p2,1)
                ON CONFLICT(key) DO UPDATE SET state='auth',doc=excluded.doc,fetched=excluded.fetched,
                  nextAttempt=excluded.nextAttempt,attempts=attempts+1
                """, source, now, nextAttempt);
        }
    }

    public void ClearTmdbAuth()
    {
        lock (_gate) Exec("DELETE FROM tmdb_cache WHERE key='__auth__'");
    }

    public TmdbCredit[]? TmdbCredits(string? tmdbKey, long? now = null)
    {
        if (string.IsNullOrEmpty(tmdbKey)) return null;
        string? doc;
        lock (_gate)
        {
            var row = TmdbRowLocked(tmdbKey);
            var at = now ?? Now;
            doc = row is { State: "ok", Doc: not null } && at - row.Fetched <= TmdbMaxAgeSeconds ? row.Doc : null;
        }
        return TmdbJson.Decode(doc);
    }

    private TmdbCredit[]? TmdbCreditsLocked(string? tmdbKey)
    {
        if (string.IsNullOrEmpty(tmdbKey)) return null;
        var row = TmdbRowLocked(tmdbKey);
        return row is { State: "ok", Doc: not null } && Now - row.Fetched <= TmdbMaxAgeSeconds
            ? TmdbJson.Decode(row.Doc) : null;
    }

    /// <summary>Invalidates all prepared SceneViews without touching Jellyfin media data.</summary>
    public void ClearViews()
    {
        lock (_gate) _viewVersion++;
    }

    /// <summary>Removes rows older than 180 days and returns the portrait ids that belonged to them.</summary>
    public string[] PurgeTmdb(long now)
    {
        lock (_gate)
        {
            var cutoff = now - TmdbMaxAgeSeconds;
            var people = new List<string>();
            using (var c = Command("SELECT key FROM tmdb_cache WHERE fetched <= @p0", cutoff))
            using (var r = c.ExecuteReader())
            {
                while (r.Read())
                {
                    var key = r.GetString(0);
                    if (key.StartsWith("person:", StringComparison.Ordinal) && key.Length > 7) people.Add(key[7..]);
                }
            }
            using (var c = Command("DELETE FROM tmdb_cache WHERE fetched <= @p0", cutoff))
            {
                if (c.ExecuteNonQuery() > 0) _viewVersion++;
            }
            return people.ToArray();
        }
    }
}
