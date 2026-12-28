using Microsoft.Data.Sqlite;
using SmartXRay;
using SmartXRay.Faces;

namespace SmartXRay.Tests;

public class FaceRecognitionTests : IDisposable
{
    private const long Duration = 300_000;
    private const string FaceSource = "Lokaler Gesichtsabgleich · Trickplay";
    private readonly string _db = Path.Combine(Path.GetTempPath(), "sxr-faces-" + Guid.NewGuid().ToString("N") + ".db");

    private static readonly Credit Anna = new("jf-anna-role", "Anna", "Heldin", ImageId: "11111111111111111111111111111111");
    private static readonly Credit Ben = new("jf-ben-role", "Ben", "Pilot", ImageId: "22222222222222222222222222222222");

    public void Dispose()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(_db + suffix);
    }

    private static Media Media(string id = "A", string fingerprint = "A1", Credit[]? cast = null) =>
        new(id, fingerprint, Duration, [], 100, DateTime.UnixEpoch, "lib", cast ?? [Anna, Ben]);

    private static Appearance Hit(string key = "jf-anna-role", long startMs = 3000, long endMs = 8000,
        double confidence = .72, string source = FaceSource) => new(startMs, endMs, key, confidence, source);

    private static void DrainJobs(Store db)
    {
        while (db.Next([]) is { } job) db.End(job);
    }

    private long Count(string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _db, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar());
    }

    [Fact]
    public void QueueFace_AutomaticWindowsDeduplicatePerFile_AndSeekDoesNotBackfill()
    {
        using var db = new Store(_db);
        var m = Media();
        db.Observe(m, false, false);

        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 5_000, false, .55, false));
        // The normal metadata/sidecar job is processed before any queued face window.
        var barrier = db.Next([]);
        Assert.NotNull(barrier);
        Assert.Null(db.NextFace([]));
        db.End(barrier!);
        var first = db.NextFace([])!;
        Assert.Equal(0, first.StartMs);
        Assert.Equal(5_000, first.PositionMs);
        Assert.False(first.Manual);

        // A second automatic event in the same minute must not reset the pending window.
        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 10_000, false, .60, true));
        var unchanged = db.NextFace([])!;
        Assert.Equal(first.Generation, unchanged.Generation);
        Assert.Equal(5_000, unchanged.PositionMs);
        Assert.Equal(.55, unchanged.Threshold);
        Assert.False(unchanged.AllowVideo);

        // Another automatic minute replaces the pending automatic window; skipped minutes are not backfilled.
        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 65_000, false, .55, false));
        Assert.Equal(1, Count("SELECT count(*) FROM face_windows WHERE id='A' AND pending=1"));
        Assert.Equal(60_000, Count("SELECT startMs FROM face_windows WHERE id='A' AND pending=1"));
        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 125_000, false, .55, false));
        Assert.Equal(1, Count("SELECT count(*) FROM face_windows WHERE id='A' AND pending=1"));
        Assert.Equal(120_000, Count("SELECT startMs FROM face_windows WHERE id='A' AND pending=1"));
        Assert.Equal(0, Count("SELECT count(*) FROM face_windows WHERE id='A' AND startMs=60000"));
        Assert.Equal(1, Count("SELECT count(*) FROM face_windows WHERE id='A'"));
    }

    [Fact]
    public void QueueFace_ManualUpgradeAndResults_ControlRechecksAndCaches()
    {
        using var db = new Store(_db);
        var m = Media();
        db.Observe(m, false, false);

        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 5_000, false, .55, false));
        DrainJobs(db);
        var automatic = db.NextFace([])!;

        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 12_000, true, .62, true));
        DrainJobs(db);
        var manual = db.NextFace([])!;
        Assert.Equal(automatic.StartMs, manual.StartMs);
        Assert.True(manual.Manual);
        Assert.Equal(12_000, manual.PositionMs);
        Assert.Equal(.62, manual.Threshold);
        Assert.True(manual.AllowVideo);
        Assert.NotEqual(automatic.Generation, manual.Generation);
        Assert.Equal(0, manual.Attempts);

        // A pending manual window is not downgraded by a later automatic playback event.
        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 15_000, false, .55, false));
        var stillManual = db.NextFace([])!;
        Assert.Equal(manual.Generation, stillManual.Generation);
        Assert.Equal(12_000, stillManual.PositionMs);
        Assert.True(stillManual.Manual);

        // A window without a match is cached for 24 hours.
        var beforeNegative = Store.Now;
        Assert.True(db.CompleteFace(manual, m, []));
        var afterNegative = Store.Now;
        var negativeDue = Count("SELECT due FROM face_windows WHERE id='A' AND startMs=0");
        Assert.InRange(negativeDue, beforeNegative + 86_400, afterNegative + 86_400);
        Assert.Equal(0, Count("SELECT pending FROM face_windows WHERE id='A' AND startMs=0"));
        Assert.Equal(0, Count("SELECT matches FROM face_windows WHERE id='A' AND startMs=0"));
        Assert.Null(db.NextFace([]));
        // The same settings hit the 24-hour negative cache; changed settings would requeue.
        Assert.Equal(FaceRequest.Cached, db.QueueFace(m, 20_000, false, .62, true));
        Assert.Equal(0, Count("SELECT pending FROM face_windows WHERE id='A' AND startMs=0"));

        // An administrator may explicitly retry a window that previously produced no match.
        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 20_000, true, .62, true));
        DrainJobs(db);
        var retry = db.NextFace([])!;
        Assert.True(retry.Manual);
        Assert.Equal(0, retry.Attempts);
        Assert.NotEqual(manual.Generation, retry.Generation);

        // A window with a match is cached for 30 days, including for manual requests.
        var hit = Hit();
        var beforePositive = Store.Now;
        Assert.True(db.CompleteFace(retry, m, [hit]));
        var afterPositive = Store.Now;
        var positiveDue = Count("SELECT due FROM face_windows WHERE id='A' AND startMs=0");
        Assert.InRange(positiveDue, beforePositive + 2_592_000, afterPositive + 2_592_000);
        Assert.Equal(1, Count("SELECT matches FROM face_windows WHERE id='A' AND startMs=0"));
        Assert.Null(db.NextFace([]));
        Assert.Equal(FaceRequest.Cached, db.QueueFace(m, 20_000, false, .62, true));
        Assert.Equal(FaceRequest.Cached, db.QueueFace(m, 20_000, true, .62, true));
        Assert.Null(db.Next([]));

        var shown = db.Read(m).Lookup(m, 4_000, null, .5, .70);
        Assert.True(shown.InScene);
        var actor = Assert.Single(shown.Entries);
        Assert.Equal("jf-anna-role", actor.Key);
        Assert.Equal(FaceSource, actor.Source);
        Assert.Equal(.72, actor.Confidence);
        var stats = db.Stats(0, false);
        Assert.Equal(1, stats.FaceWindows);
        Assert.Equal(1, stats.FaceMatches);

        Assert.False(db.CompleteFace(retry, m, [hit]));
        // A narrower threshold or a changed FFmpeg permission invalidates the cached result.
        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 20_000, false, .55, false));
    }

    [Fact]
    public void QueueFace_KeepsPendingManualWindow_AndPrioritizesItOverAutomaticWindow()
    {
        using var db = new Store(_db);
        var m = Media();
        db.Observe(m, false, false);

        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 5_000, true, .55, false));
        DrainJobs(db);
        var manual = db.NextFace([])!;
        Assert.Equal(0, manual.StartMs);
        Assert.True(manual.Manual);

        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 65_000, false, .55, false));
        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 125_000, false, .55, false));
        Assert.Equal(2, Count("SELECT count(*) FROM face_windows WHERE id='A' AND pending=1"));
        Assert.Equal(1, Count("SELECT count(*) FROM face_windows WHERE id='A' AND pending=1 AND manual=0"));
        Assert.Equal(1, Count("SELECT count(*) FROM face_windows WHERE id='A' AND pending=1 AND manual=1 AND startMs=0"));
        Assert.Equal(1, Count("SELECT count(*) FROM face_windows WHERE id='A' AND pending=1 AND manual=0 AND startMs=120000"));

        DrainJobs(db);
        var prioritized = db.NextFace([])!;
        Assert.True(prioritized.Manual);
        Assert.Equal(manual.StartMs, prioritized.StartMs);
        Assert.True(db.CompleteFace(prioritized, m, []));
        var automatic = db.NextFace([])!;
        Assert.False(automatic.Manual);
        Assert.Equal(120_000, automatic.StartMs);
        Assert.Equal(0, Count("SELECT count(*) FROM face_windows WHERE id='A' AND pending=1 AND startMs=60000"));
    }

    [Fact]
    public void CancelPendingFaces_DropsQueuedWork_AndKeepsCompletedEstimates()
    {
        using var db = new Store(_db);
        var m = Media();
        db.Observe(m, false, false);

        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 5_000, true, .55, false));
        DrainJobs(db);
        var completed = db.NextFace([])!;
        Assert.True(db.CompleteFace(completed, m, [Hit()]));

        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 65_000, true, .55, false));
        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 125_000, true, .55, false));
        Assert.Equal(2, Count("SELECT count(*) FROM face_windows WHERE id='A' AND pending=1"));
        DrainJobs(db);
        var queued = db.NextFace([])!;

        db.CancelPendingFaces();
        Assert.Equal(0, Count("SELECT count(*) FROM face_windows WHERE id='A' AND pending=1"));
        Assert.Equal(1, Count("SELECT count(*) FROM face_windows WHERE id='A' AND pending=0"));
        Assert.Null(db.NextFace([]));
        Assert.False(db.CompleteFace(queued, m, [Hit()]));

        var shown = db.Read(m).Lookup(m, 4_000, null, .5, .70);
        Assert.True(shown.InScene);
        Assert.Equal(1, db.Stats(0, false).FaceWindows);
        Assert.Equal(1, db.Stats(0, false).FaceMatches);
        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 65_000, true, .55, false));
    }

    [Fact]
    public void FaceWindows_StopForTimeline_AndRequireCurrentMediaVersion()
    {
        using var db = new Store(_db);
        var m = Media();
        db.Observe(m, false, false);

        Assert.Equal(FaceRequest.Unavailable, db.QueueFace(m, -1, false, .55, false));
        Assert.Equal(FaceRequest.Unavailable, db.QueueFace(m, Duration, false, .55, false));
        Assert.Equal(FaceRequest.Unavailable, db.QueueFace(m with { Fingerprint = "other" }, 5_000, false, .55, false));
        Assert.Equal(FaceRequest.Unavailable, db.QueueFace(Media("unknown"), 5_000, false, .55, false));

        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 5_000, false, .55, false));
        DrainJobs(db);
        var pending = db.NextFace([])!;
        var imported = new Timeline("smart-xray/1", "Import", Duration, "Studio",
            [new("lead", "Anna", "Heldin")], [new(2000, 6000, "lead", .9, "Studio")]);
        Assert.True(db.Save(m, imported, "admin"));

        Assert.True(db.HasTimeline(m.Id));
        Assert.Null(db.NextFace([]));
        Assert.False(db.CompleteFace(pending, m, [Hit()]));
        Assert.Equal(FaceRequest.Unavailable, db.QueueFace(m, 5_000, false, .55, false));
        Assert.Equal(0, Count("SELECT count(*) FROM face_windows WHERE id='A'"));

        // A changed file fingerprint invalidates old windows and protects against stale completion.
        var replacement = Media(fingerprint: "A2");
        db.Observe(replacement, false, false);
        Assert.False(db.HasTimeline(m.Id));
        Assert.Equal(FaceRequest.Unavailable, db.QueueFace(m, 5_000, false, .55, false));
        Assert.False(db.CompleteFace(pending, m, [Hit()]));
        Assert.Equal(FaceRequest.Queued, db.QueueFace(replacement, 5_000, false, .55, false));
        DrainJobs(db);
        var fresh = db.NextFace([])!;
        Assert.Equal("A2", fresh.Fingerprint);
        Assert.Equal("A", fresh.Id);
    }

    [Fact]
    public void FaceWindowGeneration_PreventsStaleCompletionDeferAndDrop()
    {
        using var db = new Store(_db);
        var m = Media();
        db.Observe(m, false, false);

        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 5_000, false, .55, false));
        DrainJobs(db);
        var stale = db.NextFace([])!;
        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 8_000, true, .60, true));
        DrainJobs(db);
        var current = db.NextFace([])!;
        Assert.Equal(stale.StartMs, current.StartMs);
        Assert.NotEqual(stale.Generation, current.Generation);

        Assert.False(db.CompleteFace(stale, m, [Hit()]));
        db.DropFace(stale);
        db.DeferFace(stale, 300, failed: true);
        var still = db.NextFace([]);
        Assert.NotNull(still);
        Assert.Equal(current.Generation, still!.Generation);
        Assert.Equal(0, still.Attempts);

        Assert.True(db.CompleteFace(current, m, [Hit()]));
        Assert.Null(db.NextFace([]));
        // Dropping an already completed window must not erase its stored estimate.
        db.DropFace(current);
        Assert.True(db.Read(m).Lookup(m, 4_000, null, .5, .70).InScene);
        Assert.False(db.CompleteFace(current, m, [Hit()]));
        Assert.Equal(FaceRequest.Cached, db.QueueFace(m, 8_000, true, .60, true));
        Assert.Equal(1, db.Stats(0, false).FaceWindows);
        Assert.Equal(1, db.Stats(0, false).FaceMatches);
    }

    [Fact]
    public void FaceEstimate_UsesFaceThreshold_AndIsHiddenWithoutActivationThreshold()
    {
        using var db = new Store(_db);
        var m = Media();
        db.Observe(m, false, false);
        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 5_000, false, .55, false));
        DrainJobs(db);
        Assert.True(db.CompleteFace(db.NextFace([])!, m, [Hit(confidence: .72)]));
        var view = db.Read(m);

        // An import threshold of .95 must not suppress or activate an estimate; the face cutoff is separate.
        var exact = view.Lookup(m, 4_000, null, .95, .72);
        Assert.True(exact.InScene);
        var actor = Assert.Single(exact.Entries);
        Assert.Equal("Anna", actor.Name);
        Assert.Equal("jf-anna-role", actor.Key);
        Assert.Equal(FaceSource, actor.Source);
        Assert.Equal(.72, actor.Confidence);

        Assert.True(view.Lookup(m, 4_000, null, .95, .71).InScene);
        var tooLow = view.Lookup(m, 4_000, null, .95, .73);
        Assert.False(tooLow.InScene);
        Assert.Equal(2, tooLow.Entries.Length);
        Assert.All(tooLow.Entries, entry => Assert.Null(entry.Confidence));
        Assert.All(tooLow.Entries, entry => Assert.Equal("Besetzung", entry.Source));

        // The controller passes null when face recognition is disabled; estimates then disappear.
        var disabled = view.Lookup(m, 4_000, null, .85, null);
        Assert.False(disabled.InScene);
        Assert.Equal(2, disabled.Entries.Length);
        Assert.All(disabled.Entries, entry => Assert.Null(entry.Confidence));

        Assert.False(view.Lookup(m, 8_000, null, .95, .55).InScene);
        Assert.False(view.Lookup(m, 2_999, null, .95, .55).InScene);
        Assert.True(view.Lookup(m, 3_000, null, .95, .55).InScene);
        Assert.True(view.Lookup(m, 7_999, null, .95, .55).InScene);
    }

    [Fact]
    public void FaceEstimates_MergeImportedMetadata_AndImportedScenesTakePrecedence()
    {
        using var db = new Store(_db);
        var m = Media();
        db.Observe(m, false, false);
        var metadata = new Timeline("smart-xray/1", "Importfassung", Duration, "Importquelle",
            [new("role-anna", "Anna", "Heldin"), new("role-ben", "Ben", "Pilot")], []);
        Assert.True(db.Save(m, metadata, "admin"));

        Assert.Equal(FaceRequest.Queued, db.QueueFace(m, 5_000, true, .55, false));
        DrainJobs(db);
        Assert.True(db.CompleteFace(db.NextFace([])!, m, [Hit()]));
        var estimated = db.Read(m);

        var shown = estimated.Lookup(m, 4_000, null, .95, .70);
        Assert.True(shown.InScene);
        Assert.True(shown.Estimated, "face estimates must be explicitly marked as estimated in the API");
        Assert.Equal("Importfassung", shown.Edition);
        var actor = Assert.Single(shown.Entries);
        Assert.Equal("role-anna", actor.Key);
        Assert.Equal("Anna", actor.Name);
        Assert.Equal("Heldin", actor.Role);
        Assert.Equal(FaceSource, actor.Source);
        Assert.Equal(.72, actor.Confidence);

        var general = estimated.Lookup(m, 4_000, null, .95, null);
        Assert.False(general.InScene);
        Assert.False(general.Estimated);
        Assert.Equal(2, general.Entries.Length);
        Assert.Equal(new[] { "role-anna", "role-ben" }, general.Entries.Select(entry => entry.Key).Order().ToArray());
        Assert.All(general.Entries, entry => Assert.Null(entry.Confidence));

        // A confirmed import with scenes removes local estimates and keeps ordinary display thresholds.
        var imported = metadata with
        {
            Source = "Importquelle",
            Scenes = [new(2000, 6000, "role-ben", .80, "Importquelle")]
        };
        Assert.True(db.Save(m, imported, "admin"));
        Assert.Null(db.NextFace([]));
        Assert.Equal(0, Count("SELECT count(*) FROM face_windows WHERE id='A'"));
        var confirmed = db.Read(m);
        var belowThreshold = confirmed.Lookup(m, 4_000, null, .90, .55);
        Assert.False(belowThreshold.InScene);
        Assert.Equal(2, belowThreshold.Entries.Length);
        var visible = confirmed.Lookup(m, 4_000, null, .75, .55);
        Assert.True(visible.InScene);
        var ben = Assert.Single(visible.Entries);
        Assert.Equal("role-ben", ben.Key);
        Assert.Equal("Importquelle", ben.Source);
        Assert.Equal(.80, ben.Confidence);
        Assert.Equal(FaceRequest.Unavailable, db.QueueFace(m, 5_000, true, .55, false));
        Assert.True(db.HasTimeline(m.Id));
    }

    [Fact]
    public void SampleTimes_ReturnsFourOrderedDistinctSamples_WithAnotherHalfMinuteAndClamping()
    {
        var first = FaceRecognition.SampleTimes(0, 60_000, 5_000).ToArray();
        Assert.Equal(new long[] { 5_000, 8_000, 30_000, 33_000 }, first);
        Assert.True(first.Contains(5_000));
        Assert.All(first, at => Assert.InRange(at, 0, 59_999));

        // A request in the second half starts a pair at the beginning and leaves the sampled half separate.
        var second = FaceRecognition.SampleTimes(60_000, 120_000, 90_000).ToArray();
        Assert.Equal(new long[] { 60_000, 63_000, 90_000, 93_000 }, second);

        // When the first pair crosses the midpoint, the opposite pair moves to the window start.
        var crossing = FaceRecognition.SampleTimes(60_000, 120_000, 87_000).ToArray();
        Assert.Equal(new long[] { 60_000, 63_000, 87_000, 90_000 }, crossing);
        Assert.Equal(4, crossing.Distinct().Count());

        // A first pair that stays below the midpoint keeps a second pair in the other half.
        Assert.Equal(new long[] { 75_000, 78_000, 90_000, 93_000 },
            FaceRecognition.SampleTimes(60_000, 120_000, 75_000).ToArray());

        // Requests outside the window are clamped into the window's edge pair.
        var outside = FaceRecognition.SampleTimes(60_000, 120_000, 200_000).ToArray();
        Assert.Equal(new long[] { 60_000, 63_000, 116_999, 119_999 }, outside);
        Assert.Equal(new long[] { 60_000, 63_000, 90_000, 93_000 },
            FaceRecognition.SampleTimes(60_000, 120_000, -5_000).ToArray());
        Assert.Equal(new long[] { 0, 3_000, 56_999, 59_999 },
            FaceRecognition.SampleTimes(0, 60_000, 59_000).ToArray());

        // A full second is the shortest window; shorter windows and reversed ranges yield nothing.
        Assert.Equal(new long[] { 0, 250, 500, 750 }, FaceRecognition.SampleTimes(0, 1_000, 0).ToArray());
        // With a 1-s window the midpoint pair can only add three distinct points.
        Assert.Equal(new long[] { 0, 250, 500 }, FaceRecognition.SampleTimes(0, 1_000, 250).ToArray());
        Assert.Equal(new long[] { 0, 300, 600, 900 }, FaceRecognition.SampleTimes(0, 1_200, 0).ToArray());
        Assert.Equal(new long[] { 0, 300, 600 }, FaceRecognition.SampleTimes(0, 1_200, 300).ToArray());
        // Start and end requests both stay inside the window and remain ordered.
        Assert.Equal(new long[] { 0, 3_000, 30_000, 33_000 }, FaceRecognition.SampleTimes(0, 60_000, 0).ToArray());
        Assert.Equal(new long[] { 0, 3_000, 56_999, 59_999 }, FaceRecognition.SampleTimes(0, 60_000, 60_000).ToArray());
        Assert.Empty(FaceRecognition.SampleTimes(0, 999, 0));
        Assert.Empty(FaceRecognition.SampleTimes(5_000, 5_500, 5_100));
        Assert.Empty(FaceRecognition.SampleTimes(2_000, 1_000, 1_500));
    }

    private static Observation Obs(long atMs, params (string Key, double Score)[] matches) =>
        new(atMs, true, matches.Select(match => new FaceMatch(match.Key, match.Score)).ToArray());

    [Fact]
    public void Evidence_RequiresCorroboratingUsableHitsWithinInclusiveTimeWindow()
    {
        var at5000 = Obs(5_000, ("a", .8));
        var at5500 = Obs(5_500, ("a", .7));
        var interleaved = FaceRecognition.Evidence(
            [Obs(10_000, ("x", .9)), at5000, at5500, Obs(20_000, ("x", .9))], 0, 60_000, FaceSource, .6);
        Assert.Equal(new[] { "a", "a", "x", "x" }, interleaved.Select(entry => entry.Key).ToArray());
        Assert.Equal(new[] { (2500L, 5250L), (5250L, 7750L), (7750L, 12500L), (17500L, 22500L) },
            interleaved.Select(entry => (entry.StartMs, entry.EndMs)).ToArray());
        var close = FaceRecognition.Evidence([at5000, at5500], 0, 60_000, FaceSource, .7);
        Assert.Equal(new[] { (2500L, 5250L), (5250L, 8000L) },
            close.Select(entry => (entry.StartMs, entry.EndMs)).ToArray());
        Assert.All(close, entry =>
        {
            Assert.Equal("a", entry.Key);
            Assert.Equal(FaceSource, entry.Source);
        });
        Assert.Equal(new[] { .8, .7 }, close.Select(entry => entry.Confidence).ToArray());

        // 499 ms and 12,001 ms are too far apart; 12,000 ms is still accepted.
        Assert.Empty(FaceRecognition.Evidence([at5000, Obs(5_499, ("a", .8))], 0, 60_000, FaceSource, .6));
        var far = FaceRecognition.Evidence([at5000, Obs(17_000, ("a", .8))], 0, 60_000, FaceSource, .6);
        Assert.Equal(new[] { (2500L, 7500L), (14500L, 19500L) },
            far.Select(entry => (entry.StartMs, entry.EndMs)).ToArray());
        Assert.Empty(FaceRecognition.Evidence([at5000, Obs(17_001, ("a", .8))], 0, 60_000, FaceSource, .6));

        // A neighbour must itself be usable, match the same key and reach the threshold.
        Assert.Empty(FaceRecognition.Evidence([at5000, new Observation(5_500, false, [new FaceMatch("a", .9)])],
            0, 60_000, FaceSource, .6));
        Assert.Empty(FaceRecognition.Evidence([at5000, Obs(5_500, ("a", .59))], 0, 60_000, FaceSource, .6));
        Assert.Empty(FaceRecognition.Evidence([Obs(5_000, ("a", .59)), at5500], 0, 60_000, FaceSource, .6));
        Assert.Empty(FaceRecognition.Evidence([at5000, Obs(5_500, ("b", .9))], 0, 60_000, FaceSource, .6));
        Assert.Empty(FaceRecognition.Evidence([at5000], 0, 60_000, FaceSource, .6));
        Assert.Empty(FaceRecognition.Evidence([], 0, 60_000, FaceSource, .6));
    }

    [Fact]
    public void Evidence_FiltersEachMatchIndependentlyAndAcceptsScoresAtCutoff()
    {
        var first = new Observation(10_000, true, [new("a", .70), new("b", .85), new("c", .69)]);
        var second = new Observation(11_000, true, [new("a", .69), new("b", .70), new("c", .80)]);
        var result = FaceRecognition.Evidence([second, first], 0, 60_000, FaceSource, .70);

        Assert.Equal(2, result.Length);
        Assert.All(result, entry => Assert.Equal("b", entry.Key));
        Assert.Equal(new[] { .85, .70 }, result.Select(entry => entry.Confidence).ToArray());
        Assert.Equal(new[] { (7500L, 10500L), (10500L, 13500L) },
            result.Select(entry => (entry.StartMs, entry.EndMs)).ToArray());
    }

    [Fact]
    public void Evidence_FiltersOutOfRangeRows_ClipsToWindow_AndDoesNotBridgeUnsampledGaps()
    {
        var rows = new[]
        {
            Obs(16_000, ("a", .8)), Obs(6_000, ("a", .8)), Obs(3_000, ("a", .8)),
            Obs(7_000, ("a", .8)), Obs(1_000, ("a", .8)), Obs(500, ("a", .8))
        };
        var clipped = FaceRecognition.Evidence(rows, 1_000, 6_000, FaceSource, .6);
        Assert.Equal(new[] { (1000L, 2000L), (2000L, 5500L) },
            clipped.Select(entry => (entry.StartMs, entry.EndMs)).ToArray());

        var atEnd = FaceRecognition.Evidence(
            [Obs(58_000, ("a", .8)), Obs(59_000, ("a", .8)), Obs(60_000, ("a", .8))],
            0, 60_000, FaceSource, .6);
        Assert.Equal(new[] { (55500L, 58500L), (58500L, 60000L) },
            atEnd.Select(entry => (entry.StartMs, entry.EndMs)).ToArray());

        // A six-second sampling gap remains uncovered and no presence is extrapolated to the window end.
        var gapped = FaceRecognition.Evidence([Obs(10_000, ("a", .8)), Obs(16_000, ("a", .8))],
            0, 30_000, FaceSource, .6);
        Assert.Equal(new[] { (7500L, 12500L), (13500L, 18500L) },
            gapped.Select(entry => (entry.StartMs, entry.EndMs)).ToArray());
        Assert.Empty(FaceRecognition.Evidence([Obs(10_000, ("a", .8)), Obs(22_001, ("a", .8))],
            0, 30_000, FaceSource, .6));
    }
}
