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
}
