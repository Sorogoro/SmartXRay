using System.Diagnostics;
using System.Globalization;
using System.Numerics;

namespace SmartXRay.Analysis;

public sealed record ScanOptions(string FfmpegPath, int Threads = 1, int MemoryMiB = 256,
    string Hardware = "none", int DutyPercent = 60, int GpuIndex = 0);

/// <summary>Extracts tiny grayscale images from a bounded local video window or a Jellyfin sprite.</summary>
public static class FrameProbe
{
    private const int Pixels = 9 * 8;
    internal const string Containers = "mov,matroska,webm,mpeg,mpegts,avi,asf,flv,ogg,h264,hevc";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly record struct Sample(long Time, ulong Hash);
    private readonly record struct Output(byte[] Data, string[] Times);

    public static async Task<FrameMark[]> VideoAsync(string path, long startMs, long endMs,
        ScanOptions options, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Validate(startMs, endMs, options);
        var frames = new List<Sample>();
        await ReadVideoAsync(path, startMs, endMs, true, options, frames, ct);

        // On very long GOPs, seek once inside each large gap instead of
        // switching to a full decode. The number of extra seeks is bounded.
        var edges = frames.Select(f => f.Time).Prepend(startMs).Append(endMs).ToArray();
        int seeks = 0;
        for (int i = 1; i < edges.Length && seeks < 3; i++)
        {
            if (edges[i] - edges[i - 1] < 18_000) continue;
            long midpoint = (edges[i] + edges[i - 1]) / 2;
            await ReadVideoAsync(path, midpoint, midpoint + 1000, false, options, frames, ct);
            seeks++;
        }
        return Select(frames.OrderBy(f => f.Time).ToArray());
    }

    internal static void Validate(long startMs, long endMs, ScanOptions options)
    {
        if (startMs < 0 || endMs > 2_678_400_000 || endMs <= startMs || endMs - startMs > 300_000)
            throw new ArgumentOutOfRangeException(nameof(endMs));
        if (!IsFile(options.FfmpegPath) ||
            !Path.GetFileNameWithoutExtension(options.FfmpegPath).Equals("ffmpeg", StringComparison.OrdinalIgnoreCase) ||
            Path.GetExtension(options.FfmpegPath).ToLowerInvariant() is not ("" or ".exe"))
            throw new IOException("Expected an absolute local path to FFmpeg.");
    }

    internal static bool IsFile(string path) => !string.IsNullOrEmpty(path) && Path.IsPathFullyQualified(path)
        && !path.StartsWith(@"\\", StringComparison.Ordinal) && !path.StartsWith("//", StringComparison.Ordinal)
        && File.Exists(path);

    private static async Task ReadVideoAsync(string path, long start, long end, bool keyframes, ScanOptions options,
        List<Sample> samples, CancellationToken ct)
    {
        Output output;
        try
        {
            output = await RunAsync(path, start, end, keyframes, 0, 0, options, ct);
        }
        catch (IOException) when (options.Hardware is "cuda" or "vaapi" or "qsv" or "auto")
        {
            ct.ThrowIfCancellationRequested();
            output = await RunAsync(path, start, end, keyframes, 0, 0, options with { Hardware = "none" }, ct);
        }
        for (int i = 0; i < output.Times.Length; i++)
        {
            if (!double.TryParse(output.Times[i], NumberStyles.Float, Inv, out double t) ||
                !double.IsFinite(t) || t < 0 || t >= (end - start) / 1000d)
                continue;
            var ms = start + (long)Math.Round(t * 1000);
            if (ms < end && Signature(output.Data.AsSpan(i * Pixels, Pixels), 9) is { } hash)
                samples.Add(new Sample(ms, hash));
        }
    }

    internal static async Task<FrameMark[]> SheetAsync(string path, int columns, int rows, long firstMs,
        int intervalMs, ScanOptions options, CancellationToken ct)
    {
        var output = await RunAsync(path, 0, 0, false, columns, rows, options with { Hardware = "none" }, ct);
        if (output.Times.Length != 1) throw new IOException("Invalid Trickplay sheet.");
        var frames = new List<Sample>();
        for (int i = 0; i < columns * rows; i++)
        {
            int offset = (i / columns) * Pixels * columns + i % columns * 9;
            if (Signature(output.Data.AsSpan(offset), columns * 9) is { } hash)
                frames.Add(new Sample(firstMs + (long)intervalMs * i, hash));
        }
        return Select(frames);
    }

