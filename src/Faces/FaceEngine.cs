using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace SmartXRay.Faces;

public sealed record Portrait(string Key,string Path);
public sealed record FaceMatch(string Key,double Score);
public sealed record Observation(long AtMs,bool Usable,FaceMatch[] Matches);
public sealed record FaceReply(bool Ok,int ReferenceCount,Observation[] Frames);

/// <summary>Single-consumer local transport. Only the background worker starts the child.</summary>
public sealed class FaceEngine(string home,string script) : IDisposable
{
    public const int MaxPortraits=64;
    public const int MaxActors=64;
    public const int MaxFrames=16;
    public const int MaxMatches=8;
    private readonly string _python = Path.Combine(home,"venv",OperatingSystem.IsWindows() ? "Scripts/python.exe" : "bin/python");
    private readonly string _models = Path.Combine(home,"models");
    private Process? _process;
    private (int Threads,int Mb) _limits;
    private long _lastUsed;
    private static readonly UTF8Encoding Utf8 = new(false,true);

    public static FaceEngine FromEnvironment() => new(
        Environment.GetEnvironmentVariable("SMARTXRAY_FACE_HOME") ?? "/opt/smart-xray/face",
        Path.Combine(Path.GetDirectoryName(typeof(FaceEngine).Assembly.Location)!,"face-worker","worker.py"));

    private static bool ValidActorKey(string? key) =>
        !string.IsNullOrEmpty(key) && key.Length<=80 &&
        key.All(c=>char.IsAsciiLetterOrDigit(c)||c is '_' or '-');

    /// <summary>Request rules shared by the transport and its offline tests.</summary>
    public static void ValidateRequest(Portrait[] portraits,FaceFrame[] frames,double threshold,
        int threads,int mb,string[][]? twinGroups=null,double twinMargin=.15)
    {
        // Several reference images may share an actor key, but at most 64 actors
        // and 64 images may enter one analysis. Invalid keys never reach the worker.
        Importer.Check(portraits is {Length:>0 and <=MaxPortraits}
            && frames is {Length:<=MaxFrames}
            && threshold is >=.5 and <=.85 && threads is >=1 and <=8 && mb is >=256 and <=2048);
        var actors=new HashSet<string>(StringComparer.Ordinal);
        foreach (var portrait in portraits)
        {
            Importer.Check(portrait is {Key:not null} && ValidActorKey(portrait.Key));
            actors.Add(portrait.Key!);
        }
        Importer.Check(actors.Count<=MaxActors);
        Importer.Check(twinMargin is >=.10 and <=1);
        if (twinGroups is {Length:>0})
        {
            Importer.Check(twinGroups.Length<=MaxActors/2);
            var grouped=new HashSet<string>(StringComparer.Ordinal);
            foreach (var group in twinGroups)
            {
                Importer.Check(group is {Length:>=2 and <=MaxActors});
                foreach (var key in group)
                    Importer.Check(key != null && actors.Contains(key) && grouped.Add(key));
            }
        }
    }

    /// <summary>Checks a reply against its request; returns it unchanged on success.</summary>
    public static FaceReply ValidateReply(FaceReply? answer,Portrait[] portraits,FaceFrame[] frames,
        double threshold)
    {
        Importer.Check(answer is {Ok:true,Frames:not null} && answer.ReferenceCount>=0 &&
            answer.ReferenceCount<=portraits.Length && answer.Frames.Length==frames.Length);
        var actors=new HashSet<string>(StringComparer.Ordinal);
        foreach (var portrait in portraits)
            if (portrait?.Key is { } key) actors.Add(key);
        for (int i=0;i<frames.Length;i++)
        {
            var f=answer.Frames[i];
            Importer.Check(f!=null && f.AtMs==frames[i].AtMs && f.Matches is {Length:<=MaxMatches}
                && f.Matches.All(x=>x!=null && x.Key!=null && double.IsFinite(x.Score)
                    && x.Score>=threshold && x.Score<=1 && actors.Contains(x.Key)));
        }
        return answer;
    }

