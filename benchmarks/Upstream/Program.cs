// SPDX-License-Identifier: GPL-3.0-only
// Isolated upstream benchmark. Linked sources from jobinlawrance/jellyfin-xray
// are compiled only into this benchmark, never into Smart X-Ray.
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Jellyfin.Plugin.XRay.Analysis;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using XRay.Core.Clustering;
using XRay.Core.Faces;
using XRay.Core.Imaging;
using XRay.Core.Labelling;
using XRay.Core.Media;
using XRay.Core.Models;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is ["--video", var path, var ffmpeg, var ffprobe])
{
    await CompareVideoAsync(Path.GetFullPath(path), Path.GetFullPath(ffmpeg), Path.GetFullPath(ffprobe));
    return;
}
if (args.Length != 1 || Directory.Exists(args[0]))
    throw new ArgumentException("Supply a new directory to contain the synthetic fixture.");
var dir = Directory.CreateDirectory(args[0]).FullName;
var item = new BaseItem(Guid.NewGuid(), Path.Combine(dir, "movie.mp4"));
File.WriteAllBytes(item.Path, [0]);
File.SetLastWriteTimeUtc(item.Path, DateTime.UnixEpoch);
var store = new ResultStore(new Paths(dir), NullLogger<ResultStore>.Instance);
var persons = Enumerable.Range(0, 10).ToArray();
var times = Enumerable.Range(0, 240).Select(i => new TimeRange(i * 30, (i + 1) * 30)).ToArray();
var fixture = new XRayDocument
{
    GeneratedAt = DateTimeOffset.UnixEpoch,
    Media = MediaFingerprint.Of(item.Path),
    Duration = 7200,
    Scenes = times,
    People = persons.Select(i => new XRayPerson(i, $"Actor {i}", $"Role {i}", null, null)).ToList(),
    Clusters = persons.Select(i => new XRayCluster(i, i, 0.95, 0.95, [],
        times.Where((_, j) => j % 10 == i).ToList())).ToList()
};
await store.SaveAsync(item, fixture, default);
Console.WriteLine($"{RuntimeInformation.FrameworkDescription}, {RuntimeInformation.OSDescription}, {Environment.ProcessorCount} logical CPUs");
Console.WriteLine($"Sidecar: {new FileInfo(Path.ChangeExtension(item.Path, ".xray.json")).Length} bytes");
if (Environment.GetEnvironmentVariable("FIXTURE_ONLY") == "1") return;

async Task<IReadOnlyList<XRaySegment>> ReadAsync()
{
    var doc = await store.LoadAsync(item, default) ?? throw new InvalidDataException();
    return Timeline.Build(doc, 0.4);
}

var timeline = await ReadAsync();
await Measure("LoadAsync + Timeline.Build", 1000, async () =>
{
    if ((await ReadAsync()).Count != 240) throw new InvalidDataException();
});

// Linear selection models the client predicate, executed in C# without JS/DOM cost.
await Measure("10,000 local positions", 100, () =>
{
    for (var i = 0; i < 10_000; i++)
    {
        var t = i * 73 % 7200 + 0.5;
        var scene = timeline.First(s => s.Start <= t && t < s.End);
        if (scene.People.Count != 1 || scene.People[0] != (int)(t / 30) % 10)
            throw new InvalidDataException("Incorrect identity.");
    }
    return Task.CompletedTask;
});

// Uniform frames and orthogonal, synthetic identity vectors isolate downstream
// algorithms. No real faces, no model files, no decoder and no inference.
var frames = persons.Select(i =>
{
    var pixels = new byte[320 * 180 * 3];
    for (var p = 0; p < pixels.Length; p += 3)
    {
        pixels[p] = (byte)(i % 5 * 50);
        pixels[p + 1] = (byte)(i / 5 * 160);
    }
    return new RgbFrame(320, 180, pixels);
}).ToArray();
var refs = persons.Select(i =>
{
    float[] v = new float[512];
    v[i] = 1;
    return new CastReference(i, [v]);
}).ToArray();
var spans = Enumerable.Range(0, 3600).Select(i => new TimeRange(i * 2, i * 2 + 2)).ToArray();
var sightings = spans.Select((s, i) => new FaceSighting(
    new SamplePoint(i, s.Start + 1, s),
    new DetectedFace(new FaceBox(10, 10, 40, 40), 1, refs[i / 15 % 10].Embeddings[0], 15))).ToArray();
