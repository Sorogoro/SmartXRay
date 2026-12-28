using MediaBrowser.Controller.MediaEncoding;
using Microsoft.Extensions.Logging;
using SmartXRay.Analysis;
using System.Text.Json;

namespace SmartXRay.Faces;

public sealed class FaceRecognition(FaceEngine engine,FaceFrames frames,Store store,Catalog catalog,
    FaceReferences references,IMediaEncoder encoder,ILogger<FaceRecognition> log)
{
    /// <summary>Higher actor margin when both best candidates are documented twins.</summary>
    public const double TwinMargin = .15;
    /// <summary>
    /// Actor-key groups for twin characters. Actors with several distinct credited characters
    /// are ambiguous and are handled by withholding the role assignment, not by a twin margin.
    /// </summary>
    public static string[][] TwinGroupsFor(FaceCandidate[] candidates, ResolvedCredit[] cast)
    {
        var byKey = cast.GroupBy(c => c.Credit.Key).ToDictionary(g => g.Key, g => g.First());
        var ambiguous = CastResolver.AmbiguousRoleKeys(cast);
        var groups = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var candidate in candidates.DistinctBy(c => c.Key))
        {
            if (!byKey.TryGetValue(candidate.Key, out var resolved))
            {
                var matches = cast.Where(c => c.ActorName == candidate.Name &&
                    (c.CharacterName == candidate.Role || c.Credit.Role == candidate.Role)).ToArray();
                if (matches.Length == 1) resolved = matches[0];
            }
            if (resolved?.TwinGroup == null || ambiguous.Contains(resolved.Credit.Key)) continue;
            if (!groups.TryGetValue(resolved.TwinGroup, out var keys))
                groups[resolved.TwinGroup] = keys = [];
            if (!keys.Contains(candidate.Key)) keys.Add(candidate.Key);
        }
        return groups.Values.Where(keys => keys.Count >= 2).Select(keys => keys.ToArray()).ToArray();
    }

    private long _lastLiveWindow;
    public bool Ready => engine.Ready;
    public bool Maintenance(bool force = false) => references.Maintenance(force);

    /// <summary>
    /// Drops completed estimates that depended on a reference source which is no longer allowed
    /// for this process (TMDB gate closed or Jellyfin/legacy source disabled in configuration).
    /// Called at startup, where an environment change cannot pass through the admin API.
    /// </summary>
    public int PurgeDisabledSources()
    {
        var s = Plugin.Options;
        var disabled = new List<string>();
        if (!s.FaceJellyfinReferences)
        {
            disabled.Add(FaceReferenceSources.Jellyfin);
            disabled.Add(FaceReferenceSources.JellyfinCache);
        }
        if (!references.TmdbPermittedFor(s)) disabled.Add(FaceReferenceSources.Tmdb);
        return store.DiscardFacesUsingSources(disabled);
    }

    public FaceRequest Request(Resolved target,long position,bool manual)
    {
        var s=Plugin.Options;
        // Candidates may also come from TMDB extras in the cached display credits, but only when
        // the complete TMDB gate is open (setting, environment permission and key); without it
        // TMDB extras are display-only. The service decides per window which reference images
        // exist, so a manual request is no longer rejected for missing portraits.
        var hasCandidates=target.Media.Cast.Length>0 ||
            (s.Tmdb && references.TmdbPermittedFor(s) && store.TmdbCredits(target.Media.TmdbKey) is {Length:>0});
        if (!s.Enabled || !s.FaceRecognition || !s.Valid() || target.Ambiguous || target.File.IsShortcut ||
            !hasCandidates || !Ready || store.HasTimeline(target.Media.Id) ||
            !FrameProbe.IsFile(target.File.Path)) return FaceRequest.Unavailable;
        return store.QueueFace(target.Media,position,manual,s.FaceThreshold,s.FaceFfmpeg);
    }

    public void Reap(bool enabled) => engine.Reap(enabled);

    // Called by the same single consumer as version alignment, never by an HTTP request thread.
    public async Task<bool> StepAsync(string[] active,CancellationToken ct)
    {
        var s=Plugin.Options;
        if (!s.FaceRecognition || !s.Enabled || !s.Valid() || !Ready) return false;
        var w=store.NextFace(active);
        if (w==null) return false;
        bool live=active.Length!=0 && s.Throttle;
        if (live && (active.Length>1 || active[0]!=w.Id || Store.Now-_lastLiveWindow<60))
        {
            store.DeferFace(w,5);
            return false;
        }
        try
        {
            var target=catalog.Internal(Guid.Parse(w.Id),false);
            if (target==null || target.Media.Fingerprint!=w.Fingerprint || store.HasTimeline(w.Id))
            {
                store.DropFace(w);
                return true;
            }
            if (live) _lastLiveWindow=Store.Now;
            var run=await RunAsync(target,w,s,live,ct);
            if (!ReferenceEquals(s,Plugin.Options) || !Plugin.Options.FaceRecognition)
            {
                store.DropFace(w);
                return true;
            }
            store.CompleteFace(w,target.Media,run.Evidence,run.ReferenceSources,run.Diagnostic);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            log.LogWarning("Smart X-Ray face window failed ({Type}), attempt {Attempt}",ex.GetType().Name,w.Attempts+1);
            if (w.Attempts<2) store.DeferFace(w,30<<w.Attempts,true);
            else store.DropFace(w);
            return false;
        }
    }

    private sealed record FaceRunResult(Appearance[] Evidence,string ReferenceSources,string Diagnostic);

    // Counters and a stable code only. No image, embedding, path or free-form text reaches the
    // database or the admin view; the dashboard can explain why a window produced no name.
    private static string Diagnostic(string outcome,int referenceCount,int referenceTotal,int usableFrames,int totalFrames) =>
        JsonSerializer.Serialize(new { outcome, referenceCount, referenceTotal, usableFrames, totalFrames }, Importer.Json);

    private async Task<FaceRunResult> RunAsync(Resolved target,FaceWindow w,Settings s,bool live,CancellationToken ct)
    {
        // Operator, TMDB (only explicitly fetched ones), local Jellyfin and legacy references
        // are resolved by the service. This never triggers a TMDB network request; only the
        // already cached TMDB display credits and stored references are read.
        var candidates=await references.CandidatesAsync(target.Media,s,ct);
        var portraits=candidates.SelectMany(c=>c.Portraits).Take(FaceReferenceSources.MaxPortraits).ToArray();
        if (portraits.Length==0) return new([],"{}", Diagnostic("no_references",0,0,0,0));
        var twinGroups=TwinGroupsFor(candidates,store.EffectiveCast(target.Media));
        long end=Math.Min(w.StartMs+Store.WindowMs,target.Media.DurationMs);
        var tiles=await frames.TilesAsync(target.File,w.StartMs,end,s.FaceRamMb,ct);
        bool video=s.FaceFfmpeg && w.AllowVideo;
        if (tiles.Length==0 && !video) return new([],"{}", Diagnostic("no_frames",0,portraits.Length,0,0));
        // Provenance is recorded per actor key, using only source labels. It lets startup remove
        // estimates that were produced from a source which has since been revoked. Only the
        // references actually sent to the worker (after the 64-image distribution) count.
        var usedSources = candidates
            .SelectMany(c => c.Portraits.Select(_ => (c.Key, c.Sources)))
            .GroupBy(x => x.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.SelectMany(x => x.Sources).Distinct(StringComparer.Ordinal)
                .OrderBy(x => x, StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);
        string Provenance(Appearance[] rows) => JsonSerializer.Serialize(rows.Select(a => a.Key).Distinct(StringComparer.Ordinal)
            .Where(usedSources.ContainsKey).ToDictionary(k => k, k => usedSources[k], StringComparer.Ordinal), Importer.Json);
        int threads=live ? 1 : s.CpuThreads;
        double cutoff=Math.Max(w.Threshold,s.FaceThreshold);
        // With no tiles this first checks the portraits, before FFmpeg ever opens the movie.
        var reply=await engine.AnalyzeAsync(portraits,tiles,cutoff,threads,s.FaceRamMb,ct,twinGroups,TwinMargin);
        if (reply.ReferenceCount==0)
            return new([],"{}", Diagnostic("no_usable_references",0,portraits.Length,reply.Frames.Length,reply.Frames.Length));
        var observations=reply.Frames.ToList();
        var source="Lokaler Gesichtsabgleich · Trickplay";
        if (video && observations.Count(o=>o.Usable)<2)
        {
            var samples=new List<FaceFrame>();
            var device=!s.Hardware ? "none" : !OperatingSystem.IsLinux() ? "auto" :
                File.Exists("/dev/dri/renderD"+(128+s.GpuIndex)) ? "vaapi" : "cuda";
            var options=new ScanOptions(encoder.EncoderPath,threads,s.RamMb,device,
                live ? Math.Min(30,s.DutyPercent) : s.DutyPercent,s.GpuIndex);
            foreach (long at in SampleTimes(w.StartMs,end,w.PositionMs))
            {
                if (!ReferenceEquals(s,Plugin.Options)) return new([],"{}", Diagnostic("cancelled",0,portraits.Length,0,0));
                var frame=await frames.StillAsync(target.File,at,options,ct);
                if (frame!=null && frame.AtMs>=w.StartMs && frame.AtMs<end) samples.Add(frame);
            }
            if (samples.Count<2) return new([],"{}", Diagnostic("no_frames",reply.ReferenceCount,portraits.Length,0,0));
            reply=await engine.AnalyzeAsync(portraits,samples.ToArray(),cutoff,threads,s.FaceRamMb,ct,twinGroups,TwinMargin);
            observations=reply.Frames.ToList();
            if (reply.ReferenceCount==0)
                return new([],"{}", Diagnostic("no_usable_references",0,portraits.Length,observations.Count,observations.Count));
            source="Lokaler Gesichtsabgleich · FFmpeg";
        }
        var evidence=Evidence(observations,w.StartMs,end,source,cutoff);
        int usableFrames=observations.Count(o=>o.Usable);
        var outcome=evidence.Length>0 ? "matched" : usableFrames<2 ? "few_observations" : "no_confirmation";
        return new(evidence,Provenance(evidence),
            Diagnostic(outcome,reply.ReferenceCount,portraits.Length,usableFrames,observations.Count));
    }

    public static IEnumerable<long> SampleTimes(long start,long end,long requested)
    {
        if (end-start<1000) yield break;
        // Two pairs: one near the requested position, one in the other half when possible.
        long spacing=Math.Min(3000,(end-start)/4);
        long first=Math.Clamp(requested,start,end-spacing-1);
        long midpoint=start+(end-start)/2;
        // If the first pair crosses the midpoint, using the midpoint again would
        // overlap it. Pick the pair at the start of the window instead.
        long other=first>=midpoint ? start : first+spacing<midpoint ? midpoint : start;
        foreach (long at in new[]{first,first+spacing,other,other+spacing}.Distinct().Order())
            if (at>=start && at<end) yield return at;
    }

    public static Appearance[] Evidence(IEnumerable<Observation> rows,long start,long end,string source,double threshold)
    {
        var observations=rows.Where(f=>f.AtMs>=start && f.AtMs<end).DistinctBy(f=>f.AtMs).OrderBy(f=>f.AtMs).ToArray();
        var result=new List<Appearance>();
        for (int i=0;i<observations.Length;i++)
        {
            var here=observations[i];
            if (!here.Usable) continue;
            foreach (var hit in here.Matches.Where(m=>m.Score>=threshold))
            {
                var before=i>0 ? observations[i-1] : null;
                var after=i+1<observations.Length ? observations[i+1] : null;
                bool Corroborates(Observation? other) => other is {Usable:true}
                    && Math.Abs(here.AtMs-other.AtMs) is >=500 and <=12000
                    && other.Matches.Any(m=>m.Key==hit.Key && m.Score>=threshold);
                if (!Corroborates(before) && !Corroborates(after)) continue;
                // Do not infer uninterrupted presence during large unsampled gaps.
                long left=Math.Max(start,here.AtMs-2500);
                long right=Math.Min(end,here.AtMs+2500);
                if (before!=null) left=Math.Max(left,(before.AtMs+here.AtMs)/2);
                if (after!=null) right=Math.Min(right,(after.AtMs+here.AtMs)/2);
                if (right>left) result.Add(new(left,right,hit.Key,hit.Score,source));
            }
        }
        return result.ToArray();
    }
}
