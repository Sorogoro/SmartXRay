using Microsoft.Data.Sqlite;
using SmartXRay;

namespace SmartXRay.Tests;

public class TmdbStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sxr-tmdb-store-" + Guid.NewGuid().ToString("N"));
    private readonly string _db;

    public TmdbStoreTests()
    {
        Directory.CreateDirectory(_root);
        _db = Path.Combine(_root, "cache.db");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private static readonly Media Film = new("A", "A1", 30_000, ["movie:tmdb:1"], 2, DateTime.UnixEpoch,
        "lib", [new Credit("jf-anna", "Anna", "Heldin", ImageId: "11111111111111111111111111111111")],
        "movie:tmdb:1");

    private static readonly TmdbCredit[] Extras =
    [
        new(10, "Cara", "Selbst", "/cara123.jpg", 0),
        new(11, "Dana", "Gast", null, 1)
    ];

    private static string Doc(params TmdbCredit[] people) => TmdbJson.Encode(people);

    private long Count(string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _db, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar());
    }

    [Fact]
    public void Constructor_AddsTmdbCacheTable_WithoutChangingExistingTables()
    {
        using (var store = new Store(_db)) { }
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _db, Pooling = false }.ToString());
        connection.Open();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA user_version";
            Assert.Equal(6L, Convert.ToInt64(command.ExecuteScalar()));
        }
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT name FROM sqlite_master WHERE type='table' ORDER BY name";
            using var reader = command.ExecuteReader();
            var tables = new List<string>();
            while (reader.Read()) tables.Add(reader.GetString(0));
            Assert.Contains("tmdb_cache", tables);
            Assert.Contains("media", tables);
            Assert.Contains("timelines", tables);
            Assert.Contains("voices", tables);
            Assert.Contains("jobs", tables);
            Assert.Contains("face_windows", tables);
            Assert.Contains("face_references", tables);
            Assert.Contains("face_reference_fetches", tables);
            Assert.Contains("cast_edits", tables);
        }
        // The table is additive and survives closing/reopening the store.
        using (var store = new Store(_db)) { }
        Assert.Equal(1, Count("SELECT count(*) FROM sqlite_master WHERE type='table' AND name='tmdb_cache'"));
    }

    [Fact]
    public void Store_AddsTmdbExtrasInTheViewLayer_AndCacheSaveInvalidatesViews()
    {
        using var store = new Store(_db);
        store.Observe(Film, false, false);
        store.SaveTmdbOk(Film.TmdbKey!, Doc(Extras[0]), Store.Now);

        var first = store.Read(Film);
        var firstResult = first.Lookup(Film, null, null, 0.5);
        Assert.True(firstResult.Tmdb);
        Assert.Equal(new[] { "Anna", "Cara" }, firstResult.Entries.Select(e => e.Name).ToArray());
        var cara = firstResult.Entries.Single(e => e.Name == "Cara");
        Assert.Equal("tmdb", cara.CharacterImageId);
        Assert.Null(cara.ImageId);
        Assert.Equal("tm-" + 10 + "-" + TmdbJson.RoleHash("Selbst"), cara.Key);
        Assert.Equal("11111111111111111111111111111111", firstResult.Entries.Single(e => e.Name == "Anna").ImageId);

        // Repeated reads hit the prepared SceneView cache.
        Assert.Same(first, store.Read(Film));

        // A new TMDB document bumps the view version, so the next read is rebuilt.
        store.SaveTmdbOk(Film.TmdbKey!, Doc(Extras[1]), Store.Now);
        var second = store.Read(Film);
        Assert.NotSame(first, second);
        var secondResult = second.Lookup(Film, null, null, 0.5);
        Assert.Equal(new[] { "Anna", "Dana" }, secondResult.Entries.Select(e => e.Name).ToArray());

        store.ClearViews();
        Assert.NotSame(second, store.Read(Film));
    }

    [Fact]
    public void Store_HidesCachedExtras_WithoutTmdbKey_OrOutsideHardLimit()
    {
        using var store = new Store(_db);
        store.Observe(Film, false, false);
        store.SaveTmdbOk(Film.TmdbKey!, Doc(Extras[0]), Store.Now);

        var disabled = store.Read(Film with { TmdbKey = null });
        var disabledResult = disabled.Lookup(Film, null, null, 0.5);
        Assert.False(disabledResult.Tmdb);
        Assert.Equal(new[] { "Anna" }, disabledResult.Entries.Select(e => e.Name).ToArray());

        // A view cache entry prepared for the keyed media must not leak into the unkeyed view.
        store.ClearViews();
        Assert.False(store.Read(Film with { TmdbKey = null }).Lookup(Film, null, null, 0.5).Tmdb);

        using var old = new Store(Path.Combine(_root, "old.db"));
        old.Observe(Film, false, false);
        old.SaveTmdbOk(Film.TmdbKey!, Doc(Extras[0]), Store.Now - Store.TmdbMaxAgeSeconds - 1);
        old.ClearViews();
        var expired = old.Read(Film).Lookup(Film, null, null, 0.5);
        Assert.False(expired.Tmdb);
        Assert.Equal(new[] { "Anna" }, expired.Entries.Select(e => e.Name).ToArray());
        Assert.Null(old.TmdbCredits(Film.TmdbKey!));
    }

    [Fact]
    public void Store_ReadAndChange_UseTheSameEnrichedView()
    {
        using var store = new Store(_db);
        store.Observe(Film, false, false);
        store.SaveTmdbOk(Film.TmdbKey!, Doc(Extras[0]), Store.Now);
        var extra = store.Read(Film).Lookup(Film, null, null, 0.5).Entries.Single(e => e.CharacterImageId == "tmdb");

        store.Change(Film, new ChangeVoice(extra.Key, "de", "Synchron", false));
        var changed = store.Read(Film).Lookup(Film, null, "de", 0).Entries.Single(e => e.Key == extra.Key);
        Assert.Equal("Synchron", changed.DubVoice);
        Assert.Equal("tmdb", changed.CharacterImageId);
        Assert.Equal("Manuell", changed.DubSource);
    }

    [Fact]
    public void SaveFailure_KeepsValidStaleDoc_ButDropsExpiredDoc_AndPurgeReturnsPortraitIds()
    {
        using var store = new Store(_db);
        var now = Store.Now;
        store.SaveTmdbOk("movie:tmdb:7", Doc(Extras[0]), now - 10 * 24 * 60 * 60);
        store.SaveTmdbFailure("movie:tmdb:7", "error", now, now + 30, 1);
        var kept = store.Tmdb("movie:tmdb:7")!;
        Assert.Equal("ok", kept.State);
        Assert.NotNull(kept.Doc);
        Assert.Equal(now - 10 * 24 * 60 * 60, kept.Fetched);
        Assert.Equal(now + 30, kept.NextAttempt);
        Assert.Equal(1, kept.Attempts);

        store.SaveTmdbOk("movie:tmdb:8", Doc(Extras[0]), now - Store.TmdbMaxAgeSeconds - 1);
        store.SaveTmdbFailure("movie:tmdb:8", "notfound", now, now + 86_400, 2);
        var replaced = store.Tmdb("movie:tmdb:8")!;
        Assert.Equal("notfound", replaced.State);
        Assert.Null(replaced.Doc);
        Assert.Equal(now, replaced.Fetched);
        Assert.Equal(2, replaced.Attempts);

        store.SaveTmdbOk("person:55", TmdbJson.ImageDoc("image/jpeg"), now - Store.TmdbMaxAgeSeconds - 1);
        store.SaveTmdbAuth("environment", now - Store.TmdbMaxAgeSeconds - 1, now);
        var removed = store.PurgeTmdb(now);
        Assert.Contains("55", removed);
        Assert.Null(store.Tmdb("person:55"));
        Assert.Null(store.Tmdb("__auth__"));
        Assert.Equal("notfound", store.Tmdb("movie:tmdb:8")!.State);
        Assert.Equal(now, store.Tmdb("movie:tmdb:8")!.Fetched);
    }

    [Fact]
    public void AuthBackoff_IsStoredWithoutAnyKeyMaterial()
    {
        using var store = new Store(_db);
        var now = Store.Now;
        store.SaveTmdbAuth("environment", now, now + 86_400);
        var row = store.Tmdb("__auth__")!;
        Assert.Equal("auth", row.State);
        Assert.Equal("environment", row.Doc);
        Assert.Equal(now + 86_400, row.NextAttempt);
        store.ClearTmdbAuth();
        Assert.Null(store.Tmdb("__auth__"));
    }

    [Fact]
    public void TmdbCredits_AppliesFreshnessAndHardLimits()
    {
        using var store = new Store(_db);
        var now = Store.Now;
        store.SaveTmdbOk("movie:tmdb:9", Doc(Extras[0]), now);
        Assert.NotNull(store.TmdbCredits("movie:tmdb:9"));
        Assert.NotNull(store.TmdbCredits("movie:tmdb:9", now + Store.TmdbFreshSeconds + 1)); // stale is still served
        Assert.Null(store.TmdbCredits("movie:tmdb:9", now + Store.TmdbMaxAgeSeconds + 1));
        Assert.Null(store.TmdbCredits(null));
        Assert.Null(store.TmdbCredits("movie:tmdb:missing"));
    }
}
