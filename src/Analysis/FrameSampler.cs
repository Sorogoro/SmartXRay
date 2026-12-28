using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Trickplay;

namespace SmartXRay.Analysis;

/// <summary>One restartable half-open window. Never requests Trickplay generation.</summary>
public sealed class FrameSampler(ITrickplayManager trickplay, ILibraryManager library)
{
    private sealed record SheetKey(string Path, DateTime ModifiedUtc, long Length,
        int Columns, int Rows, int Interval, int Index);
    private sealed record Sheet(SheetKey Key, FrameMark[] Marks);
    private volatile Sheet? _lastSheet;

    public async Task<FrameMark[]> SampleAsync(BaseItem item, long startMs, long endMs,
        ScanOptions options, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        FrameProbe.Validate(startMs, endMs, options);
        if (item.IsShortcut || !FrameProbe.IsFile(item.Path))
            throw new IOException("No local media file.");
        try
        {
            if (await TrySheetsAsync(item, startMs, endMs, options, ct) is { } marks)
                return marks;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // A missing, stale or corrupt image is not fatal to video sampling.
        }
        return await FrameProbe.VideoAsync(item.Path, startMs, endMs, options, ct);
    }

    private async Task<FrameMark[]?> TrySheetsAsync(BaseItem item, long start, long end,
        ScanOptions options, CancellationToken ct)
    {
        if (item.RunTimeTicks is not > 0) return null;
        long duration = item.RunTimeTicks.Value / TimeSpan.TicksPerMillisecond;
        var choices = await trickplay.GetTrickplayResolutions(item.Id).WaitAsync(ct);
        var info = choices.Values.Where(x => x is
            {
                Width: > 0 and <= 1280, Height: > 0 and <= 1280, Interval: >= 1000 and <= 15_000,
                TileWidth: > 0 and <= 64, TileHeight: > 0 and <= 64, ThumbnailCount: > 0
            }
            && Math.Abs((long)x.Interval * x.ThumbnailCount - duration) <= 2L * x.Interval
            && (long)x.Width * x.Height * x.TileWidth * x.TileHeight * 4 <= Math.Clamp(options.MemoryMiB, 64, 4096) * 1024L * 1024)
            .MinBy(x => x.Width);
        if (info == null) return null;

        int perSheet = info.TileWidth * info.TileHeight;
        long stride = (long)info.Interval * perSheet;
        if (stride < 10_000) return null;
        bool withMedia = library.GetLibraryOptions(item).SaveTrickplayWithMedia;
        var newerThan = File.GetLastWriteTimeUtc(item.Path);
        var marks = new List<FrameMark>();
        for (int i = (int)(start / stride); i * stride < end; i++)
        {
            ct.ThrowIfCancellationRequested();
            string path = await trickplay.GetTrickplayTilePathAsync(item, info.Width, i, withMedia).WaitAsync(ct);
            if (!FrameProbe.IsFile(path))
                path = await trickplay.GetTrickplayTilePathAsync(item, info.Width, i, !withMedia).WaitAsync(ct);
            if (!FrameProbe.IsFile(path)) return null;
            var file = new FileInfo(path);
            if (file.LastWriteTimeUtc < newerThan) return null;
            var key = new SheetKey(file.FullName, file.LastWriteTimeUtc, file.Length,
                info.TileWidth, info.TileHeight, info.Interval, i);
            var sheet = _lastSheet;
            if (sheet?.Key != key)
            {
                var decoded = await FrameProbe.SheetAsync(key.Path, key.Columns, key.Rows, i * stride, key.Interval, options, ct);
                sheet = new Sheet(key, decoded);
                _lastSheet = sheet;
            }
            marks.AddRange(sheet.Marks.Where(x => x.AtMs >= start && x.AtMs < end
                && x.AtMs < (long)info.ThumbnailCount * info.Interval));
        }
        return marks.Count == 0 ? null : marks.ToArray();
    }
}
