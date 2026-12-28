using System.Threading.Channels;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartXRay.Analysis;
using SmartXRay.Faces;

namespace SmartXRay;

public sealed class Worker(Store store, Catalog catalog, Central central, ISessionManager sessions, FaceRecognition faces,
    IMediaEncoder encoder, FrameSampler sampler, IApplicationPaths paths, ILogger<Worker> log, Tmdb tmdb) : BackgroundService
{
    private readonly Channel<(PlaybackProgressEventArgs Info,bool Start)> _starts = Channel.CreateBounded<(PlaybackProgressEventArgs,bool)>(
        new BoundedChannelOptions(128) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    private void OnStart(object? sender, PlaybackProgressEventArgs e)
    {
        if (Plugin.Options.Enabled) _starts.Writer.TryWrite((e,true));
    }

    private void OnProgress(object? sender,PlaybackProgressEventArgs e)
    {
        if (Plugin.Options is {Enabled:true,FaceRecognition:true} && !e.IsPaused && !e.IsAutomated &&
            e.PlaybackPositionTicks.HasValue) _starts.Writer.TryWrite((e,false));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        sessions.PlaybackStart += OnStart;
        sessions.PlaybackProgress += OnProgress;
        // A revoked written-permission attestation takes effect only after a restart because
        // it lives in the process environment. Drop old TMDB-extra estimates in that case;
        // admin settings changes already reset faces while the process is running.
        // The display cache may only feed TMDB-only candidates while display enrichment is on.
        // The face-reference gate must also be fully open for those extras. Extra hits from the
        // display cache are never valid when either gate is closed.
        bool tmdbFaceGate = Plugin.Options.FaceTmdbReferences && FaceReferenceSources.TmdbPermitted() && tmdb.Configured;
        if (!Plugin.Options.Tmdb || !tmdbFaceGate) store.DiscardTmdbExtraFaces();
        // The environment attestation can only be revoked across a restart. Remove completed
        // estimates whose recorded reference sources are no longer allowed before serving them.
        faces.PurgeDisabledSources();
        faces.Maintenance(force: true);
        var lastWindow = new Dictionary<Guid,long>();
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                Job? job = null;
                try
                {
                    faces.Reap(Plugin.Options is {Enabled:true,FaceRecognition:true});
                    faces.Maintenance();
                    tmdb.Maintenance();
                    if (Plugin.Options.Enabled)
                    {
                        while (_starts.Reader.TryRead(out var message))
                        {
                            var e=message.Info;
                            if (e.Item is not MediaBrowser.Controller.Entities.Video title) continue;
                            long position=(e.PlaybackPositionTicks ?? 0)/TimeSpan.TicksPerMillisecond;
                            long window=position/Store.WindowMs;
                            if (!message.Start && lastWindow.TryGetValue(title.Id,out var last) && last==window) continue;
                            var file = Guid.TryParse(e.MediaSourceId,out var id) && id != title.Id
                                ? title.GetAlternateVersion(id) : title;
                            if (file==null || !e.Users.Any(user=>catalog.CanPlay(user.Id,file.Id))) continue;
                            var target=catalog.Internal(file.Id,message.Start);
                            // Automated sessions must not trigger local image analysis.
                            if (target!=null && Plugin.Options.FaceRecognition && !e.IsAutomated)
                            {
                                if (lastWindow.Count>=256) lastWindow.Clear();
                                lastWindow[title.Id]=window;
                                faces.Request(target,position,false);
                            }
                        }
                        var active = catalog.Active();
                        job = store.Next(active);
                        if (job != null) await ProcessAsync(job, active.Length > 0, stoppingToken);
                        job=null;
                        if (await faces.StepAsync(active,stoppingToken))
                        {
                            await Task.Delay(250,stoppingToken);
                            continue;
                        }
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    // HTTP errors may contain URLs. Do not copy their payloads or paths to the logs.
                    log.LogWarning("Smart X-Ray job {Id} failed ({Type})",job?.Id,ex.GetType().Name);
                    if (job != null)
                    {
                        if (job.Attempts < 5) store.End(job, 30 << job.Attempts, failure:true);
                        else store.End(job,negative:true);
                    }
                }
                await Task.Delay(job != null ? 200 : 2000,stoppingToken);
            }
        }
        finally
        {
            sessions.PlaybackStart -= OnStart;
            sessions.PlaybackProgress -= OnProgress;
            faces.Reap(false);
        }
    }

    private async Task ProcessAsync(Job j, bool streaming, CancellationToken ct)
    {
        var s = Plugin.Options;
        var target = catalog.Internal(Guid.Parse(j.Id),false);
        if (target == null || target.Media.Fingerprint != j.Fingerprint) { store.End(j); return; }
        try
        {
            // Display-only enrichment. Tmdb catches its own failures; never let TMDB fail this job.
            await tmdb.EnsureAsync(target.Media.TmdbKey, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            log.LogWarning("Smart X-Ray TMDB request failed ({Type})", ex.GetType().Name);
        }
        var m = target.Media;
        var plan = store.PlanFor(j.Id);
        if (plan != null)
        {
            if (!s.LocalAnalysis || (plan.Value.Origin == "remote" && !s.Remote) ||
                (plan.Value.Origin == "sidecar" && !s.Sidecars)) { store.End(j, 60); return; }
            if (streaming && s.Throttle) { store.End(j,15); return; }
            var device = !s.Hardware ? "none" : !OperatingSystem.IsLinux() ? "auto" :
                File.Exists("/dev/dri/renderD" + (128 + s.GpuIndex)) ? "vaapi" : "cuda";
            var end = Math.Min(j.Cursor + 60_000,m.DurationMs);
            var options = new ScanOptions(encoder.EncoderPath,s.CpuThreads,s.RamMb,device,s.DutyPercent,s.GpuIndex);
            var marks = plan.Value.Marks;
            if (j.Cursor < end)
            {
                var chunk = await sampler.SampleAsync(target.File,j.Cursor,end,options,ct);
                marks = [..marks,..chunk];
                Importer.Check(marks.Length <= 20000);
                store.Checkpoint(m,end,marks,j);
                if (end < m.DurationMs) return;
            }
            var doc = plan.Value.Doc;
            var maps = Alignment.Match(doc.Anchors!,marks,ct);
            var result = Project(doc,m.DurationMs,marks,maps,ct);
            if (result.Scenes.Length > 0)
                store.Save(m,result,plan.Value.Origin,maps,j);
            else store.End(j,negative:true);
            return;
        }
        var origin = store.Origin(m.Id);
        if (origin == "admin") { store.End(j); return; }

        if (s.Sidecars && !target.File.IsShortcut && Path.IsPathFullyQualified(target.File.Path))
        {
            foreach (var path in new[] { Path.ChangeExtension(target.File.Path,".smartxray.json"),
                Path.ChangeExtension(target.File.Path,".xray.json"), Path.Combine(paths.DataPath,"xray","results",m.Id+".json") })
            {
                var f = new FileInfo(path);
                if (!f.Exists || f.LinkTarget != null || f.Length > Importer.Limit) continue;
                try
                {
                    var stamp = $"{f.Name}:{f.Length}:{f.LastWriteTimeUtc.Ticks}";
                    if (origin == "sidecar" && store.Unchanged(m.Id,stamp)) { store.End(j); return; }
                    await using var stream = f.OpenRead();
                    var doc = Importer.Parse(await Payload.ReadAsync(stream,ct),m);
                    if (!doc.RequireSync) { store.Save(m,doc,"sidecar",job:j,stamp:stamp); return; }
                    if (s.LocalAnalysis && (j.RemoteAfter <= Store.Now || origin == "remote")) { store.Plan(m,doc,"sidecar",j,stamp); return; }
                }
                catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException)
                {
                    log.LogWarning("Unusable sidecar for {ItemId}",m.Id);
                }
            }
        }

        if (origin is "sidecar" or "sibling" || !s.LocalAnalysis || j.RemoteAfter > Store.Now) { store.End(j); return; }
        if (origin == null && store.Sibling(m) is { } sibling)
        {
            var credits = sibling.People.Select(c => c with {
                ImageId=m.Cast.FirstOrDefault(p=>p.Name==c.Name)?.ImageId, CharacterImage=false
            }).ToArray();
            store.Plan(m,sibling with { People = credits },"sibling",j);
            return;
        }
        if (!s.Remote || !central.Ready || m.Identities.Length == 0) { store.End(j); return; }
        var response = await central.GetAsync(m,s.RequestsPerMinute,ct);
        if (response.DelaySeconds > 0) store.End(j,response.DelaySeconds);
        else if (response.Data != null)
        {
            var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(response.Data,Importer.Json)));
            if (origin == "remote" && store.Unchanged(m.Id,digest))
            {
                store.Revalidated(m.Id);
                store.End(j);
            }
            else store.Plan(m,response.Data,"remote",j,digest);
        }
        else store.End(j,negative:true);
    }

    public static Timeline Project(Timeline doc,long duration,FrameMark[] local,SpanMap[] maps,CancellationToken ct=default)
    {
        var events = new List<Appearance>();
        foreach (var map in maps)
        {
            ct.ThrowIfCancellationRequested();
            foreach (var a in doc.Scenes)
            {
                if (a.StartMs >= map.ToMs) break;
                if (a.EndMs <= map.FromMs) continue;
                var start = map.Map(Math.Max(map.FromMs,a.StartMs));
                var end = map.Map(Math.Min(map.ToMs,a.EndMs));
                if (start >= end || end > duration) continue;
                events.Add(a with { StartMs=start, EndMs=end, Confidence=Math.Min(a.Confidence,map.Confidence),
                    Source=(a.Source ?? doc.Source)+" · Bildabgleich" });
                Importer.Check(events.Count <= 50000);
            }
        }
        return doc with { DurationMs=duration, Scenes=events.ToArray(), Anchors=local, RequireSync=false };
    }
}
