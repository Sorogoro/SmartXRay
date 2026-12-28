using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using Microsoft.Extensions.Logging;
using SmartXRay.Analysis;

namespace SmartXRay.Faces;

public sealed class FaceRecognition(FaceEngine engine,FaceFrames frames,Store store,Catalog catalog,
    ILibraryManager library,IApplicationPaths paths,IMediaEncoder encoder,ILogger<FaceRecognition> log)
{
    private long _lastLiveWindow;
    public bool Ready => engine.Ready;

    private IEnumerable<Portrait> Portraits(Media m)
    {
        // A face alone cannot decide which of several characters the actor is playing.
        var candidates=m.Cast.Where(c=>c.ImageId!=null).GroupBy(c=>c.ImageId).Where(g=>g.Count()==1);
        foreach (var group in candidates.Take(64))
        {
            var c=group.Single();
            if (!Guid.TryParse(c.ImageId,out var id)) continue;
            var path=Path.Combine(paths.DataPath,"smart-xray","portraits",id.ToString("N")+".jpg");
            if (!File.Exists(path)) path=library.GetItemById<Person>(id)?.PrimaryImagePath;
            if (string.IsNullOrEmpty(path) || !FrameProbe.IsFile(path)) continue;
            var info=new FileInfo(path);
            if (info.LinkTarget==null && info.Length is > 0 and <= 8388608)
                yield return new(c.Key,info.FullName);
        }
    }

    public FaceRequest Request(Resolved target,long position,bool manual)
    {
        var s=Plugin.Options;
        if (!s.Enabled || !s.FaceRecognition || !s.Valid() || target.Ambiguous || target.File.IsShortcut ||
            target.Media.Cast.Length==0 || !Ready || store.HasTimeline(target.Media.Id) ||
            !FrameProbe.IsFile(target.File.Path)) return FaceRequest.Unavailable;
        if (manual && !Portraits(target.Media).Any()) return FaceRequest.Unavailable;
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
            var evidence=await RunAsync(target,w,s,live,ct);
            if (!ReferenceEquals(s,Plugin.Options) || !Plugin.Options.FaceRecognition)
            {
                store.DropFace(w);
                return true;
            }
            store.CompleteFace(w,target.Media,evidence);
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

    private async Task<Appearance[]> RunAsync(Resolved target,FaceWindow w,Settings s,bool live,CancellationToken ct)
    {
        var portraits=Portraits(target.Media).Take(32).ToArray();
        if (portraits.Length==0) return [];
        long end=Math.Min(w.StartMs+Store.WindowMs,target.Media.DurationMs);
        var tiles=await frames.TilesAsync(target.File,w.StartMs,end,s.FaceRamMb,ct);
        bool video=s.FaceFfmpeg && w.AllowVideo;
        if (tiles.Length==0 && !video) return [];
        int threads=live ? 1 : s.CpuThreads;
        double cutoff=Math.Max(w.Threshold,s.FaceThreshold);
        // With no tiles this first checks the portraits, before FFmpeg ever opens the movie.
        var reply=await engine.AnalyzeAsync(portraits,tiles,cutoff,threads,s.FaceRamMb,ct);
        if (reply.ReferenceCount==0) return [];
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
                if (!ReferenceEquals(s,Plugin.Options)) return [];
                var frame=await frames.StillAsync(target.File,at,options,ct);
                if (frame!=null && frame.AtMs>=w.StartMs && frame.AtMs<end) samples.Add(frame);
            }
            if (samples.Count<2) return [];
            reply=await engine.AnalyzeAsync(portraits,samples.ToArray(),cutoff,threads,s.FaceRamMb,ct);
            observations=reply.Frames.ToList();
            source="Lokaler Gesichtsabgleich · FFmpeg";
        }
        return Evidence(observations,w.StartMs,end,source,cutoff);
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
