using System.Diagnostics;
using System.Reflection;
using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Trickplay;
using MediaBrowser.Model.Configuration;
using SmartXRay.Analysis;

namespace SmartXRay.Tests;

public class AnalysisTests
{
    private static readonly FrameMark[] Reference =
    [
        new(0, "35d9f43017ca4702"), new(10_000, "83c9e6f0a3bc5e26"), new(20_000, "5326711af83f8496"),
        new(30_000, "7274d83191dd9ab1"), new(40_000, "1af980a21e8234a9"), new(50_000, "f87d2ba0f61cdb47")
    ];

    [Fact]
    public void TwoEditsSkipTheUnknownInterval()
    {
        var local = Reference.Select(m => m with { AtMs = m.AtMs + (m.AtMs < 30_000 ? 2700 : 7100) }).ToArray();
        var spans = Alignment.Match(Reference, local);
        Assert.Equal(2, spans.Length);
        Assert.Equal(17_700, spans[0].Map(15_000));
        Assert.Equal(47_100, spans[1].Map(40_000));
        Assert.Throws<ArgumentOutOfRangeException>(() => spans[0].Map(25_000));
        Assert.Throws<ArgumentOutOfRangeException>(() => spans[1].Map(55_000));

        var source = new Timeline("smart-xray/1", "reference", 60_000, "Studio",
            [new("p", "A")], [new(14_000, 55_000, "p", 1)], Anchors: Reference, RequireSync: true);
        var projected = Worker.Project(source, 67_100, local, spans);
        Assert.False(projected.RequireSync);
        Assert.Equal(new[] { (16_700L, 22_700L), (37_100L, 57_100L) },
            projected.Scenes.Select(s => (s.StartMs, s.EndMs)).ToArray());
        Assert.All(projected.Scenes, s => Assert.True(s.Confidence < 1));
    }

    [Fact]
    public void RejectsRecapsFlatFramesIsolatedHitsAndExcessiveGaps()
    {
        var copy = Reference.Select(m => m with { AtMs = m.AtMs + 120_000 });
        Assert.Empty(Alignment.Match(Reference, Reference.Concat(copy).ToArray()));
        Assert.Empty(Alignment.Match(Reference, Reference[..2]));
        var blank = Reference.Select(m => m with { Hash = "0000000000000000" }).ToArray();
        Assert.Empty(Alignment.Match(blank, blank));
        var sparse = Reference.Select(m => m with { AtMs = 4 * m.AtMs }).ToArray();
        Assert.Empty(Alignment.Match(sparse, sparse));
    }

    [Fact]
    public void AllowsSmallEncodingDifferencesAndPalSpeedup()
    {
        var local = Reference.Select(m => m with { AtMs = m.AtMs * 24 / 25 + 8000 }).ToArray();
        local[2] = local[2] with { Hash = "5326711af83f8495" };
        var span = Assert.Single(Alignment.Match(Reference, local));
        Assert.Equal(32_000, span.Map(25_000));
        Assert.InRange(span.Confidence, .85, .97);
    }