await Measure("FrameLook + SceneDetector", 3, () =>
{
    var looks = spans.Select((_, i) => FrameLook.Of(frames[i / 15 % 10])).ToArray();
    var scenes = new SceneDetector().Detect(spans, looks);
    if (!scenes.SequenceEqual(times)) throw new InvalidDataException("Unexpected scene boundary.");
    return Task.CompletedTask;
});
await Measure("FaceClusterer + CastLabeller", 3, () =>
{
    var groups = new FaceClusterer().Cluster(sightings);
    var labels = new CastLabeller().Label(groups, refs);
    if (groups.Count != 10 || groups.Sum(g => g.Sightings.Count) != sightings.Length)
        throw new InvalidDataException("Unexpected group size.");
    for (var i = 0; i < groups.Count; i++)
        if (groups[i].Sightings.Any(x => labels[i]?.CastIndex != x.Point.Index / 15 % 10))
            throw new InvalidDataException("Unexpected label.");
    return Task.CompletedTask;
});
Console.WriteLine("OK: 10000 positions, 240 scenes and 3600 synthetic labels verified per iteration.");

static async Task CompareVideoAsync(string video, string ffmpeg, string ffprobe)
{
    var decoder = new FfmpegOptions { FfmpegPath = ffmpeg, FfprobePath = ffprobe, Threads = 1 };
    var config = new SmartXRay.Analysis.ScanOptions(ffmpeg, 1, 256, "none", 100);
    int up = 0, smart = 0;
    Console.WriteLine("Only wall clock includes child processes. CPU excludes FFmpeg and FFprobe.");
    async Task ReadFramesAsync(FrameReader reader, FrameChoice mode, int width, int height)
    {
        var looks = new List<FrameLook>();
        await foreach (var frame in reader.ReadAsync(video, mode, 0, width, height, default))
            looks.Add(FrameLook.Of(frame));
        up = looks.Count;
        if (up == 0) throw new InvalidDataException("Missing upstream frames.");
    }

    await Measure("Upstream probe, frame choice, RGB + FrameLook", 30, async () =>
    {
        var limits = await VideoInfo.ProbeAsync(decoder, video, default);
        if (Math.Abs(limits.Duration - 65) > 0.01)
            throw new InvalidDataException("Expected 65-second test video.");
        var reader = new FrameReader(decoder);
        var mode = await reader.ChooseAsync(video, limits.Duration, default);
        var (w, h) = limits.FitWidth(1280);
        await ReadFramesAsync(reader, mode, w, h);
    });
    await Measure("Upstream known GOP and dimensions, RGB + FrameLook", 30, () =>
        ReadFramesAsync(new FrameReader(decoder), FrameChoice.Keyframes, 320, 240));
    await Measure("Smart FrameProbe.VideoAsync", 30, async () =>
    {
        smart = (await SmartXRay.Analysis.FrameProbe.VideoAsync(video, 0, 65_000, config, default)).Length;
        if (smart == 0) throw new InvalidDataException("Missing Smart X-Ray marks.");
    });
    Console.WriteLine($"{up} upstream frame descriptors, {smart} Smart X-Ray anchor candidates.");
}

static async Task Measure(string name, int count, Func<Task> run)
{
    await run();
    using var process = Process.GetCurrentProcess();
    var cpuStart = process.TotalProcessorTime;
    var clock = Stopwatch.StartNew();
    for (var n = 0; n < count; n++) await run();
    clock.Stop();
    var cpu = (process.TotalProcessorTime - cpuStart).TotalMilliseconds;
    var wall = clock.Elapsed.TotalMilliseconds;
    Console.WriteLine($"{name}, n={count}: {wall/count:F4} ms/op, CPU {cpu/count:F4} ms/op, {100*cpu/wall:F1}% of one core.");
}
