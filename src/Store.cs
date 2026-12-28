using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Caching.Memory;
using SmartXRay.Analysis;

namespace SmartXRay;

public sealed record Job(string Id, string Fingerprint, int Attempts, long Cursor, long RemoteAfter, string Generation);
public sealed record Counts(long Hits, long Misses, long Titles, long WithScenes, long Missing, long Pending,
    long Bytes, long WorkingSetMb, double CpuSeconds, int ActiveStreams, bool RemoteReady,
    bool FaceReady, long FaceWindows, long FaceMatches);

/// <summary>One writer per server. The SQLite primary key is the physical version's Jellyfin ID.</summary>
public sealed partial class Store : IDisposable
{
    private readonly string _file;
    private readonly SqliteConnection _db;
    private SqliteTransaction? _tx;
    private readonly object _gate = new();
    private readonly MemoryCache _views = new(new MemoryCacheOptions { SizeLimit = 32 * 1024 * 1024 });
    private long _hits, _misses, _viewVersion;
    public static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    public Store(string file)
    {
        _file = file;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        _db.Open();
        Exec("""
            PRAGMA journal_mode=WAL;
            PRAGMA foreign_keys=ON;
            PRAGMA synchronous=NORMAL;
            PRAGMA busy_timeout=3000;
            CREATE TABLE IF NOT EXISTS media(
              id TEXT PRIMARY KEY, fingerprint TEXT NOT NULL, identity TEXT, library TEXT NOT NULL, duration INTEGER,
              credits TEXT NOT NULL, seen INTEGER, plays INTEGER NOT NULL DEFAULT 0, remoteAfter INTEGER NOT NULL DEFAULT 0);
            CREATE INDEX IF NOT EXISTS by_identity ON media(identity, library);
            CREATE TABLE IF NOT EXISTS timelines(
              id TEXT PRIMARY KEY REFERENCES media(id) ON DELETE CASCADE,
              origin TEXT NOT NULL, doc TEXT NOT NULL, scenes INTEGER, mapping TEXT, updated INTEGER,sourceStamp TEXT);
            CREATE TABLE IF NOT EXISTS voices(
              id TEXT REFERENCES media(id) ON DELETE CASCADE, role TEXT, lang TEXT, original INTEGER, name TEXT,
              PRIMARY KEY(id,role,lang,original));
            CREATE TABLE IF NOT EXISTS jobs(
              id TEXT PRIMARY KEY REFERENCES media(id) ON DELETE CASCADE, due INTEGER NOT NULL,
              attempts INTEGER NOT NULL DEFAULT 0, cursor INTEGER NOT NULL DEFAULT 0,
              reference TEXT, origin TEXT, marks TEXT NOT NULL DEFAULT '[]',generation TEXT DEFAULT (hex(randomblob(16))),sourceStamp TEXT);
            CREATE INDEX IF NOT EXISTS by_due ON jobs(due);
            """);
        InitFaces();
        InitTmdb();
        InitFaceReferences();
        InitFaceFetches();
        InitCastEdits();
    }

    private SqliteCommand Command(string sql, params object?[] values)
    {
        var cmd = _db.CreateCommand();
        if (_tx?.Connection != null) cmd.Transaction = _tx;
        cmd.CommandText = sql;
        for (int i = 0; i < values.Length; i++) cmd.Parameters.AddWithValue("@p" + i, values[i] ?? DBNull.Value);
        return cmd;
    }

    private void Exec(string sql, params object?[] values)
    {
        using var c = Command(sql, values);
        c.ExecuteNonQuery();
    }

    private string? Scalar(string sql, params object?[] values)
    {
        using var c = Command(sql, values);
        return c.ExecuteScalar() as string;
    }

    private static string Encode<T>(T value) => JsonSerializer.Serialize(value, Importer.Json);
    private static T? Decode<T>(string? value) => value == null ? default : JsonSerializer.Deserialize<T>(value, Importer.Json);
    private string Key(Media m) => m.Id + ":" + m.Fingerprint + ":" + (m.TmdbKey ?? "") + ":" + _viewVersion;

    public void Observe(Media m, bool played, bool queue)
    {
        lock (_gate)
        {
            using var tx = _tx = _db.BeginTransaction();
            var previous = Scalar("SELECT fingerprint FROM media WHERE id=@p0", m.Id);
            if (previous != null && previous != m.Fingerprint)
            {
                _viewVersion++;
                Exec("DELETE FROM media WHERE id=@p0", m.Id);
            }
            var cast = Encode(m.Cast);
            Exec("""
                INSERT INTO media(id,fingerprint,identity,library,duration,credits,seen,plays)
                VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7)
                ON CONFLICT(id) DO UPDATE SET credits=excluded.credits,seen=excluded.seen,
                  plays=plays+excluded.plays,library=excluded.library,identity=excluded.identity
                """, m.Id, m.Fingerprint, m.Identities.FirstOrDefault(), m.LibraryId, m.DurationMs, cast, Now, played ? 1 : 0);
            if (queue)
                Exec("INSERT OR IGNORE INTO jobs(id,due) VALUES(@p0,@p1)", m.Id, Now);
            tx.Commit();
            _views.Remove(Key(m));
        }
    }

