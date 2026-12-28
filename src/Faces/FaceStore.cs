using SmartXRay.Faces;

namespace SmartXRay;

public enum FaceRequest { Unavailable, Cached, Queued }
public sealed record FaceWindow(string Id,string Fingerprint,long StartMs,long PositionMs,int Attempts,
    string Generation,bool Manual,double Threshold,bool AllowVideo);

public sealed partial class Store
{
    public const long WindowMs = 60_000;

    private void InitFaces()
    {
        // Additive migration from the 0.1 schema. Store observations, never input images or embeddings.
        Exec("""
            CREATE TABLE IF NOT EXISTS face_windows(
              id TEXT NOT NULL REFERENCES media(id) ON DELETE CASCADE,
              startMs INTEGER NOT NULL, positionMs INTEGER NOT NULL, manual INTEGER NOT NULL,
              pending INTEGER NOT NULL DEFAULT 1, generation TEXT NOT NULL DEFAULT (hex(randomblob(16))),
              threshold REAL NOT NULL, video INTEGER NOT NULL, due INTEGER NOT NULL, attempts INTEGER NOT NULL DEFAULT 0,
              matches INTEGER NOT NULL DEFAULT 0, events TEXT NOT NULL DEFAULT '[]',
              ref_sources TEXT NOT NULL DEFAULT '{}', diag TEXT NOT NULL DEFAULT '{}',
              PRIMARY KEY(id,startMs));
            CREATE INDEX IF NOT EXISTS face_due ON face_windows(pending,due);
            PRAGMA user_version=2;
            """);
        // Additive migration for databases created before reference provenance was recorded.
        bool hasSources = false;
        using (var info = Command("PRAGMA table_info(face_windows)"))
        using (var reader = info.ExecuteReader())
            while (reader.Read())
                if (reader.GetString(1) == "ref_sources") hasSources = true;
        if (!hasSources)
            Exec("ALTER TABLE face_windows ADD COLUMN ref_sources TEXT NOT NULL DEFAULT '{}'");
        bool hasDiag = false;
        using (var info = Command("PRAGMA table_info(face_windows)"))
        using (var reader = info.ExecuteReader())
            while (reader.Read())
                if (reader.GetString(1) == "diag") hasDiag = true;
        if (!hasDiag)
            Exec("ALTER TABLE face_windows ADD COLUMN diag TEXT NOT NULL DEFAULT '{}'");
    }

    public bool HasTimeline(string id)
    {
        lock (_gate)
            return Scalar("SELECT id FROM timelines WHERE id=@p0 AND scenes>0",id) != null;
    }

    /// <summary>Counters and last completed result of the local face windows of one title.</summary>
    public FaceWindowSummary FaceWindowSummary(string id)
    {
        lock (_gate)
        {
            int pending = 0, completed = 0, withMatches = 0;
            using (var c = Command("SELECT pending,matches FROM face_windows WHERE id=@p0", id))
            using (var r = c.ExecuteReader())
            {
                while (r.Read())
                {
                    if (r.GetBoolean(0)) pending++;
                    else
                    {
                        completed++;
                        if (r.GetInt32(1) > 0) withMatches++;
                    }
                }
            }
            long? lastStart = null;
            int lastMatches = 0;
            string? lastSource = null;
            FaceDiagnostic? lastDiagnostic = null;
            using (var c = Command(
                       "SELECT startMs,matches,events,diag FROM face_windows WHERE id=@p0 AND pending=0 ORDER BY startMs DESC LIMIT 1", id))
            using (var r = c.ExecuteReader())
            {
                if (r.Read())
                {
                    lastStart = r.GetInt64(0);
                    lastMatches = r.GetInt32(1);
                    var events = Decode<Appearance[]>(r.GetString(2)) ?? [];
                    lastSource = events.FirstOrDefault()?.Source;
                    lastDiagnostic = Decode<FaceDiagnostic>(r.GetString(3));
                }
            }
            return new(pending, completed, withMatches, lastStart, lastMatches, lastSource,
                lastDiagnostic?.Outcome, lastDiagnostic?.ReferenceCount, lastDiagnostic?.ReferenceTotal,
                lastDiagnostic?.UsableFrames, lastDiagnostic?.TotalFrames);
        }
    }

