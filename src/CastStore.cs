using System.Text.Json;

namespace SmartXRay;

public sealed partial class Store
{
    private void InitCastEdits()
    {
        // Additive migration: timeline JSON may carry character data, while manual corrections
        // remain a separate overlay. Existing tables, voices, timelines, and references are untouched.
        Exec("""
            CREATE TABLE IF NOT EXISTS cast_edits(
              id TEXT NOT NULL REFERENCES media(id) ON DELETE CASCADE,
              key TEXT NOT NULL, doc TEXT NOT NULL, updated INTEGER NOT NULL,
              PRIMARY KEY(id,key));
            PRAGMA user_version=6;
            """);
    }

    private Dictionary<string, CastEdit> CastEditsLocked(string id)
    {
        var edits = new Dictionary<string, CastEdit>(StringComparer.Ordinal);
        using var c = Command("SELECT key,doc FROM cast_edits WHERE id=@p0", id);
        using var r = c.ExecuteReader();
        while (r.Read())
        {
            var key = r.GetString(0);
            try
            {
                var edit = Decode<CastEdit>(r.GetString(1));
                if (edit == null || edit.Key != key) continue;
                var normalized = CastResolver.Normalize(edit);
                edits[key] = normalized;
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException)
            {
                // A damaged manual row must not take the whole title out of service.
            }
        }
        return edits;
    }

    public CastEdit[] CastEdits(string id)
    {
        lock (_gate) return CastEditsLocked(id).Values.OrderBy(e => e.Key, StringComparer.Ordinal).ToArray();
    }

    public CastEdit? CastEditFor(string id, string key)
    {
        lock (_gate) return CastEditsLocked(id).GetValueOrDefault(key);
    }

    /// <summary>
    /// Effective credited roles including timeline character metadata and manual corrections.
    /// The face path uses ids and flags only; it never receives reference images or embeddings.
    /// </summary>
    public ResolvedCredit[] EffectiveCast(Media m)
    {
        lock (_gate)
        {
            if (!Current(m)) return [];
            var doc = Decode<Timeline>(Scalar("SELECT doc FROM timelines WHERE id=@p0", m.Id));
            return CastResolver.Build(doc, m.Cast, CastEditsLocked(m.Id));
        }
    }

    public void SaveCastEdit(Media m, CastEdit edit)
    {
        edit = CastResolver.Normalize(edit);
        lock (_gate)
        {
            // The correction may only describe a credited role of this exact file version.
            Importer.Check(Current(m) && Read(m).Contains(edit.Key));
            var json = JsonSerializer.Serialize(edit, Importer.Json);
            using var tx = _tx = _db.BeginTransaction();
            Exec("""
                INSERT INTO cast_edits(id,key,doc,updated) VALUES(@p0,@p1,@p2,@p3)
                ON CONFLICT(id,key) DO UPDATE SET doc=excluded.doc,updated=excluded.updated
                """, m.Id, edit.Key, json, Now);
            tx.Commit();
            _views.Remove(Key(m));
        }
    }

    public bool RemoveCastEdit(Media m, string key)
    {
        Importer.Check(Importer.KeyPattern().IsMatch(key));
        lock (_gate)
        {
            if (!Current(m)) return false;
            using var tx = _tx = _db.BeginTransaction();
            using var c = Command("DELETE FROM cast_edits WHERE id=@p0 AND key=@p1", m.Id, key);
            var removed = c.ExecuteNonQuery() > 0;
            tx.Commit();
            if (removed) _views.Remove(Key(m));
            return removed;
        }
    }
}