    private bool Current(Media m) => Scalar("SELECT fingerprint FROM media WHERE id=@p0", m.Id) == m.Fingerprint;

    private bool Active(Job? j) => j == null || Scalar("SELECT generation FROM jobs WHERE id=@p0", j.Id) == j.Generation;

    public bool Save(Media m, Timeline doc, string origin, SpanMap[]? maps = null, Job? job = null, string? stamp = null)
    {
        _ = new SceneView(m.Cast, doc, []);
        string json = Encode(doc);
        lock (_gate)
        {
            if (!Current(m) || !Active(job)) return false;
            using var tx = _tx = _db.BeginTransaction();
            var prior = Origin(m.Id);
            if (prior == "admin" && origin != "admin") return false;
            if (prior == "sidecar" && origin is "remote" or "sibling") return false;
            if (maps != null && Scalar("SELECT reference FROM jobs WHERE id=@p0", m.Id) == null) return false;
            // A new analysis can reuse a numeric key for a different person.
            if (prior != null && Decode<Timeline>(Scalar("SELECT doc FROM timelines WHERE id=@p0",m.Id)) is { } old)
            {
                var roles = doc.People.ToDictionary(p=>p.Key);
                foreach (var p in old.People)
                    if (!roles.TryGetValue(p.Key,out var next) || next.Name != p.Name || next.Role != p.Role)
                    {
                        Exec("DELETE FROM voices WHERE id=@p0 AND role=@p1",m.Id,p.Key);
                        // A manual character/performer correction belongs to the old credited role.
                        // Reusing the numeric or textual key for another role must not revive it.
                        Exec("DELETE FROM cast_edits WHERE id=@p0 AND key=@p1",m.Id,p.Key);
                    }
            }
            stamp ??= Scalar("SELECT sourceStamp FROM jobs WHERE id=@p0 AND reference IS NOT NULL", m.Id);
            Exec("""
                INSERT INTO timelines VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6)
                ON CONFLICT(id) DO UPDATE SET origin=excluded.origin,doc=excluded.doc,
                  scenes=excluded.scenes,mapping=excluded.mapping,updated=excluded.updated,sourceStamp=excluded.sourceStamp
                WHERE doc<>excluded.doc OR origin<>excluded.origin OR sourceStamp IS NOT excluded.sourceStamp
                """, m.Id, origin, json, doc.Scenes.Length, Encode(maps), Now,stamp);
            if (origin == "remote") Revalidated(m.Id);
            if (doc.Scenes.Length > 0) Exec("DELETE FROM face_windows WHERE id=@p0",m.Id);
            Exec("DELETE FROM jobs WHERE id=@p0", m.Id);
            tx.Commit();
            _views.Remove(Key(m));
            return true;
        }
    }

    public string? Origin(string id)
    {
        lock (_gate) return Scalar("SELECT origin FROM timelines WHERE id=@p0", id);
    }

    public bool Unchanged(string id, string stamp)
    {
        lock (_gate) return Scalar("SELECT sourceStamp FROM timelines WHERE id=@p0",id) == stamp;
    }

    public void Revalidated(string id)
    {
        lock (_gate) Exec("UPDATE media SET remoteAfter=@p1 WHERE id=@p0",id,Now+604800);
    }

    public Timeline? Sibling(Media m)
    {
        lock (_gate) return Decode<Timeline>(Scalar("""
            SELECT doc FROM media JOIN timelines USING(id)
            WHERE identity=@p0 AND library=@p1 AND id<>@p2 AND scenes>0
              AND origin IN ('admin','sidecar') AND json_array_length(doc,'$.anchors')>=3
            ORDER BY updated DESC LIMIT 1
            """, m.Identities.FirstOrDefault(), m.LibraryId, m.Id));
    }

