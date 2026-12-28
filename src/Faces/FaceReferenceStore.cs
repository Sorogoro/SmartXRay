using System.Globalization;
using System.Text.RegularExpressions;
using SmartXRay.Faces;

namespace SmartXRay;

/// <summary>One persisted reference row. FileName is relative to the managed references directory and never leaves the server.</summary>
public sealed record FaceReferenceRow(long Id, string Identity, string Name, string Source, string FileName,
    string Sha256, long Bytes, long Added, long? Expires, string Rights, string? Note);

public enum FaceReferenceAdd { Added, Limit, Duplicate, Invalid }

public sealed record FaceReferenceAddResult(FaceReferenceAdd Status, FaceReferenceRow? Row = null);

/// <summary>
/// Additive reference storage for 0.4.0.0. Uploaded and cached images live under
/// &lt;DataPath&gt;/smart-xray/references/; only metadata is kept in SQLite. Completed face
/// windows are discarded whenever the usable references change.
/// </summary>
public sealed partial class Store
{
    /// <summary>Hard lifetime of a TMDB face reference. Operator references never expire.</summary>
    public const long FaceReferenceTmdbMaxAgeSeconds = 150L * 24 * 60 * 60;

    private static readonly Regex FaceReferenceFileName = new(@"^[0-9a-f]{32}\.(?:jpg|png|webp)$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private void InitFaceReferences()
    {
        Exec("""
            CREATE TABLE IF NOT EXISTS face_references(
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              identity TEXT NOT NULL,
              name TEXT NOT NULL,
              source TEXT NOT NULL,
              file_name TEXT NOT NULL,
              sha256 TEXT NOT NULL,
              bytes INTEGER NOT NULL,
              added INTEGER NOT NULL,
              expires INTEGER NULL,
              rights TEXT NOT NULL,
              note TEXT NULL);
            CREATE INDEX IF NOT EXISTS by_face_reference_identity ON face_references(identity);
            PRAGMA user_version=5;
            """);
    }

    /// <summary>Canonical identity used by every reference route: tmdb:&lt;id&gt;, jf:&lt;32hex&gt; or name:&lt;32hex&gt;.</summary>
    internal static bool TryNormalizeFaceIdentity(string? value, out string identity)
    {
        identity = "";
        if (string.IsNullOrWhiteSpace(value)) return false;
        var raw = value.Trim();
        const string tmdb = "tmdb:", jf = "jf:", name = "name:";
        if (raw.StartsWith(tmdb, StringComparison.Ordinal))
        {
            var digits = raw[tmdb.Length..];
            if (digits.Length is 0 or > 10 || digits.Any(c => !char.IsAsciiDigit(c))) return false;
            if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0) return false;
            identity = tmdb + id.ToString(CultureInfo.InvariantCulture);
            return true;
        }
        var prefix = raw.StartsWith(jf, StringComparison.Ordinal) ? jf
            : raw.StartsWith(name, StringComparison.Ordinal) ? name : null;
        if (prefix == null) return false;
        var hex = raw[prefix.Length..];
        if (hex.Length != 32 || !hex.All(char.IsAsciiHexDigit)) return false;
        identity = prefix + hex.ToLowerInvariant();
        return true;
    }

    /// <summary>Rights label required for a source. Unknown sources are never stored.</summary>
    internal static string? FaceReferenceRightsFor(string? source) => source switch
    {
        FaceReferenceSources.Operator => FaceReferenceSources.OperatorRights,
        FaceReferenceSources.Tmdb => FaceReferenceSources.TmdbRights,
        FaceReferenceSources.Jellyfin or FaceReferenceSources.JellyfinCache => FaceReferenceSources.JellyfinRights,
        _ => null
    };