    private sealed record FaceDiagnostic(
        string? Outcome, int? ReferenceCount, int? ReferenceTotal, int? UsableFrames, int? TotalFrames);

    public FaceRequest QueueFace(Media media,long position,bool manual,double threshold,bool allowVideo)
    {
        if (position < 0 || position >= media.DurationMs) return FaceRequest.Unavailable;
        var start = position/WindowMs*WindowMs;
        lock (_gate)
        {
            if (!Current(media) || HasTimeline(media.Id)) return FaceRequest.Unavailable;
            using var tx = _tx = _db.BeginTransaction();
            // The window, not the playback event, is the unit of work. Keep one automatic
            // pending window per file. A seek must not enqueue the intervening minutes.
            if (!manual)
                Exec("DELETE FROM face_windows WHERE id=@p0 AND pending=1 AND manual=0 AND startMs<>@p1",media.Id,start);
            using var cmd = Command("""
                INSERT INTO face_windows(id,startMs,positionMs,manual,threshold,video,due)
                VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6)
                ON CONFLICT(id,startMs) DO UPDATE SET positionMs=excluded.positionMs,
                  manual=excluded.manual,threshold=excluded.threshold,video=excluded.video,
                  pending=1,generation=hex(randomblob(16)),due=excluded.due,attempts=0,matches=0,events='[]'
                WHERE (pending=0 AND (due<=excluded.due OR threshold<>excluded.threshold OR video<>excluded.video
                       OR (excluded.manual AND matches=0)))
                   OR (pending=1 AND excluded.manual AND NOT manual)
                """,media.Id,start,position,manual,threshold,allowVideo,Now);
            bool added = cmd.ExecuteNonQuery()>0;
            if (added)
            {
                _views.Remove(Key(media));
                // Force the normal database/sidecar lookup first even on an admin request.
                Exec("INSERT OR IGNORE INTO jobs(id,due) VALUES(@p0,@p1)",media.Id,Now);
            }
            var queued = Scalar("SELECT id FROM face_windows WHERE id=@p0 AND startMs=@p1 AND pending=1",media.Id,start) != null;
            tx.Commit();
            return queued ? FaceRequest.Queued : FaceRequest.Cached;
        }
    }

    public FaceWindow? NextFace(string[] active)
    {
        lock (_gate)
        {
            using var cmd=Command("""
                SELECT f.id,m.fingerprint,f.startMs,f.positionMs,f.attempts,f.generation,f.manual,f.threshold,f.video
                FROM face_windows f JOIN media m USING(id)
                WHERE f.pending=1 AND f.due<=@p0
                  AND NOT EXISTS (SELECT 1 FROM jobs j WHERE j.id=f.id AND (j.attempts=0 OR j.reference IS NOT NULL))
                  AND NOT EXISTS (SELECT 1 FROM timelines t WHERE t.id=f.id AND t.scenes>0)
                ORDER BY f.id IN (SELECT value FROM json_each(@p1)) DESC, f.manual DESC,m.plays DESC,f.due
                LIMIT 1
                """,Now,Encode(active));
            using var r=cmd.ExecuteReader();
            return r.Read() ? new(r.GetString(0),r.GetString(1),r.GetInt64(2),r.GetInt64(3),r.GetInt32(4),
                r.GetString(5),r.GetBoolean(6),r.GetDouble(7),r.GetBoolean(8)) : null;
        }
    }

    public void DeferFace(FaceWindow w,int seconds,bool failed=false)
    {
        lock (_gate)
            Exec("UPDATE face_windows SET due=@p0,attempts=attempts+@p1 WHERE generation=@p2 AND id=@p3 AND startMs=@p4",
                Now+seconds,failed ? 1 : 0,w.Generation,w.Id,w.StartMs);
    }

    public void CancelPendingFaces()
    {
        lock (_gate) Exec("DELETE FROM face_windows WHERE pending=1");
    }

    public void DropFace(FaceWindow w)
    {
        lock (_gate)
            Exec("DELETE FROM face_windows WHERE id=@p0 AND startMs=@p1 AND generation=@p2 AND pending=1",w.Id,w.StartMs,w.Generation);
    }