    public SceneView Read(Media m)
    {
        lock (_gate)
        {
            if (_views.TryGetValue<SceneView>(Key(m), out var cached) && cached != null)
            {
                _hits++;
                return cached;
            }
            _misses++;
            if (!Current(m)) return new SceneView(m.Cast, null, []);
            var doc = Decode<Timeline>(Scalar("SELECT doc FROM timelines WHERE id=@p0", m.Id));
            var extraKeys = Array.Empty<string>();
            var estimates = doc is not { Scenes.Length: > 0 } ? FaceEstimates(m,doc,out extraKeys) : null;
            var changes = new List<ChangeVoice>();
            using (var c = Command("SELECT role,lang,name,original FROM voices WHERE id=@p0", m.Id))
            using (var r = c.ExecuteReader())
                while (r.Read()) changes.Add(new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetBoolean(3)));
            var tmdb = TmdbCreditsLocked(m.TmdbKey);
            var edits = CastEditsLocked(m.Id);
            var view = new SceneView(m.Cast, estimates ?? doc, changes, estimates != null, tmdb, extraKeys, edits);
            _views.Set(Key(m), view, new MemoryCacheEntryOptions { Size = view.Weight, SlidingExpiration = TimeSpan.FromMinutes(15) });
            return view;
        }
    }

    public void Change(Media m, ChangeVoice v)
    {
        var lang = Languages.Normalize(v.Language);
        lock (_gate)
        {
            Importer.Check(Current(m) && !string.IsNullOrEmpty(v.Key) && Read(m).Contains(v.Key) && lang != ""
                && (v.Name == "" || Importer.Text(v.Name)));
            using var tx = _tx = _db.BeginTransaction();
            Exec("DELETE FROM voices WHERE id=@p0 AND role=@p1 AND (lang=@p2 OR @p3=1) AND original=@p3",
                m.Id, v.Key, lang, v.Original);
            if (v.Name != "") Exec("INSERT INTO voices VALUES(@p0,@p1,@p2,@p3,@p4)", m.Id, v.Key, lang, v.Original, v.Name);
            tx.Commit();
            _views.Remove(Key(m));
        }
    }

    public Job? Next(string[] active)
    {
        lock (_gate)
        {
            using var c = Command("""
                SELECT id,fingerprint,attempts,cursor,remoteAfter,generation FROM jobs JOIN media USING(id)
                WHERE due<=@p0 ORDER BY id IN (SELECT value FROM json_each(@p1)) DESC, plays DESC, seen DESC, due
                LIMIT 1
                """, Now, Encode(active));
            using var r = c.ExecuteReader();
            return r.Read() ? new(r.GetString(0), r.GetString(1), r.GetInt32(2), r.GetInt64(3), r.GetInt64(4), r.GetString(5)) : null;
        }
    }

    public void End(Job j, int delay = 0, bool negative = false, bool failure = false)
    {
        lock (_gate)
        {
            if (!Active(j)) return;
            if (delay > 0) Exec("UPDATE jobs SET due=@p1, attempts=attempts+@p2 WHERE id=@p0", j.Id, Now + delay, failure ? 1 : 0);
            else Exec("DELETE FROM jobs WHERE id=@p0", j.Id);
            if (negative) Exec("UPDATE media SET remoteAfter=@p1 WHERE id=@p0", j.Id, Now + 86400);
        }
    }

    public void Plan(Media m, Timeline reference, string origin, Job? job = null, string? stamp = null)
    {
        lock (_gate)
        {
            if (!Current(m) || !Active(job)) return;
            using var tx = _tx = _db.BeginTransaction();
            if (origin == "admin")
                Exec("INSERT OR REPLACE INTO jobs(id,due) VALUES(@p0,@p1)", m.Id, Now);
            Exec("UPDATE jobs SET reference=@p1,origin=@p2,marks='[]',cursor=0,sourceStamp=@p3 WHERE id=@p0",
                m.Id, Encode(reference), origin,stamp);
            tx.Commit();
        }
    }

    public (Timeline Doc, string Origin, FrameMark[] Marks)? PlanFor(string id)
    {
        lock (_gate)
        {
            using var c = Command("SELECT reference,origin,marks FROM jobs WHERE id=@p0 AND reference IS NOT NULL", id);
            using var r = c.ExecuteReader();
            if (!r.Read()) return null;
            return (Decode<Timeline>(r.GetString(0))!, r.GetString(1), Decode<FrameMark[]>(r.GetString(2))!);
        }
    }

    public void Checkpoint(Media m, long cursor, FrameMark[] marks, Job? job = null)
    {
        lock (_gate)
            if (Current(m) && Active(job))
                Exec("UPDATE jobs SET cursor=@p1,marks=@p2,attempts=0 WHERE id=@p0 AND reference IS NOT NULL",
                    m.Id, cursor, Encode(marks));
    }

    public Counts Stats(int streams, bool ready, bool faceReady=false)
    {
        lock (_gate)
        {
            using var c = Command("""
                SELECT (SELECT count(*) FROM media),
                    (SELECT count(*) FROM (SELECT id FROM timelines WHERE scenes>0 UNION SELECT id FROM face_windows WHERE matches>0)),
                    (SELECT count(*) FROM jobs)+(SELECT count(*) FROM face_windows WHERE pending=1),
                    (SELECT count(*) FROM face_windows WHERE pending=0),
                    (SELECT coalesce(sum(matches),0) FROM face_windows)
                """);
            using var r = c.ExecuteReader();
            r.Read();
            using var p = System.Diagnostics.Process.GetCurrentProcess();
            var bytes = new[] { _file, _file + "-wal", _file + "-shm" }.Where(File.Exists).Sum(f => new FileInfo(f).Length);
            return new(_hits, _misses, r.GetInt64(0), r.GetInt64(1), r.GetInt64(0)-r.GetInt64(1), r.GetInt64(2),
                bytes, p.WorkingSet64 / 1048576, p.TotalProcessorTime.TotalSeconds, streams, ready,
                faceReady,r.GetInt64(3),r.GetInt64(4));
        }
    }

    public void Dispose()
    {
        _views.Dispose();
        _db.Dispose();
    }
}