    private static ulong? Signature(ReadOnlySpan<byte> pixels, int stride)
    {
        int edges = 0;
        ulong bits = 0;
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                int p = y * stride + x;
                int diff = pixels[p + 1] - pixels[p];
                if (Math.Abs(diff) >= 8) edges++;
                bits = (bits << 1) | (diff > 0 ? 1UL : 0UL);
            }
        }
        return edges >= 12 && BitOperations.PopCount(bits) is >= 8 and <= 56 ? bits : null;
    }

    private static FrameMark[] Select(IReadOnlyList<Sample> frames)
    {
        var marks = new List<FrameMark>();
        long previous = -10_000;
        for (int i = 0; i < frames.Count; i++)
        {
            var sample = frames[i];
            bool cut = i > 0 && BitOperations.PopCount(sample.Hash ^ frames[i - 1].Hash) >= 16;
            long gap = sample.Time - previous;
            if (gap >= 10_000 || (gap >= 2_000 && (cut || i == frames.Count - 1)))
            {
                marks.Add(new FrameMark(sample.Time, sample.Hash.ToString("x16", Inv)));
                previous = sample.Time;
            }
        }
        return marks.ToArray();
    }

    private static async Task<Output> RunAsync(string path, long start, long end, bool keyframes,
        int columns, int rows, ScanOptions options, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!IsFile(path)) throw new IOException("Expected a local media file.");
        bool sheet = columns != 0;
        int maxFrames = keyframes ? (int)((end - start) / 1000) + 2 : 1;
        int imageSize = sheet ? checked(Pixels * columns * rows) : Pixels;
        string threads = Math.Clamp(options.Threads, 1, 16).ToString(Inv);
        long budget = Math.Clamp(options.MemoryMiB, 64, 4096) * 1024L * 1024;
        var command = new ProcessStartInfo(options.FfmpegPath)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        command.Environment.Remove("FFREPORT");
        foreach (var key in command.Environment.Keys.Where(k =>
            k.Contains("TOKEN", StringComparison.OrdinalIgnoreCase) || k.Contains("XRAY", StringComparison.OrdinalIgnoreCase)).ToArray())
            command.Environment.Remove(key);
        void Add(params string[] args)
        {
            foreach (string arg in args) command.ArgumentList.Add(arg);
        }
        Add("-nostdin", "-v", "quiet", "-max_alloc", Math.Min(budget, 268435456).ToString(Inv),
            "-threads", threads, "-filter_threads", threads, "-protocol_whitelist", "file",
            "-format_whitelist", sheet ? "image2,jpeg_pipe" : Containers);
        if (sheet)
        {
            Add("-f", "image2", "-pattern_type", "none");
        }
        else
        {
            if (options.Hardware is "cuda" or "vaapi" or "qsv" or "auto")
            {
                Add("-hwaccel", options.Hardware);
                int index = Math.Clamp(options.GpuIndex, 0, 15);
                if (options.Hardware == "cuda") Add("-hwaccel_device", index.ToString(Inv));
                if (options.Hardware == "vaapi") Add("-hwaccel_device", "/dev/dri/renderD" + (128 + index).ToString(Inv));
            }
            if (keyframes) Add("-skip_frame", "nokey");
            Add("-ss", (start / 1000d).ToString("F3", Inv), "-t", ((end - start) / 1000d).ToString("F3", Inv));
        }
        var filter = keyframes ? @"select=isnan(prev_selected_t)+gte(t-prev_selected_t\,1)," : "";
        filter += FormattableString.Invariant($"scale={9 * Math.Max(1, columns)}:{8 * Math.Max(1, rows)}:flags=area,format=gray");
        Add("-i", "file:" + path, "-an", "-sn", "-dn", "-map", "0:V:0", "-vf", filter,
            "-fps_mode", "passthrough", "-frames:v", maxFrames.ToString(Inv), "-threads", "1",
            "-stats_enc_pre", "pipe:2", "-stats_enc_pre_fmt", "{t}", "-f", "rawvideo", "pipe:1");

        var data = new byte[maxFrames * imageSize + 1];
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        var timer = Stopwatch.StartNew();
        using var process = Process.Start(command) ?? throw new IOException("Cannot start FFmpeg.");
        try
        {
            var token = timeout.Token;
            var bytes = process.StandardOutput.BaseStream.ReadAtLeastAsync(data, data.Length, false, token).AsTask();
            var stats = process.StandardError.ReadToEndAsync(token);
            var exited = process.WaitForExitAsync(token);
            while (!exited.IsCompleted)
            {
                await Task.WhenAny(exited, Task.Delay(100, token));
                token.ThrowIfCancellationRequested();
                if (exited.IsCompleted) break;
                try
                {
                    process.Refresh();
                    if (!process.HasExited && process.WorkingSet64 > budget)
                        throw new IOException("FFmpeg working-set budget exceeded.");
                }
                catch (InvalidOperationException) when (process.HasExited)
                {
                    break;
                }
            }
            await exited;
            var times = (await stats).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if ((await bytes) != times.Length * imageSize || process.ExitCode != 0)
                throw new IOException("FFmpeg could not decode the requested sample.");
            int duty = Math.Clamp(options.DutyPercent, 1, 100);
            await Task.Delay(TimeSpan.FromMilliseconds(timer.Elapsed.TotalMilliseconds * (100 - duty) / duty), ct);
            return new Output(data, times);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new IOException("FFmpeg timeout.");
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
