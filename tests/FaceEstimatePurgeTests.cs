using SmartXRay;

namespace SmartXRay.Tests;

public sealed class FaceEstimatePurgeTests : IDisposable
{
    private const long Duration = 300_000;
    private readonly string _db = Path.Combine(Path.GetTempPath(), "sxr-purge-" + Guid.NewGuid().ToString("N") + ".db");

    private static readonly Credit Anna = new("jf-anna-role", "Anna", "Heldin", ImageId: "11111111111111111111111111111111");
    private static readonly TmdbCredit Jamie = new(10, "Jamie", "Donna", "/jamie.jpg", 0);
    private static readonly Media Film = new("A", "A1", Duration, ["episode:tmdb:1:s1:e1"], 100,
        DateTime.UnixEpoch, "lib", [Anna], "episode:tmdb:1:s1:e1");

    public void Dispose()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(_db + suffix);
    }

    private static void DrainJobs(Store db)
    {
        while (db.Next([]) is { } job) db.End(job);
    }

    private static Appearance Hit(long start, long end, string key) =>
        new(start, end, key, .72, "Lokaler Gesichtsabgleich · Trickplay");

    [Fact]
    public void DiscardTmdbExtraFaces_RemovesOnlyWindowsWithTmdbExtraHits()
    {
        using var db = new Store(_db);
        db.Observe(Film, false, false);
        db.SaveTmdbOk(Film.TmdbKey!, TmdbJson.Encode([Jamie]), Store.Now);

        // A local-only window survives; a window containing a TMDB-extra hit is removed
        // together with all its hits so no stale TMDB-derived naming remains.
        foreach (var (start, key) in new[] { (0L, Anna.Key), (60_000L, TmdbJson.ExtraKey(10, "Donna")) })
        {
            Assert.Equal(FaceRequest.Queued, db.QueueFace(Film, start + 1_000, true, .55, false));
            DrainJobs(db);
            var window = db.NextFace([])!;
            Assert.True(db.CompleteFace(window, Film, [Hit(start + 3_000, start + 8_000, key)]));
        }
        Assert.Equal(2, db.Stats(0, false).FaceWindows);

        Assert.Equal(1, db.DiscardTmdbExtraFaces());
        var stats = db.Stats(0, false);
        Assert.Equal(1, stats.FaceWindows);
        Assert.Equal(1, stats.FaceMatches);
        // The local hit remains visible while the TMDB-extra key was removed.
        var result = db.Read(Film).Lookup(Film, 4_000, null, .5, .70);
        Assert.True(result.InScene);
        Assert.Equal("Anna", Assert.Single(result.Entries).Name);
        Assert.Equal(0, db.DiscardTmdbExtraFaces());
    }
}