    public bool Ready => Path.IsPathFullyQualified(home) && Path.IsPathFullyQualified(script) &&
        File.Exists(_python) && File.Exists(script) &&
        File.Exists(Path.Combine(_models,"face_detection_yunet_2023mar.onnx")) &&
        File.Exists(Path.Combine(_models,"face_recognition_sface_2021dec.onnx"));

    public void Reap(bool enabled)
    {
        if (_process != null && (!enabled || _process.HasExited || Environment.TickCount64-_lastUsed>90_000)) Dispose();
    }

    private Process Start(int threads,int mb)
    {
        if (!Ready) throw new FileNotFoundException("Missing local face worker.");
        var start=new ProcessStartInfo(_python) {
            UseShellExecute=false, CreateNoWindow=true, WorkingDirectory=home,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardInputEncoding=Utf8, StandardOutputEncoding=Utf8
        };
        start.Environment.Clear();
        foreach (var key in new[] {"SystemRoot","WINDIR","TEMP","TMP","TMPDIR"})
            if (Environment.GetEnvironmentVariable(key) is { } v) start.Environment[key]=v;
        foreach (var arg in new[] {"-I","-B","-u",script,"--models",_models,"--threads",
                     threads.ToString(CultureInfo.InvariantCulture),"--memory-mb",mb.ToString(CultureInfo.InvariantCulture)})
            start.ArgumentList.Add(arg);
        _limits=(threads,mb);
        var p=Process.Start(start) ?? throw new IOException("Face worker unavailable.");
        _process=p;
        p.BeginErrorReadLine(); // Drain without logging local filenames.
        try { p.PriorityClass=ProcessPriorityClass.BelowNormal; }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { }
        return p;
    }

    public async Task<FaceReply> AnalyzeAsync(Portrait[] portraits, FaceFrame[] frames,double threshold,
        int threads,int mb,CancellationToken cancel,string[][]? twinGroups=null,double twinMargin=.15)
    {
        cancel.ThrowIfCancellationRequested();
        ValidateRequest(portraits,frames,threshold,threads,mb,twinGroups,twinMargin);
        using var timer=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timer.CancelAfter(TimeSpan.FromSeconds(45));
        try
        {
            if (_process?.HasExited==true || _limits!=(threads,mb)) Dispose();
            var process=_process ?? Start(threads,mb);
            var input=JsonSerializer.Serialize(new {portraits,frames,threshold,margin=.10,
                twinGroups=twinGroups ?? [],twinMargin},Importer.Json);
            Importer.Check(input.Length<16*1024*1024);
            var ct=timer.Token;
            using var onTimeout=ct.Register(()=>Stop(process));
            await process.StandardInput.WriteLineAsync(input.AsMemory(),ct);
            await process.StandardInput.FlushAsync(ct);
            var pending=process.StandardOutput.ReadLineAsync(ct).AsTask();
            while (!pending.IsCompleted)
            {
                await Task.WhenAny(pending,Task.Delay(100,ct));
                ct.ThrowIfCancellationRequested();
                process.Refresh();
                if (!process.HasExited && process.WorkingSet64>mb*1048576L)
                    throw new IOException("Face worker exceeded RAM budget.");
            }
            var line=await pending;
            Importer.Check(line is {Length: > 0 and <= 65536});
            var answer=ValidateReply(JsonSerializer.Deserialize<FaceReply>(line,Importer.Json),
                portraits,frames,threshold);
            _lastUsed=Environment.TickCount64;
            return answer;
        }
        catch
        {
            Dispose();
            cancel.ThrowIfCancellationRequested();
            throw;
        }
    }

    private static void Stop(Process p)
    {
        try { if (!p.HasExited) p.Kill(entireProcessTree:true); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    public void Dispose()
    {
        var p=Interlocked.Exchange(ref _process,null);
        if (p==null) return;
        Stop(p);
        p.Dispose();
    }
}
