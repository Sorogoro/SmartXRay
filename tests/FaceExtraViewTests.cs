using SmartXRay;

namespace SmartXRay.Tests;

public sealed class FaceExtraViewTests : IDisposable
{
    private const long Duration = 300_000;
    private const string Source = "Lokaler Gesichtsabgleich · Trickplay";
    private readonly string _db = Path.Combine(Path.GetTempPath(), "sxr-extra-" + Guid.NewGuid().ToString("N") + ".db");

    private static readonly Credit Anna = new("jf-anna-role", "Anna", "Heldin", ImageId: "11111111111111111111111111111111");
    private static readonly TmdbCredit Jamie = new(10, "Jamie", "Donna", "/jamie.jpg", 0);
    private static readonly Media Film = new("A", "A1", Duration, ["episode:tmdb:1:s1:e1"], 100,
        DateTime.UnixEpoch, "lib", [Anna], "episode:tmdb:1:s1:e1");

    public void Dispose()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(_db + suffix);
    }

    private static Appearance Hit(string key) => new(3000, 8000, key, .72, Source);

    private static void DrainJobs(Store db)
    {
        while (db.Next([]) is { } job) db.End(job);
    }

    private static string FaceKey(TmdbCredit person) => TmdbJson.ExtraKey(person.PersonId, person.Role);

    [Fact]
    public void TmdbExtraEstimate_IsShownWithTmdbPortrait_AndNotAsLocalOrMetadata()
    {
        using var db = new Store(_db);
        db.Observe(Film, false, false);
        db.SaveTmdbOk(Film.TmdbKey!, TmdbJson.Encode([Jamie]), Store.Now);
        Assert.Equal(FaceRequest.Queued, db.QueueFace(Film, 5_000, true, .55, false));
        DrainJobs(db);
        var window = db.NextFace([])!;
        Assert.True(db.CompleteFace(window, Film, [Hit(FaceKey(Jamie))]));

        var view = db.Read(Film);
        var result = view.Lookup(Film, 4_000, null, .5, .70);
        Assert.True(result.InScene);
        var entry = Assert.Single(result.Entries);
        Assert.Equal("Jamie", entry.Name);
        Assert.Equal("Donna", entry.Role);
        Assert.Equal(FaceKey(Jamie), entry.Key);
        Assert.Equal("tmdb", entry.CharacterImageId);
        Assert.Equal(Source, entry.Source);
        Assert.Equal(.72, entry.Confidence);
        Assert.True(result.Tmdb);
        Assert.NotNull(view.TmdbExtra(FaceKey(Jamie)));
        // A face hit must not turn into an unqualified metadata presence.
        Assert.DoesNotContain(result.Entries, e => e.Name == "Anna");
    }

    [Fact]
    public void TmdbExtraEstimate_MapsToImportedPerson_WithoutRelabellingMetadataAsTmdb()
    {
        using var db = new Store(_db);
        db.Observe(Film, false, false);
        db.SaveTmdbOk(Film.TmdbKey!, TmdbJson.Encode([Jamie]), Store.Now);
        var metadata = new Timeline("smart-xray/1", "Import", Duration, "Studio",
            [new("lead-jamie", "Jamie", "Donna")], []);
        Assert.True(db.Save(Film, metadata, "admin"));
        Assert.Equal(FaceRequest.Queued, db.QueueFace(Film, 5_000, true, .55, false));
        DrainJobs(db);
        var window = db.NextFace([])!;
        Assert.True(db.CompleteFace(window, Film, [Hit(FaceKey(Jamie))]));

        var result = db.Read(Film).Lookup(Film, 4_000, null, .5, .70);
        Assert.True(result.InScene);
        var entry = Assert.Single(result.Entries);
        Assert.Equal("lead-jamie", entry.Key);
        Assert.Equal(Source, entry.Source);
        Assert.Equal(.72, entry.Confidence);
        Assert.Null(entry.CharacterImageId);
        Assert.False(result.Tmdb);
    }

    [Fact]
    public void TmdbExtraEstimate_WithoutCachedCredit_IsNotTrusted()
    {
        using var db = new Store(_db);
        db.Observe(Film, false, false);
        db.SaveTmdbOk(Film.TmdbKey!, TmdbJson.Encode([Jamie]), Store.Now);
        Assert.Equal(FaceRequest.Queued, db.QueueFace(Film, 5_000, true, .55, false));
        DrainJobs(db);
        var window = db.NextFace([])!;
        Assert.True(db.CompleteFace(window, Film, [Hit(TmdbJson.ExtraKey(999, "Niemand"))]));

        var result = db.Read(Film).Lookup(Film, 4_000, null, .5, .70);
        Assert.False(result.InScene);
        Assert.DoesNotContain(result.Entries, e => e.Name == "Niemand");
    }
}
