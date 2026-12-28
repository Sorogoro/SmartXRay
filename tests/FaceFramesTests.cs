using System.Diagnostics;
using System.Reflection;
using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Trickplay;
using MediaBrowser.Model.Configuration;
using SmartXRay.Analysis;
using SmartXRay.Faces;

namespace SmartXRay.Tests;

public class FaceFramesTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("sxr-stills-");
    private readonly Movie _video;
    private readonly Stub _sheets;
    private readonly FaceFrames _source;

    public FaceFramesTests()
    {
        _video = new Movie { Path = Path.Combine(_folder.FullName, "a b.mp4"), RunTimeTicks = TimeSpan.FromMinutes(2).Ticks };
        // Intentionally undecodable. Tile lookup only resolves coordinates and never opens FFmpeg.
        File.WriteAllBytes(_video.Path, [0]);
        File.SetLastWriteTimeUtc(_video.Path, DateTime.UtcNow.AddDays(-1));
        var manager = DispatchProxy.Create<ITrickplayManager, Stub>();
        _sheets = (Stub)(object)manager;
        _sheets.Root = _folder.FullName;
        _source = new FaceFrames(manager, DispatchProxy.Create<ILibraryManager, Stub>());
    }

    public void Dispose() => _folder.Delete(recursive: true);

    [Fact]
    public async Task MapsIntervalMidpointsAcrossSheetsAndResolvesEachPathOnce()
    {
        for (int i = 0; i < 3; i++) File.WriteAllBytes(_sheets.FileName(i), [255, 216, 255, 217]);
        var tiles = await _source.TilesAsync(_video, 30_000, 90_000, 256, default);
        Assert.Equal(new long[] { 35000, 45000, 55000, 65000, 75000, 85000 }, tiles.Select(t => t.AtMs));
        Assert.Equal(new[] { 3, 0, 1, 2, 3, 0 }, tiles.Select(t => t.Index));
        Assert.Equal(new[] { 0, 1, 2 }, _sheets.Requests);
        Assert.Equal(_sheets.FileName(1), tiles[1].Path);
        Assert.All(tiles, t => Assert.True(t is { Columns: 2, Rows: 2, Jpeg: null }));

        var exact = await _source.TilesAsync(_video, 45000, 55000, 256, default);
        Assert.Equal(45000, Assert.Single(exact).AtMs);
    }

    [Fact]
    public async Task SubsamplesDenseTilesAndRespectsMemoryAndFreshness()
    {
        var info = _sheets.Info;
        info.TileWidth = info.TileHeight = 10;
        info.ThumbnailCount = 120;
        info.Interval = 1000;
        string path = _sheets.FileName(0);
        File.WriteAllBytes(path, [255, 216, 255, 217]);
        Assert.Empty(await _source.TilesAsync(_video, 0, 60000, 64, default));
        Assert.Empty(_sheets.Requests);
        var tiles = await _source.TilesAsync(_video, 0, 60000, 256, default);
        Assert.Equal(12, tiles.Length);
        Assert.Equal(2500, tiles[0].AtMs);
        Assert.Equal(57500, tiles[^1].AtMs);
        Assert.Single(_sheets.Requests);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-2));
        Assert.Empty(await _source.TilesAsync(_video, 0, 60000, 256, default));
        info.ThumbnailCount = 5;
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
        Assert.Empty(await _source.TilesAsync(_video, 0, 60000, 256, default));
    }

    [Fact]
    public async Task RejectsTileIntervalsTooCoarseForConfirmationButAcceptsTwelveSeconds()
    {
        // A 15 s gallery can never produce two observations within the 0.5-12 s confirmation
        // window. It must not be returned as usable evidence; the optional FFmpeg fallback is
        // then the only path for that title. A 12 s gallery is still exactly confirmable.
        var info = _sheets.Info;
        info.TileWidth = info.TileHeight = 2;
        info.Interval = 15_000;
        info.ThumbnailCount = 8;
        Assert.Empty(await _source.TilesAsync(_video, 30_000, 90_000, 256, default));
        Assert.Empty(_sheets.Requests);

        info.Interval = 12_000;
        info.ThumbnailCount = 10;
        for (int i = 0; i < 2; i++) File.WriteAllBytes(_sheets.FileName(i), [255, 216, 255, 217]);
        var tiles = await _source.TilesAsync(_video, 30_000, 90_000, 256, default);
        Assert.Equal(new long[] { 30_000, 42_000, 54_000, 66_000, 78_000 }, tiles.Select(t => t.AtMs));
        Assert.Equal(12_000, info.Interval);
    }

    [Fact]
    public async Task DoesNotOpenRemoteMediaOrInvalidRanges()
    {
        var unavailable = new ScanOptions("missing");
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _source.TilesAsync(_video, 0, 60001, 256, default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _source.StillAsync(_video, 120000, unavailable, default));
        await Assert.ThrowsAsync<IOException>(() => _source.StillAsync(_video, 1000, unavailable, default));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _source.StillAsync(_video, 1000, unavailable, cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _source.TilesAsync(_video, 0, 30000, 256, cts.Token));
        _video.IsShortcut = true;
        Assert.Null(await _source.StillAsync(_video, 0, unavailable, default));
        _video.IsShortcut = false;
        _video.Path = "https://example.invalid/video.mp4";
        Assert.Empty(await _source.TilesAsync(_video, 0, 30000, 256, default));
        Assert.Null(await _source.StillAsync(_video, 0, unavailable, default));
        Assert.Empty(_sheets.Requests);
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
    public async Task ReturnsBoundedJpegAndActualPtsEvenAfterHardwareFallback()
    {
        var ffmpeg = Environment.GetEnvironmentVariable("X_RAY_FFMPEG")!;
        var options = new ScanOptions(ffmpeg, DutyPercent: 100);
        Assert.Null(await _source.StillAsync(_video, 0, options, default));
        var start = new ProcessStartInfo(ffmpeg) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[] { "-nostdin", "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=480x800:r=25:d=3",
                     "-c:v", "libx264", "-threads", "1", "-y", _video.Path })
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        await process.WaitForExitAsync();
        Assert.Equal(0, process.ExitCode);
        _video.RunTimeTicks = TimeSpan.FromSeconds(3).Ticks;
        foreach (var mode in new[] { options, options with { Hardware = "vaapi", GpuIndex = 7 } })
        {
            var sample = await _source.StillAsync(_video, 1034, mode, default);
            Assert.NotNull(sample);
            Assert.Null(sample.Path);
            Assert.Equal(1040, sample.AtMs);
            var bytes = Convert.FromBase64String(sample.Jpeg!);
            Assert.InRange(bytes.Length, 100, 1048576);
            Assert.Equal(0xff, bytes[0]);
            Assert.Equal(0xd8, bytes[1]);
            Assert.Equal(0xd9, bytes[^1]);
            int sof = bytes.AsSpan().IndexOf(new byte[] { 0xff, 0xc0 });
            Assert.True(sof >= 0);
            Assert.Equal(640, bytes[sof + 5] * 256 + bytes[sof + 6]);
            Assert.Equal(384, bytes[sof + 7] * 256 + bytes[sof + 8]);
        }
        Assert.Single(_folder.GetFiles());
    }

    public class Stub : DispatchProxy
    {
        public string Root { get; set; } = "";
        public List<int> Requests { get; } = [];
        public TrickplayInfo Info { get; } = new()
        {
            Width = 320, Height = 180, Interval = 10000, TileWidth = 2, TileHeight = 2, ThumbnailCount = 12
        };
        public string FileName(int index) => Path.Combine(Root, index + ".jpg");
        protected override object Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            switch (targetMethod?.Name)
            {
                case "GetLibraryOptions": return new LibraryOptions();
                case "GetTrickplayResolutions": return Task.FromResult(new Dictionary<int, TrickplayInfo> { [Info.Width] = Info });
                case "GetTrickplayTilePathAsync":
                    int index = (int)args![2]!;
                    Requests.Add(index);
                    return Task.FromResult(FileName(index));
                default: throw new NotSupportedException();
            }
        }
    }
}