    private static FaceReferenceRow ReadFaceReferenceRow(Microsoft.Data.Sqlite.SqliteDataReader r) => new(
        r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5),
        r.GetInt64(6), r.GetInt64(7), r.IsDBNull(8) ? null : r.GetInt64(8), r.GetString(9),
        r.IsDBNull(10) ? null : r.GetString(10));

    private const string FaceReferenceColumns = "id,identity,name,source,file_name,sha256,bytes,added,expires,rights,note";

    private List<FaceReferenceRow> FaceReferenceRowsLocked(string identity, long? at = null)
    {
        using var c = at is long now
            ? Command($"SELECT {FaceReferenceColumns} FROM face_references WHERE identity=@p0 AND (expires IS NULL OR expires>@p1) ORDER BY id", identity, now)
            : Command($"SELECT {FaceReferenceColumns} FROM face_references WHERE identity=@p0 ORDER BY id", identity);
        using var r = c.ExecuteReader();
        var rows = new List<FaceReferenceRow>();
        while (r.Read()) rows.Add(ReadFaceReferenceRow(r));
        return rows;
    }

    /// <summary>All stored rows for one identity, oldest first. Expired rows are included; callers filter/purge.</summary>
    public FaceReferenceRow[] FaceReferences(string identity)
    {
        if (!TryNormalizeFaceIdentity(identity, out var id)) return [];
        lock (_gate) return FaceReferenceRowsLocked(id).ToArray();
    }

    public FaceReferenceRow? FaceReference(string identity, long id)
    {
        if (id <= 0 || !TryNormalizeFaceIdentity(identity, out var normalized)) return null;
        lock (_gate)
        {
            using var c = Command($"SELECT {FaceReferenceColumns} FROM face_references WHERE identity=@p0 AND id=@p1", normalized, id);
            using var r = c.ExecuteReader();
            return r.Read() ? ReadFaceReferenceRow(r) : null;
        }
    }

    /// <summary>Number of references that are still valid, i.e. that count towards the eight-per-identity limit.</summary>
    public int FaceReferenceCount(string identity, long? now = null)
    {
        if (!TryNormalizeFaceIdentity(identity, out var normalized)) return 0;
        lock (_gate)
        {
            using var c = Command("SELECT count(*) FROM face_references WHERE identity=@p0 AND (expires IS NULL OR expires>@p1)",
                normalized, now ?? Now);
            return Convert.ToInt32(c.ExecuteScalar());
        }
    }

    /// <summary>Number of still-valid references of one identity that come from one source.</summary>
    public int FaceReferenceSourceCount(string identity, string source, long? now = null)
    {
        if (!TryNormalizeFaceIdentity(identity, out var normalized) || FaceReferenceRightsFor(source) == null) return 0;
        lock (_gate)
        {
            using var c = Command(
                "SELECT count(*) FROM face_references WHERE identity=@p0 AND source=@p1 AND (expires IS NULL OR expires>@p2)",
                normalized, source, now ?? Now);
            return Convert.ToInt32(c.ExecuteScalar());
        }
    }

    /// <summary>
    /// Validates and stores one reference row atomically. Rights are mandatory and must match
    /// the source; operator references never expire and TMDB references expire within 150 days.
    /// A ninth valid reference for an identity is rejected, duplicate image content is reported.
    /// </summary>
    public FaceReferenceAddResult AddFaceReference(FaceReferenceRow row)
    {
        if (row == null || !TryNormalizeFaceIdentity(row.Identity, out var identity)) return new(FaceReferenceAdd.Invalid);
        var name = row.Name?.Trim() ?? "";
        if (!Importer.Text(name)) return new(FaceReferenceAdd.Invalid);
        var rights = FaceReferenceRightsFor(row.Source);
        if (rights == null || !string.Equals(row.Rights, rights, StringComparison.Ordinal)) return new(FaceReferenceAdd.Invalid);
        if (row.FileName is not { } fileName || !FaceReferenceFileName.IsMatch(fileName)) return new(FaceReferenceAdd.Invalid);
        if (row.Sha256 is not { Length: 64 } || !row.Sha256.All(char.IsAsciiHexDigit)) return new(FaceReferenceAdd.Invalid);
        var sha = row.Sha256.ToLowerInvariant();
        if (row.Bytes is <= 0 or > FaceReferenceSources.MaxReferenceBytes) return new(FaceReferenceAdd.Invalid);
        if (row.Added <= 0) return new(FaceReferenceAdd.Invalid);
        switch (row.Source)
        {
            case FaceReferenceSources.Operator:
                if (row.Expires != null) return new(FaceReferenceAdd.Invalid);
                break;
            case FaceReferenceSources.Tmdb:
                if (row.Expires is not long expires || expires <= row.Added ||
                    expires - row.Added > FaceReferenceTmdbMaxAgeSeconds) return new(FaceReferenceAdd.Invalid);
                break;
            default:
                // Jellyfin images and the read-only legacy cache have no expiry of their own.
                if (row.Expires != null) return new(FaceReferenceAdd.Invalid);
                break;
        }
        if (row.Note is not null && !Importer.Text(row.Note, 300)) return new(FaceReferenceAdd.Invalid);

        lock (_gate)
        {
            using var tx = _tx = _db.BeginTransaction();
            try
            {
                using (var count = Command(
                    "SELECT count(*) FROM face_references WHERE identity=@p0 AND (expires IS NULL OR expires>@p1)", identity, row.Added))
                    if (Convert.ToInt32(count.ExecuteScalar()) >= FaceReferenceSources.MaxReferencesPerActor)
                        return new(FaceReferenceAdd.Limit);
                FaceReferenceRow? existing = null;
                // Duplicate image content is only suppressed within the same source. An operator
                // upload of the same bytes stays usable when the Jellyfin source is later disabled.
                using (var duplicate = Command(
                    $"SELECT {FaceReferenceColumns} FROM face_references WHERE identity=@p0 AND source=@p1 AND sha256=@p2 AND (expires IS NULL OR expires>@p3) ORDER BY id LIMIT 1",
                    identity, row.Source, sha, row.Added))
                using (var reader = duplicate.ExecuteReader())
                    if (reader.Read()) existing = ReadFaceReferenceRow(reader);
                if (existing != null) return new(FaceReferenceAdd.Duplicate, existing);

                Exec("""
                    INSERT INTO face_references(identity,name,source,file_name,sha256,bytes,added,expires,rights,note)
                    VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9)
                    """, identity, name, row.Source, fileName, sha, row.Bytes, row.Added, row.Expires, rights, row.Note);
                using var idCommand = Command("SELECT last_insert_rowid()");
                var id = Convert.ToInt64(idCommand.ExecuteScalar());
                tx.Commit();
                return new(FaceReferenceAdd.Added,
                    new FaceReferenceRow(id, identity, name, row.Source, fileName, sha, row.Bytes, row.Added, row.Expires, rights, row.Note));
            }
            finally
            {
                _tx = null;
            }
        }
    }

    /// <summary>Removes one row and returns it so the caller can delete the managed file.</summary>
    public FaceReferenceRow? RemoveFaceReference(string identity, long id)
    {
        if (id <= 0 || !TryNormalizeFaceIdentity(identity, out var normalized)) return null;
        lock (_gate)
        {
            using var tx = _tx = _db.BeginTransaction();
            try
            {
                FaceReferenceRow? row;
                using (var c = Command($"SELECT {FaceReferenceColumns} FROM face_references WHERE identity=@p0 AND id=@p1", normalized, id))
                using (var r = c.ExecuteReader())
                    row = r.Read() ? ReadFaceReferenceRow(r) : null;
                if (row == null) return null;
                Exec("DELETE FROM face_references WHERE identity=@p0 AND id=@p1", normalized, id);
                tx.Commit();
                return row;
            }
            finally
            {
                _tx = null;
            }
        }
    }

    /// <summary>Deletes expired rows and returns them so the caller can remove their managed files.</summary>
    public FaceReferenceRow[] PurgeExpiredFaceReferences(long now)
    {
        lock (_gate)
        {
            using var tx = _tx = _db.BeginTransaction();
            try
            {
                var rows = new List<FaceReferenceRow>();
                using (var c = Command(
                    $"SELECT {FaceReferenceColumns} FROM face_references WHERE expires IS NOT NULL AND expires<=@p0 ORDER BY id", now))
                using (var r = c.ExecuteReader())
                    while (r.Read()) rows.Add(ReadFaceReferenceRow(r));
                if (rows.Count > 0)
                    Exec("DELETE FROM face_references WHERE expires IS NOT NULL AND expires<=@p0", now);
                tx.Commit();
                return rows.ToArray();
            }
            finally
            {
                _tx = null;
            }
        }
    }

    /// <summary>
    /// Removes every row of one source and returns them so the caller can delete the managed
    /// files. Used to drop all TMDB references when the written permission is revoked.
    /// </summary>
    public FaceReferenceRow[] RemoveFaceReferencesBySource(string source)
    {
        if (FaceReferenceRightsFor(source) == null) return [];
        lock (_gate)
        {
            using var tx = _tx = _db.BeginTransaction();
            try
            {
                var rows = new List<FaceReferenceRow>();
                using (var c = Command(
                    $"SELECT {FaceReferenceColumns} FROM face_references WHERE source=@p0 ORDER BY id", source))
                using (var r = c.ExecuteReader())
                    while (r.Read()) rows.Add(ReadFaceReferenceRow(r));
                if (rows.Count > 0) Exec("DELETE FROM face_references WHERE source=@p0", source);
                tx.Commit();
                return rows.ToArray();
            }
            finally
            {
                _tx = null;
            }
        }
    }

    /// <summary>
    /// Discards every completed face window and invalidates cached views. Revoked or changed
    /// references must not leave old positive estimates behind; pending windows are kept and
    /// will run against the current references.
    /// </summary>
    public int DiscardCompletedFaces()
    {
        lock (_gate)
        {
            int removed;
            using (var c = Command("DELETE FROM face_windows WHERE pending=0")) removed = c.ExecuteNonQuery();
            // Any cached SceneView may still contain estimates computed from the discarded windows.
            _viewVersion++;
            return removed;
        }
    }

    /// <summary>
    /// Discards all face windows, including running/pending ones, and invalidates cached views.
    /// Admin resets, uploads, deletes, TMDB fetches and source changes use this so that an
    /// in-flight window cannot complete with references that were just revoked: CompleteFace
    /// no longer finds its row. Automatic Jellyfin imports only use <see cref="DiscardCompletedFaces"/>.
    /// </summary>
    public int ResetFaceResults()
    {
        lock (_gate)
        {
            int removed;
            using (var c = Command("DELETE FROM face_windows")) removed = c.ExecuteNonQuery();
            _viewVersion++;
            return removed;
        }
    }
}
