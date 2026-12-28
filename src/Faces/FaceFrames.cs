using System.Diagnostics;
using System.Globalization;
using System.Text;
using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Trickplay;
using SmartXRay.Analysis;

namespace SmartXRay.Faces;

/// <summary>Either a local Jellyfin JPEG sprite and row-major cell or one inline JPEG.</summary>
public sealed record FaceFrame(long AtMs, string? Path = null, int Columns = 0, int Rows = 0,
    int Index = 0, string? Jpeg = null);

/// <summary>Provides samples for one requested playback window. Never generates Trickplay.</summary>
public sealed class FaceFrames(ITrickplayManager trickplay, ILibraryManager library)
{
    private const int MaxSamples = 12;
    private const int MaxJpegBytes = 1024 * 1024;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public async Task<FaceFrame[]> TilesAsync(Video file, long startMs, long endMs, int memoryMb, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (startMs < 0 || endMs <= startMs || endMs - startMs > 60_000)
            throw new ArgumentOutOfRangeException(nameof(endMs));
        if (file.IsShortcut || !FrameProbe.IsFile(file.Path) || file.RunTimeTicks is not > 0) return [];
        long duration = file.RunTimeTicks.Value / TimeSpan.TicksPerMillisecond;
        endMs = Math.Min(endMs, duration);
        if (startMs >= endMs) return [];

        try
        {
            long budget = Math.Clamp(memoryMb / 5, 8, 96) * 1024L * 1024;
            var choices = await trickplay.GetTrickplayResolutions(file.Id).WaitAsync(ct);
            var resolutions = choices.Values.Where(x => Usable(x, duration, budget))
                .OrderBy(x => Math.Abs(x.Width - 480)).ThenBy(x => x.Interval).Take(3);
            var modified = File.GetLastWriteTimeUtc(file.Path);
            foreach (var info in resolutions)
            {
                var tiles = new List<FaceFrame>();
                int perSheet = info.TileWidth * info.TileHeight;
                bool withMedia = library.GetLibraryOptions(file).SaveTrickplayWithMedia;
                // Resolve once per sprite. The Jellyfin tile-path call itself queries the DB.
                int previous = -1;
                string? path = null;
                foreach (var (index, time) in Positions(info, startMs, endMs))
                {
                    ct.ThrowIfCancellationRequested();
                    int sheet = index / perSheet;
                    if (sheet != previous)
                    {
                        previous = sheet;
                        path = await SheetAsync(file, info.Width, sheet, withMedia, modified, ct)
                            ?? await SheetAsync(file, info.Width, sheet, !withMedia, modified, ct);
                    }
                    if (path != null)
                        tiles.Add(new(time, path, info.TileWidth, info.TileHeight, index % perSheet));
                }
                if (tiles.Count != 0) return tiles.ToArray();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // Metadata or the sprite may have disappeared while Jellyfin was refreshing it.
        }
        return [];
    }

    // Two independent Trickplay observations must lie 0.5-12 s apart to confirm a hit. A gallery
    // whose tile interval exceeds 12 s can never satisfy that rule, so it is not used for
    // confirmation: the optional FFmpeg fallback (with its denser sampling) can still run.
    private const int MaxConfirmableIntervalMs = 12_000;

    private static bool Usable(TrickplayInfo info, long duration, long budget) =>
        info is { Width: >= 72 and <= 1280, Height: >= 72 and <= 1280,
            TileWidth: >= 1 and <= 64, TileHeight: >= 1 and <= 64, Interval: >= 500 and <= MaxConfirmableIntervalMs,
            ThumbnailCount: > 0 }
        && Math.Max(info.Width, info.Height) >= 128
        && Math.Abs((long)info.ThumbnailCount * info.Interval - duration) <= 2L * info.Interval
        && info.Width * info.TileWidth <= 16384 && info.Height * info.TileHeight <= 16384
        && (long)info.Width * info.Height * info.TileWidth * info.TileHeight * 3 <= budget;

    private static IEnumerable<(int Index, long Time)> Positions(TrickplayInfo info, long start, long end)
    {
        // Jellyfin 12.4 uses FFmpeg's fps filter with default rounding. For CFR the
        // selected input image is just before each interval midpoint, not its start.
        // This is an estimate, especially for keyframe-only or variable-rate previews.
        int step = info.Interval;
        long midpoint = step / 2;
        long first = Math.Max(0, (start - midpoint + step - 1) / step);
        long limit = Math.Min(info.ThumbnailCount, (end - midpoint + step - 1) / step);
        long count = limit - first;
        int samples = (int)Math.Min(count, MaxSamples);
        for (int i = 0; i < samples; i++)
        {
            int index = (int)(first + (2 * i + 1) * count / (2 * samples));
            yield return (index, index * (long)step + midpoint);
        }
    }

    private async Task<string?> SheetAsync(Video file, int width, int index, bool local, DateTime modified, CancellationToken ct)
    {
        var path = await trickplay.GetTrickplayTilePathAsync(file, width, index, local).WaitAsync(ct);
        if (!FrameProbe.IsFile(path) || Path.GetExtension(path).ToLowerInvariant() is not (".jpg" or ".jpeg")) return null;
        var image = new FileInfo(path);
        if (image.LinkTarget != null || image.Length is < 4 or > 16 * 1024 * 1024 || image.LastWriteTimeUtc < modified) return null;
        return image.FullName;
    }

    /// <summary>Seek to a single frame on demand. No temporary file or network demuxer.</summary>
    public async Task<FaceFrame?> StillAsync(Video file, long atMs, ScanOptions options, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (file.IsShortcut || !FrameProbe.IsFile(file.Path) || file.RunTimeTicks is not > 0) return null;
        long duration = file.RunTimeTicks.Value / TimeSpan.TicksPerMillisecond;
        if (atMs < 0 || atMs >= duration) throw new ArgumentOutOfRangeException(nameof(atMs));
        FrameProbe.Validate(atMs, atMs + 1, options);
        var frame = await ExtractAsync(file.Path, atMs, duration, options, ct);
        if (frame == null && options.Hardware is "cuda" or "vaapi" or "qsv" or "auto")
            return await ExtractAsync(file.Path, atMs, duration, options with { Hardware = "none" }, ct);
        return frame;
    }

    private static async Task<FaceFrame?> ExtractAsync(string path, long atMs, long duration, ScanOptions options, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var command = new ProcessStartInfo(options.FfmpegPath)
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
        };
        command.Environment.Clear();
        foreach (var key in new[] { "SystemRoot", "WINDIR", "LIBVA_DRIVER_NAME", "LIBVA_DRIVERS_PATH",
                     "CUDA_VISIBLE_DEVICES", "NVIDIA_VISIBLE_DEVICES", "XDG_RUNTIME_DIR", "LD_LIBRARY_PATH" })
            if (Environment.GetEnvironmentVariable(key) is { } value) command.Environment[key] = value;
        void Add(params string[] args)
        {
            foreach (var arg in args) command.ArgumentList.Add(arg);
        }
        long budget = Math.Clamp(options.MemoryMiB, 64, 2048) * 1024L * 1024;
        var threads = Math.Clamp(options.Threads, 1, 8).ToString(Inv);
        Add("-nostdin", "-v", "quiet", "-max_alloc", Math.Min(budget, 268435456).ToString(Inv),
            "-threads", threads, "-filter_threads", threads, "-protocol_whitelist", "file",
            "-format_whitelist", FrameProbe.Containers);
        if (options.Hardware is "cuda" or "vaapi" or "qsv" or "auto")
        {
            Add("-hwaccel", options.Hardware);
            int index = Math.Clamp(options.GpuIndex, 0, 7);
            if (options.Hardware == "cuda") Add("-hwaccel_device", index.ToString(Inv));
            if (options.Hardware == "vaapi") Add("-hwaccel_device", "/dev/dri/renderD" + (128 + index).ToString(Inv));
        }
        Add("-ss", (atMs / 1000d).ToString("F3", Inv), "-t", "1", "-i", "file:" + path,
            "-map", "0:V:0", "-an", "-sn", "-dn", "-vf",
            "scale=w='min(iw,640)':h='min(ih,640)':force_original_aspect_ratio=decrease:force_divisible_by=2:flags=area,format=yuvj420p",
            "-fps_mode", "passthrough", "-frames:v", "1", "-threads", "1", "-enc_time_base:v", "filter",
            "-stats_enc_pre", "pipe:2", "-stats_enc_pre_fmt", "{t}", "-c:v", "mjpeg", "-q:v", "3",
            "-f", "image2pipe", "pipe:1");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        var watch = Stopwatch.StartNew();
        using var process = Process.Start(command) ?? throw new IOException("Cannot start FFmpeg.");
        try
        {
            var token = timeout.Token;
            var data = new byte[MaxJpegBytes + 1];
            var stats = new byte[128];
            var bytes = process.StandardOutput.BaseStream.ReadAtLeastAsync(data, data.Length, false, token).AsTask();
            var times = process.StandardError.BaseStream.ReadAtLeastAsync(stats, stats.Length, false, token).AsTask();
            var exited = process.WaitForExitAsync(token);
            while (!exited.IsCompleted)
            {
                await Task.WhenAny(exited, Task.Delay(100, token));
                token.ThrowIfCancellationRequested();
                if (exited.IsCompleted) break;
                if (bytes.IsCompletedSuccessfully && bytes.Result == data.Length ||
                    times.IsCompletedSuccessfully && times.Result == stats.Length) return null;
                try
                {
                    process.Refresh();
                    if (!process.HasExited && process.WorkingSet64 > budget)
                        throw new IOException("FFmpeg working-set budget exceeded.");
                }
                catch (InvalidOperationException) when (process.HasExited) { break; }
            }
            await exited;
            int size = await bytes;
            int length = await times;
            if (process.ExitCode != 0 || size is < 4 or > MaxJpegBytes || length == stats.Length ||
                data[0] != 255 || data[1] != 216 || data[size-2] != 255 || data[size-1] != 217 ||
                !double.TryParse(Encoding.ASCII.GetString(stats, 0, length), NumberStyles.Float, Inv, out double delta) ||
                !double.IsFinite(delta) || delta is < 0 or >= 1) return null;
            long actual = atMs + (long)Math.Round(delta * 1000);
            if (actual >= duration) return null;
            int duty = Math.Clamp(options.DutyPercent, 10, 100);
            await Task.Delay(TimeSpan.FromMilliseconds(watch.Elapsed.TotalMilliseconds * (100 - duty) / duty), ct);
            return new(actual, Jpeg: Convert.ToBase64String(data, 0, size));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new IOException("FFmpeg still timeout.");
        }
        finally
        {
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) when (process.HasExited) { }
                await process.WaitForExitAsync(CancellationToken.None);
            }
        }
    }
}
