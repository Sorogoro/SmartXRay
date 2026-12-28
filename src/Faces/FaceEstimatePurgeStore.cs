namespace SmartXRay;

public sealed partial class Store
{
    /// <summary>
    /// Removes completed face windows that contain a TMDB-only extra hit. Used on startup when
    /// the TMDB reference gate is not open, so revoking the operator's written-permission
    /// attestation cannot leave old TMDB-derived estimates visible after a restart.
    /// </summary>
    public int DiscardTmdbExtraFaces()
    {
        lock (_gate)
        {
            int removed;
            using (var c = Command("DELETE FROM face_windows WHERE pending=0 AND events LIKE @p0",
                       "%\"key\":\"tm-%"))
                removed = c.ExecuteNonQuery();
            if (removed > 0) _viewVersion++;
            return removed;
        }
    }

    /// <summary>
    /// Removes completed windows whose confirmed appearances were produced with references from
    /// a source that is now disabled (for example after removing the TMDB attestation from the
    /// process environment and restarting, or after switching Jellyfin references off outside
    /// the admin API). The provenance map is keyed by actor key and records only source labels.
    /// A legacy row without provenance is conservatively removed while any source is disabled.
    /// </summary>
    public int DiscardFacesUsingSources(IReadOnlyCollection<string> disabled)
    {
        if (disabled.Count == 0) return 0;
        var forbidden = new HashSet<string>(disabled, StringComparer.Ordinal);
        lock (_gate)
        {
            var rows = new List<long>();
            using (var c = Command("SELECT rowid,events,ref_sources FROM face_windows WHERE pending=0 AND matches>0"))
            using (var r = c.ExecuteReader())
            {
                while (r.Read())
                {
                    var events = Decode<Appearance[]>(r.GetString(1)) ?? [];
                    var used = Decode<Dictionary<string, string[]>>(r.GetString(2)) ?? [];
                    bool remove = events.Length > 0 && (used.Count == 0 || events.Any(a =>
                        !used.TryGetValue(a.Key, out var sources) || sources.Any(forbidden.Contains)));
                    if (remove) rows.Add(r.GetInt64(0));
                }
            }
            if (rows.Count == 0) return 0;
            using var tx = _tx = _db.BeginTransaction();
            try
            {
                foreach (var row in rows) Exec("DELETE FROM face_windows WHERE rowid=@p0", row);
                tx.Commit();
            }
            finally
            {
                _tx = null;
            }
            _viewVersion++;
            return rows.Count;
        }
    }
}