    public bool CompleteFace(FaceWindow w,Media m,Appearance[] matches,string referenceSources="{}",string diagnostic="{}")
    {
        lock (_gate)
        {
            if (w.Id!=m.Id || m.Fingerprint!=w.Fingerprint || !Current(m) || HasTimeline(w.Id)) return false;
            using var cmd=Command("""
                UPDATE face_windows SET pending=0,matches=@p0,events=@p1,due=@p2,ref_sources=@p3,diag=@p4
                WHERE id=@p5 AND startMs=@p6 AND generation=@p7 AND pending=1
                """,matches.Length,Encode(matches),Now+(matches.Length>0 ? 2592000 : 86400),
                referenceSources,diagnostic,w.Id,w.StartMs,w.Generation);
            if(cmd.ExecuteNonQuery()!=1) return false;
            _views.Remove(Key(m));
            return true;
        }
    }

    private Timeline? FaceEstimates(Media m,Timeline? metadata,out string[] tmdbExtras)
    {
        tmdbExtras = [];
        var local=m.Cast.ToDictionary(c=>c.Key);
        // TMDB-only extras become face candidates only when their reference source is allowed.
        // At read time only a produced hit key can reach this map, so cached credits are enough.
        // The display option is enforced when candidates are resolved and when settings are
        // changed or the service restarts (TMDB-extra hits are purged). Keep this read path
        // independent of the running plugin instance so stored estimates remain inspectable.
        var credits = TmdbCreditsLocked(m.TmdbKey) ?? [];
        var extras=credits.GroupBy(c=>TmdbJson.ExtraKey(c.PersonId,c.Role)).ToDictionary(
            g=>g.Key,g=>new Credit(g.Key,g.First().Name,g.First().Role));
        var cast=local.Concat(extras.Where(e=>!local.ContainsKey(e.Key))).ToDictionary(e=>e.Key,e=>e.Value);
        // A face can support that an actor is present. It must not choose one role when the
        // same actor is credited as several distinct characters (for example twins). Those
        // ambiguous windows fall back to the general cast instead of forcing a character.
        var ambiguous = CastResolver.AmbiguousRoleKeys(CastResolver.Build(metadata, m.Cast, CastEditsLocked(m.Id)));
        using var cmd=Command("SELECT events FROM face_windows WHERE id=@p0 AND matches>0 AND pending=0 ORDER BY startMs",m.Id);
        using var r=cmd.ExecuteReader();
        var rows=new List<Appearance>();
        while (r.Read())
        {
            var events=Decode<Appearance[]>(r.GetString(0))!;
            rows.AddRange(events.Where(a=>cast.ContainsKey(a.Key) && !ambiguous.Contains(a.Key)));
        }
        if (rows.Count==0) return null;
        // An imported cast may use different IDs for the very same actor and role.
        var imported=metadata?.People??[];
        var identities=imported.GroupBy(c=>(c.Name,c.Role)).Where(g=>g.Count()==1).ToDictionary(g=>g.Key,g=>g.Single());
        var mapped=rows.Select(a=>{
            var c=cast[a.Key];
            return identities.TryGetValue((c.Name,c.Role),out var role) ? a with { Key=role.Key } : a;
        }).Where(a=>!ambiguous.Contains(a.Key)).ToArray();
        if (mapped.Length==0) return null;
        var marked=mapped.Where(a=>!local.ContainsKey(a.Key) && extras.ContainsKey(a.Key))
            .Select(a=>a.Key).Distinct(StringComparer.Ordinal).ToArray();
        tmdbExtras = marked;
        var extraPeople=marked.Where(k=>!identities.Values.Any(c=>c.Key==k)).Select(k=>extras[k]).ToArray();
        var people=imported.Concat(m.Cast.Where(c=>!identities.ContainsKey((c.Name,c.Role))))
            .Concat(extraPeople.Where(e=>!imported.Any(c=>c.Name==e.Name && c.Role==e.Role)))
            .ToArray();
        return new("smart-xray/1",metadata?.Edition??("Jellyfin "+m.Id),m.DurationMs,
            "Lokaler Gesichtsabgleich",people,mapped,Characters:metadata?.Characters);
    }
}