    [Fact]
    public async Task HonorsCancellationBeforeStartingDecoder()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => Alignment.Match(Reference, Reference, cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            FrameProbe.VideoAsync("ignored", 0, 60_000, new ScanOptions("ignored"), cts.Token));
    }

    [Fact]
    public async Task RejectsNetworkInputAndUnboundedWindows()
    {
        await Assert.ThrowsAsync<IOException>(() => FrameProbe.VideoAsync("https://example.invalid", 0, 1000,
            new ScanOptions("ffmpeg"), default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => FrameProbe.VideoAsync("ignored", 0, 300_001,
            new ScanOptions("ignored"), default));
    }

    private sealed class FfmpegFactAttribute : FactAttribute
    {
        public FfmpegFactAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("X_RAY_FFMPEG")))
                Skip = "Set X_RAY_FFMPEG to the absolute path of jellyfin-ffmpeg.";
        }
    }

    [FfmpegFact]
    public async Task ProbesActualVideoAndTrickplayAndAlignsShiftedResize()
    {
        var ffmpeg = Environment.GetEnvironmentVariable("X_RAY_FFMPEG")!;
        var options = new ScanOptions(ffmpeg, DutyPercent: 100);
        var folder = Directory.CreateTempSubdirectory("sxr-test-");
        try
        {
            string original = Path.Combine(folder.FullName, "a b.mp4");
            string resize = Path.Combine(folder.FullName, "new.mkv");
            string sheet = Path.Combine(folder.FullName, "0.jpg");
            const string generator = "nullsrc=s=180x160:r=1:d=40,geq=lum='128+90*sin(13*floor(X/20)+47*floor(Y/20)+79*floor(N/5)+2*floor(X/20)*floor(Y/20)*floor(N/5))':cb=128:cr=128";
            await Make("-f", "lavfi", "-i", generator, "-c:v", "libx264", "-g", "1", original);
            await Make("-i", original, "-vf", "tpad=start_duration=3,scale=360:320:flags=neighbor",
                "-c:v", "libx264", "-g", "1", resize);
            await Make("-i", original, "-vf", @"select=not(mod(n\,5)),tile=4x2", "-frames:v", "1", sheet);

            var source = await FrameProbe.VideoAsync(original, 0, 40_000, options, default);
            var local = await FrameProbe.VideoAsync(resize, 0, 43_000, options, default);
            Assert.Equal(23_000, Assert.Single(Alignment.Match(source, local)).Map(20_000));
            var chunk = await FrameProbe.VideoAsync(original, 10_000, 20_000, options, default);
            Assert.NotEmpty(chunk);
            Assert.All(chunk, m => Assert.InRange(m.AtMs, 10_000, 19_999));
            await Assert.ThrowsAsync<IOException>(() =>
                FrameProbe.VideoAsync("https://example.invalid", 0, 1000, options, default));
            var fallback = await FrameProbe.VideoAsync(original, 10_000, 20_000,
                options with { Hardware = "vaapi", GpuIndex = 15 }, default);
            Assert.NotEmpty(fallback);

            var thumbnails = DispatchProxy.Create<ITrickplayManager, LibraryStub>();
            ((LibraryStub)(object)thumbnails).Image = sheet;
            var sampler = new FrameSampler(thumbnails, DispatchProxy.Create<ILibraryManager, LibraryStub>());
            // Stand-in media file deliberately cannot be decoded. All marks must come from the JPEG.
            string dummy = Path.Combine(folder.FullName, "dummy.mkv");
            await File.WriteAllTextAsync(dummy, "");
            File.SetLastWriteTimeUtc(dummy, DateTime.UtcNow.AddDays(-1));
            var movie = new Movie { Path = dummy, RunTimeTicks = TimeSpan.FromSeconds(40).Ticks };
            var marks = await sampler.SampleAsync(movie, 0, 40_000, options, default);
            Assert.Equal(23_000, Assert.Single(Alignment.Match(marks, local)).Map(20_000));
        }
        finally
        {
            folder.Delete(recursive: true);
        }

        async Task Make(params string[] args)
        {
            var start = new ProcessStartInfo(ffmpeg) { UseShellExecute = false, CreateNoWindow = true };
            foreach (string a in new[] { "-nostdin", "-v", "error", "-filter_threads", "1" }.Concat(args))
                start.ArgumentList.Add(a);
            using var child = Process.Start(start)!;
            await child.WaitForExitAsync();
            Assert.Equal(0, child.ExitCode);
        }
    }

    public class LibraryStub : DispatchProxy
    {
        public string Image { get; set; } = "";

        protected override object Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            "GetLibraryOptions" => new LibraryOptions(),
            "GetTrickplayTilePathAsync" => Task.FromResult(Image),
            "GetTrickplayResolutions" => Task.FromResult(new Dictionary<int, TrickplayInfo>
            {
                [180] = new() { Interval = 5000, Width = 180, Height = 160, TileWidth = 4, TileHeight = 2, ThumbnailCount = 8 }
            }),
            _ => throw new NotSupportedException()
        };
    }
}
