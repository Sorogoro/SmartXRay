using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using SmartXRay;
using SmartXRay.Faces;

namespace SmartXRay.Tests;

internal sealed class RefSandbox : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "sxr-refs-" + Guid.NewGuid().ToString("N"));
    public string Data => Path.Combine(Root, "data");
    public string Plugins => Path.Combine(Root, "plugins");
    public string Db => Path.Combine(Data, "smart-xray", "cache.db");
    public string References => Path.Combine(Data, "smart-xray", "references");
    public string Legacy => Path.Combine(Data, "smart-xray", "portraits");

    public RefSandbox()
    {
        Directory.CreateDirectory(Data);
        Directory.CreateDirectory(Plugins);
    }

    public void Dispose()
    {
        try { Directory.Delete(Root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

internal sealed class RefHandler(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
{
    public List<HttpRequestMessage> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(reply(request));
    }
}

internal sealed class RefLog<T> : ILogger<T>
{
    public List<string> Messages { get; } = [];
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
}

internal sealed class FakeFaceImages : IJellyfinFaceImageSource
{
    private readonly Dictionary<Guid, (int? Tmdb, byte[]? Image)> _people = new();
    public Dictionary<Guid, int> Calls { get; } = new();
    public void Add(Guid id, int? tmdb = null, byte[]? image = null) => _people[id] = (tmdb, image);
    public bool Exists(Guid personId) => _people.ContainsKey(personId);
    public int? TmdbId(Guid personId) => _people.TryGetValue(personId, out var p) ? p.Tmdb : null;
    public Task<byte[]?> ReadPrimaryAsync(Guid personId, CancellationToken ct)
    {
        Calls[personId] = Calls.GetValueOrDefault(personId) + 1;
        return Task.FromResult(_people.TryGetValue(personId, out var p) ? p.Image : null);
    }
}

internal sealed class RefRig : IDisposable
{
    public RefSandbox Box { get; } = new();
    public Store Store { get; }
    public IJellyfinFaceImageSource Source { get; }
    public FakeFaceImages Images => (FakeFaceImages)Source;
    public RefHandler Handler { get; }
    public Tmdb Tmdb { get; }
    public FaceReferences Refs { get; }
    public RefLog<FaceReferences> Log { get; } = new();
    public Func<string, string?> Env { get; set; } = _ => null;
    public long Now { get; set; } = RefData.Clock;

    public RefRig(Func<HttpRequestMessage, HttpResponseMessage>? http = null)
        : this(http, new FakeFaceImages()) { }

    public RefRig(Func<HttpRequestMessage, HttpResponseMessage>? http, IJellyfinFaceImageSource source)
    {
        Source = source;
        Store = new Store(Box.Db);
        Handler = new RefHandler(http ?? (_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
        Tmdb = new Tmdb(Store, Box.Data, Box.Plugins, new RefLog<Tmdb>(), Handler, name => Env(name), () => Now);
        Refs = new FaceReferences(Store, Box.Data, Source, Tmdb, Log, name => Env(name), () => Now);
    }

    public void Dispose()
    {
        Tmdb.Dispose();
        Store.Dispose();
        Box.Dispose();
    }
}

internal static class RefData
{
    public const long Clock = 1_800_000_000;

    public static byte[] Jpeg(params byte[] tail) => [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, .. tail];
    public static byte[] Png(params byte[] tail) => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. tail];
    public static byte[] Webp(params byte[] tail) =>
        [(byte)'R', (byte)'I', (byte)'F', (byte)'F', 0, 0, 0, 0, (byte)'W', (byte)'E', (byte)'B', (byte)'P', .. tail];

    public static Guid Person(int n) => new($"00000000-0000-0000-0000-{n:D12}");

    public static Credit LocalActor(string name, Guid person, string? role = null)
    {
        var hex = person.ToString("N");
        var roleHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(role ?? "")))[..12];
        return new($"jf-{hex}-{roleHash}", name, role, ImageId: hex);
    }

    public static Credit NameOnly(string name, string? role = null)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name + "|" + role)))[..12];
        return new($"jf-name-{hash}", name, role, ImageId: null);
    }

    public static Media Media(string id, Credit[] cast, string? tmdbKey = null) =>
        new(id, id + "-fp", 300_000, [], 100, DateTime.UnixEpoch, "lib", cast, tmdbKey);

    public static string Rights(string source) => source switch
    {
        FaceReferenceSources.Operator => FaceReferenceSources.OperatorRights,
        FaceReferenceSources.Tmdb => FaceReferenceSources.TmdbRights,
        _ => FaceReferenceSources.JellyfinRights
    };

    public static Func<string, string?> TmdbEnv => name => name switch
    {
        FaceReferenceSources.TmdbPermissionVariable => "1",
        "SMARTXRAY_TMDB_KEY" => new string('a', 32),
        _ => null
    };

    public static FaceReferenceRow AddRow(RefRig rig, string identity, string name, string source, byte[] bytes, long? expires = null)
    {
        var extension = TmdbJson.ImageContentType(bytes) switch { "image/png" => ".png", "image/webp" => ".webp", _ => ".jpg" };
        var fileName = Guid.NewGuid().ToString("N") + extension;
        Directory.CreateDirectory(rig.Box.References);
        File.WriteAllBytes(Path.Combine(rig.Box.References, fileName), bytes);
        var row = new FaceReferenceRow(0, identity, name, source, fileName,
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), bytes.Length, rig.Now, expires, Rights(source), null);
        var add = rig.Store.AddFaceReference(row);
        Assert.Equal(FaceReferenceAdd.Added, add.Status);
        return add.Row!;
    }

    public static async Task<FaceUploadResult> Upload(RefRig rig, string identity, string name, byte[] bytes, string? note = null)
    {
        var result = await rig.Refs.SaveOperatorAsync(identity, new FaceUpload(name, note, Convert.ToBase64String(bytes), true));
        Assert.Equal(FaceUploadStatus.Saved, result.Status);
        return result;
    }

    public static object? Sql(string db, string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = db, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    public static long Count(string db, string sql) => Convert.ToInt64(Sql(db, sql));

    public static List<string> Columns(string db, string table)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = db, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info({table})";
        using var reader = command.ExecuteReader();
        var columns = new List<string>();
        while (reader.Read()) columns.Add(reader.GetString(1));
        return columns;
    }

    public static string Json(object value) => JsonSerializer.Serialize(value);
}

/// <summary>DispatchProxy-backed ILibraryManager for the production Jellyfin seam tests.</summary>
public class FakeLibraryProxy : DispatchProxy
{
    public Dictionary<Guid, Person> People { get; } = new();
    public List<Guid> Localized { get; } = [];
    public string LocalPath { get; set; } = "";

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        switch (targetMethod?.Name)
        {
            case "GetItemById":
                if (targetMethod.GetGenericArguments() is [var type] && type == typeof(Person) &&
                    args is [Guid id] && People.TryGetValue(id, out var person)) return person;
                return null;
            case "ConvertImageToLocal":
                var item = (Person)args![0]!;
                Localized.Add(item.Id);
                var local = new ItemImageInfo { Path = LocalPath, Type = ImageType.Primary };
                item.ImageInfos = [local];
                return Task.FromResult(local);
            default:
                return null;
        }
    }
}

public class FaceReferencesTests
{
    private const string NoRefs = "no_references";

    [Fact]
    public void Store_MigratesToUserVersion5_Additively_AndKeepsExistingData()
    {
        using var box = new RefSandbox();
        Directory.CreateDirectory(Path.GetDirectoryName(box.Db)!);
        using (var raw = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = box.Db, Pooling = false }.ToString()))
        {
            raw.Open();
            using var command = raw.CreateCommand();
            command.CommandText = "CREATE TABLE legacy_marker(value TEXT NOT NULL); INSERT INTO legacy_marker VALUES('keep'); PRAGMA user_version=3;";
            command.ExecuteNonQuery();
        }

        using var store = new Store(box.Db);
        Assert.Equal(new[] { "id", "identity", "name", "source", "file_name", "sha256", "bytes", "added", "expires", "rights", "note" },
            RefData.Columns(box.Db, "face_references"));
        Assert.Equal(6L, Convert.ToInt64(RefData.Sql(box.Db, "PRAGMA user_version")));
        Assert.Equal("keep", RefData.Sql(box.Db, "SELECT value FROM legacy_marker"));
        var added = store.AddFaceReference(new FaceReferenceRow(0, "tmdb:7", "Anna", FaceReferenceSources.Operator,
            new string('a', 32) + ".jpg", new string('b', 64), 123, RefData.Clock, null, FaceReferenceSources.OperatorRights, null));
        Assert.Equal(FaceReferenceAdd.Added, added.Status);
        Assert.Single(store.FaceReferences("tmdb:7"));
        Assert.Equal(6L, Convert.ToInt64(RefData.Sql(box.Db, "PRAGMA user_version")));
    }

    [Fact]
    public void Store_EnforcesRightsExpirySizeFileNameAndEightPerIdentity()
    {
        using var rig = new RefRig();
        const string identity = "tmdb:7";
        FaceReferenceRow Row(string source, int index, string? rights = null, long? expires = null,
            long bytes = 100, long added = RefData.Clock, string? fileName = null, string? sha = null) =>
            new(0, identity, "Anna", source, fileName ?? $"{index:x32}.jpg", sha ?? index.ToString("x64"), bytes, added, expires,
                rights ?? RefData.Rights(source), null);

        Assert.Equal(FaceReferenceAdd.Invalid, rig.Store.AddFaceReference(Row(FaceReferenceSources.Operator, 0, rights: "wrong")).Status);
        Assert.Equal(FaceReferenceAdd.Invalid, rig.Store.AddFaceReference(Row("other", 0)).Status);
        Assert.Equal(FaceReferenceAdd.Invalid, rig.Store.AddFaceReference(Row(FaceReferenceSources.Operator, 0, expires: RefData.Clock + 1)).Status);
        Assert.Equal(FaceReferenceAdd.Invalid, rig.Store.AddFaceReference(Row(FaceReferenceSources.Tmdb, 0)).Status);
        Assert.Equal(FaceReferenceAdd.Invalid, rig.Store.AddFaceReference(Row(FaceReferenceSources.Tmdb, 0, expires: RefData.Clock + Store.FaceReferenceTmdbMaxAgeSeconds + 1)).Status);
        Assert.Equal(FaceReferenceAdd.Invalid, rig.Store.AddFaceReference(Row(FaceReferenceSources.Operator, 0, bytes: 0)).Status);
        Assert.Equal(FaceReferenceAdd.Invalid, rig.Store.AddFaceReference(Row(FaceReferenceSources.Operator, 0, bytes: FaceReferenceSources.MaxReferenceBytes + 1)).Status);
        Assert.Equal(FaceReferenceAdd.Invalid, rig.Store.AddFaceReference(Row(FaceReferenceSources.Operator, 0, fileName: "../escape.jpg")).Status);
        Assert.Equal(FaceReferenceAdd.Invalid, rig.Store.AddFaceReference(Row(FaceReferenceSources.Operator, 0, sha: "zz")).Status);
        Assert.Equal(FaceReferenceAdd.Invalid, rig.Store.AddFaceReference(Row(FaceReferenceSources.Operator, 0, added: 0)).Status);
        Assert.Equal(FaceReferenceAdd.Invalid, rig.Store.AddFaceReference(new FaceReferenceRow(0, "nonsense", "Anna", FaceReferenceSources.Operator,
            new string('a', 32) + ".jpg", new string('b', 64), 100, RefData.Clock, null, FaceReferenceSources.OperatorRights, null)).Status);

        var first = rig.Store.AddFaceReference(Row(FaceReferenceSources.Operator, 0));
        Assert.Equal(FaceReferenceAdd.Added, first.Status);
        Assert.Equal(1, first.Row!.Id);
        Assert.Equal("tmdb:7", first.Row.Identity);
        Assert.Equal(FaceReferenceSources.OperatorRights, first.Row.Rights);
        // Duplicate image content within the same source is reported instead of stored twice.
        var duplicate = rig.Store.AddFaceReference(Row(FaceReferenceSources.Operator, 0));
        Assert.Equal(FaceReferenceAdd.Duplicate, duplicate.Status);
        Assert.Equal(first.Row.Id, duplicate.Row!.Id);
        // The same bytes from another source stay allowed; an operator upload is never hidden
        // behind an automatically imported Jellyfin image.
        Assert.Equal(FaceReferenceAdd.Added, rig.Store.AddFaceReference(Row(FaceReferenceSources.Jellyfin, 0)).Status);
        Assert.Equal(FaceReferenceAdd.Added, rig.Store.AddFaceReference(Row(FaceReferenceSources.Tmdb, 0,
            expires: RefData.Clock + Store.FaceReferenceTmdbMaxAgeSeconds)).Status);
        // Non-managed sources never get an expiry.
        Assert.Equal(FaceReferenceAdd.Invalid, rig.Store.AddFaceReference(Row(FaceReferenceSources.JellyfinCache, 5, expires: RefData.Clock + 10)).Status);
        Assert.Equal(FaceReferenceAdd.Added, rig.Store.AddFaceReference(Row(FaceReferenceSources.JellyfinCache, 5)).Status);

        int index = 6;
        while (rig.Store.FaceReferenceCount(identity, RefData.Clock) < FaceReferenceSources.MaxReferencesPerActor)
            Assert.Equal(FaceReferenceAdd.Added, rig.Store.AddFaceReference(Row(FaceReferenceSources.Operator, index++)).Status);
        Assert.Equal(8, rig.Store.FaceReferenceCount(identity, RefData.Clock));
        Assert.Equal(FaceReferenceAdd.Limit, rig.Store.AddFaceReference(Row(FaceReferenceSources.Operator, index++)).Status);
        Assert.Equal(8, rig.Store.FaceReferences(identity).Length);
        // Another identity is independent.
        Assert.Equal(FaceReferenceAdd.Added, rig.Store.AddFaceReference(Row(FaceReferenceSources.Operator, 99) with { Identity = "jf:" + new string('c', 32) }).Status);

        // Expired TMDB rows do not count towards the limit and are purged for their files.
        using var rig2 = new RefRig();
        var expiring = rig2.Store.AddFaceReference(Row(FaceReferenceSources.Tmdb, 1, expires: RefData.Clock + 10));
        Assert.Equal(FaceReferenceAdd.Added, expiring.Status);
        for (int i = 0; i < 7; i++)
            Assert.Equal(FaceReferenceAdd.Added, rig2.Store.AddFaceReference(Row(FaceReferenceSources.Operator, i + 20)).Status);
        Assert.Equal(FaceReferenceAdd.Limit, rig2.Store.AddFaceReference(Row(FaceReferenceSources.Operator, 40)).Status);
        Assert.Equal(7, rig2.Store.FaceReferenceCount(identity, RefData.Clock + 11));
        Assert.Equal(FaceReferenceAdd.Added, rig2.Store.AddFaceReference(Row(FaceReferenceSources.Operator, 40, added: RefData.Clock + 11)).Status);
        var purged = rig2.Store.PurgeExpiredFaceReferences(RefData.Clock + 11);
        Assert.Equal(expiring.Row!.Id, Assert.Single(purged).Id);
        Assert.Null(rig2.Store.FaceReference(identity, expiring.Row.Id));
        Assert.Equal(8, rig2.Store.FaceReferences(identity).Length);
    }

    [Fact]
    public async Task ExpiredTmdbReferences_AreNotUsed_AndArePurgedWithTheirFiles()
    {
        using var rig = new RefRig();
        rig.Env = RefData.TmdbEnv;
        var anna = RefData.Person(1);
        rig.Images.Add(anna, tmdb: 7);
        var media = RefData.Media("A", [RefData.LocalActor("Anna", anna, "Heldin")]);
        var settings = new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = true };
        var row = RefData.AddRow(rig, "tmdb:7", "Anna", FaceReferenceSources.Tmdb, RefData.Jpeg(1, 2), RefData.Clock + 10);
        var file = Path.Combine(rig.Box.References, row.FileName);
        Assert.True(File.Exists(file));

        var actor = Assert.Single((await rig.Refs.DescribeAsync(media, settings)).Actors);
        var info = Assert.Single(actor.References);
        Assert.Equal(row.Id, info.Id);
        Assert.Equal(FaceReferenceSources.Tmdb, info.Source);
        Assert.Equal(FaceReferenceSources.TmdbRights, info.Rights);
        Assert.Equal(RefData.Clock + 10, info.Expires);
        Assert.Empty(actor.Gaps);
        Assert.Single((await rig.Refs.CandidatesAsync(media, settings)).Single().Portraits);

        // A completed hit that was produced with the soon-to-expire reference must not survive
        // its expiry; cleaning the expired reference discards completed windows and views.
        rig.Store.Observe(media, false, false);
        var creditKey = media.Cast[0].Key;
        Assert.Equal(FaceRequest.Queued, rig.Store.QueueFace(media, 5_000, true, .55, false));
        while (rig.Store.Next([]) is { } job) rig.Store.End(job);
        Assert.True(rig.Store.CompleteFace(rig.Store.NextFace([])!, media,
            [new Appearance(3000, 8000, creditKey, .72, "Lokaler Gesichtsabgleich · Trickplay")]));
        Assert.True(rig.Store.Read(media).Lookup(media, 4_000, null, .5, .70).InScene);
        Assert.Equal(1, RefData.Count(rig.Box.Db, "SELECT count(*) FROM face_windows WHERE pending=0"));

        rig.Now = RefData.Clock + 11;
        actor = Assert.Single((await rig.Refs.DescribeAsync(media, settings)).Actors);
        Assert.Empty(actor.References);
        Assert.Equal(new[] { NoRefs, "jellyfin_disabled", "tmdb_not_fetched" }, actor.Gaps);
        Assert.False(File.Exists(file));
        Assert.Empty(rig.Store.FaceReferences("tmdb:7"));
        Assert.Empty((await rig.Refs.CandidatesAsync(media, settings)).Single().Portraits);
        Assert.Empty(rig.Handler.Requests); // expiry never triggers a network request
        Assert.Equal(0, RefData.Count(rig.Box.Db, "SELECT count(*) FROM face_windows WHERE pending=0"));
        Assert.False(rig.Store.Read(media).Lookup(media, 4_000, null, .5, .70).InScene);
    }

    [Fact]
    public async Task OperatorUpload_Validates_AndStoresOnlyManagedImages()
    {
        using var rig = new RefRig();
        var anna = RefData.Person(1);
        rig.Images.Add(anna);
        var jf = "jf:" + anna.ToString("N");

        Assert.Equal(FaceUploadStatus.RightsRequired, (await rig.Refs.SaveOperatorAsync("tmdb:7",
            new FaceUpload("Anna", null, Convert.ToBase64String(RefData.Jpeg(1)), false))).Status);
        Assert.Equal(FaceUploadStatus.Invalid, (await rig.Refs.SaveOperatorAsync("not-an-identity",
            new FaceUpload("Anna", null, Convert.ToBase64String(RefData.Jpeg(1)), true))).Status);
        Assert.Equal(FaceUploadStatus.Invalid, (await rig.Refs.SaveOperatorAsync("tmdb:7",
            new FaceUpload("", null, Convert.ToBase64String(RefData.Jpeg(1)), true))).Status);
        Assert.Equal(FaceUploadStatus.Invalid, (await rig.Refs.SaveOperatorAsync("tmdb:7",
            new FaceUpload("Anna", null, "!!! not base64 !!!", true))).Status);
        Assert.Equal(FaceUploadStatus.Invalid, (await rig.Refs.SaveOperatorAsync("tmdb:7",
            new FaceUpload("Anna", null, Convert.ToBase64String("hello"u8.ToArray()), true))).Status);
        Assert.Equal(FaceUploadStatus.Invalid, (await rig.Refs.SaveOperatorAsync("tmdb:7",
            new FaceUpload("Anna", null, Convert.ToBase64String(RefData.Jpeg(1)), true) with { Note = new string('n', 301) })).Status);
        Assert.Equal(FaceUploadStatus.Invalid, (await rig.Refs.SaveOperatorAsync("tmdb:7",
            new FaceUpload("Anna", null, null, true))).Status);
        // A syntactically valid jf: identity without a Jellyfin person is unknown.
        Assert.Equal(FaceUploadStatus.NotFound, (await rig.Refs.SaveOperatorAsync("jf:" + RefData.Person(99).ToString("N"),
            new FaceUpload("Niemand", null, Convert.ToBase64String(RefData.Jpeg(1)), true))).Status);
        Assert.Empty(rig.Store.FaceReferences("tmdb:7"));
        Assert.False(Directory.Exists(rig.Box.References) && Directory.GetFiles(rig.Box.References).Length > 0);

        var big = new byte[FaceReferenceSources.MaxReferenceBytes + 1];
        big[0] = 0xFF;
        big[1] = 0xD8;
        big[2] = 0xFF;
        Assert.Equal(FaceUploadStatus.TooLarge, (await rig.Refs.SaveOperatorAsync("tmdb:7",
            new FaceUpload("Anna", null, Convert.ToBase64String(big), true))).Status);
        Assert.Empty(rig.Store.FaceReferences("tmdb:7"));

        // tmdb: and name: identities are accepted without a local Jellyfin person.
        var image = RefData.Jpeg(1, 2, 3);
        var saved = await rig.Refs.SaveOperatorAsync("tmdb:7", new FaceUpload(" Anna ", " von Admin ", Convert.ToBase64String(image), true));
        Assert.Equal(FaceUploadStatus.Saved, saved.Status);
        Assert.Equal(FaceReferenceSources.Operator, saved.Reference!.Source);
        Assert.NotNull(saved.Reference.Id);
        var row = Assert.Single(rig.Store.FaceReferences("tmdb:7"));
        Assert.Equal("Anna", row.Name);
        Assert.Equal("von Admin", row.Note);
        Assert.Equal(FaceReferenceSources.OperatorRights, row.Rights);
        Assert.Null(row.Expires);
        Assert.Equal(RefData.Clock, row.Added);
        var file = Path.Combine(rig.Box.References, row.FileName);
        Assert.Equal(image, await File.ReadAllBytesAsync(file));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(image)).ToLowerInvariant(), row.Sha256);
        Assert.Single(Directory.GetFiles(rig.Box.References)); // no temporary files remain
        // Re-uploading identical bytes is idempotent and consumes no extra slot.
        var again = await rig.Refs.SaveOperatorAsync("tmdb:7", new FaceUpload("Anna", null, Convert.ToBase64String(image), true));
        Assert.Equal(FaceUploadStatus.Saved, again.Status);
        Assert.Equal(saved.Reference.Id, again.Reference!.Id);
        Assert.Single(rig.Store.FaceReferences("tmdb:7"));
        Assert.Single(Directory.GetFiles(rig.Box.References));

        // PNG and WebP are accepted with matching managed extensions.
        Assert.Equal(FaceUploadStatus.Saved, (await rig.Refs.SaveOperatorAsync("tmdb:8",
            new FaceUpload("Ben", null, Convert.ToBase64String(RefData.Png(1)), true))).Status);
        Assert.Equal(FaceUploadStatus.Saved, (await rig.Refs.SaveOperatorAsync("tmdb:9",
            new FaceUpload("Cara", null, Convert.ToBase64String(RefData.Webp(1)), true))).Status);
        Assert.EndsWith(".png", Assert.Single(rig.Store.FaceReferences("tmdb:8")).FileName);
        Assert.EndsWith(".webp", Assert.Single(rig.Store.FaceReferences("tmdb:9")).FileName);

        // name:<hash> identity: the name-only local credit resolves to the same identity as the upload.
        var nameOnly = RefData.NameOnly("Namenlos", "Statist");
        var media = RefData.Media("N", [nameOnly]);
        var nameIdentity = Assert.Single((await rig.Refs.CandidatesAsync(media, new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = false }))).Identity;
        Assert.Matches("^name:[0-9a-f]{32}$", nameIdentity);
        await RefData.Upload(rig, nameIdentity, "Namenlos", RefData.Jpeg(4, 4));
        var named = Assert.Single(await rig.Refs.CandidatesAsync(media, new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = false }));
        Assert.Equal(nameIdentity, named.Identity);
        Assert.Equal(new[] { FaceReferenceSources.Operator }, named.Sources);
        Assert.Single(named.Portraits);
        Assert.Empty(named.Gaps);

        // Eight references per identity; the ninth is rejected without touching existing files.
        for (int i = 0; i < 8; i++)
            Assert.Equal(FaceUploadStatus.Saved, (await rig.Refs.SaveOperatorAsync("tmdb:50",
                new FaceUpload("Viele", null, Convert.ToBase64String(RefData.Jpeg((byte)i, 50)), true))).Status);
        var before = Directory.GetFiles(rig.Box.References).Length;
        Assert.Equal(FaceUploadStatus.TooMany, (await rig.Refs.SaveOperatorAsync("tmdb:50",
            new FaceUpload("Viele", null, Convert.ToBase64String(RefData.Jpeg(200, 50)), true))).Status);
        Assert.Equal(8, rig.Store.FaceReferences("tmdb:50").Length);
        Assert.Equal(before, Directory.GetFiles(rig.Box.References).Length);

        // The admin view contains metadata only: no paths, file names, hashes or bytes.
        var guid = RefData.Person(2);
        rig.Images.Add(guid, tmdb: 7);
        var viewActor = Assert.Single((await rig.Refs.DescribeAsync(RefData.Media("V", [RefData.LocalActor("Anna", guid)]),
            new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = false })).Actors);
        Assert.Equal(row.Id, Assert.Single(viewActor.References).Id);
        var json = RefData.Json(await rig.Refs.DescribeAsync(RefData.Media("V", [RefData.LocalActor("Anna", guid)]),
            new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = false }));
        Assert.DoesNotContain(row.FileName, json, StringComparison.Ordinal);
        Assert.DoesNotContain(row.Sha256, json, StringComparison.Ordinal);
        Assert.DoesNotContain(rig.Box.References, json, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(image), json, StringComparison.Ordinal);
        Assert.DoesNotContain("file_name", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sha256", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"path\"", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task UploadDeleteAndReset_DiscardCompletedFaceWindows_AndInvalidateCachedViews()
    {
        using var rig = new RefRig();
        var anna = RefData.Person(1);
        rig.Images.Add(anna);
        var credit = RefData.LocalActor("Anna", anna, "Heldin");
        var media = RefData.Media("A", [credit]);
        rig.Store.Observe(media, false, false);
        var source = "Lokaler Gesichtsabgleich · Trickplay";
        var hit = new Appearance(3000, 8000, credit.Key, .72, source);

        Appearance[] CompleteWindow()
        {
            Assert.Equal(FaceRequest.Queued, rig.Store.QueueFace(media, 5_000, true, .55, false));
            while (rig.Store.Next([]) is { } job) rig.Store.End(job);
            var window = rig.Store.NextFace([])!;
            Assert.True(rig.Store.CompleteFace(window, media, [hit]));
            Assert.True(rig.Store.Read(media).Lookup(media, 4_000, null, .5, .70).InScene);
            Assert.Equal(1, RefData.Count(rig.Box.Db, "SELECT count(*) FROM face_windows WHERE pending=0"));
            return [hit];
        }

        CompleteWindow();
        var jf = "jf:" + anna.ToString("N");
        var upload = await RefData.Upload(rig, jf, "Anna", RefData.Jpeg(7, 7));
        Assert.Equal(0, RefData.Count(rig.Box.Db, "SELECT count(*) FROM face_windows WHERE pending=0"));
        Assert.False(rig.Store.Read(media).Lookup(media, 4_000, null, .5, .70).InScene);

        CompleteWindow();
        Assert.True(rig.Refs.DeleteManaged(jf, upload.Reference!.Id!.Value));
        Assert.Equal(0, RefData.Count(rig.Box.Db, "SELECT count(*) FROM face_windows WHERE pending=0"));
        Assert.False(rig.Store.Read(media).Lookup(media, 4_000, null, .5, .70).InScene);

        // Admin reset discards completed AND pending/running windows, so an in-flight window
        // can no longer complete with revoked references.
        CompleteWindow();
        Assert.Equal(FaceRequest.Queued, rig.Store.QueueFace(media, 65_000, true, .55, false));
        Assert.Equal(1, RefData.Count(rig.Box.Db, "SELECT count(*) FROM face_windows WHERE pending=0"));
        Assert.Equal(1, RefData.Count(rig.Box.Db, "SELECT count(*) FROM face_windows WHERE pending=1"));
        rig.Refs.Reset();
        Assert.Equal(0, RefData.Count(rig.Box.Db, "SELECT count(*) FROM face_windows WHERE pending=0"));
        Assert.Equal(0, RefData.Count(rig.Box.Db, "SELECT count(*) FROM face_windows"));
        Assert.False(rig.Store.Read(media).Lookup(media, 4_000, null, .5, .70).InScene);
    }

    [Fact]
    public async Task AutomaticJellyfinImports_DiscardOnlyCompletedWindows_AndOnlyWhenAReferenceWasAdded()
    {
        using var rig = new RefRig();
        var anna = RefData.Person(1);
        var ben = RefData.Person(2);
        rig.Images.Add(anna, image: RefData.Jpeg(1, 2));
        rig.Images.Add(ben, image: null);
        var a = RefData.LocalActor("Anna", anna, "Heldin");
        var b = RefData.LocalActor("Ben", ben, "Pilot");
        var media = RefData.Media("A", [a, b]);
        rig.Store.Observe(media, false, false);
        var settings = new Settings { FaceJellyfinReferences = true, FaceTmdbReferences = false };
        var hit = new Appearance(3000, 8000, a.Key, .72, "Lokaler Gesichtsabgleich · Trickplay");

        // First resolution imports Anna's Jellyfin primary image (one new reference).
        var candidates = await rig.Refs.CandidatesAsync(media, settings);
        Assert.Equal(new[] { FaceReferenceSources.Jellyfin }, candidates[0].Sources);
        Assert.Empty(candidates[1].Sources);
        Assert.Single(rig.Store.FaceReferences("jf:" + anna.ToString("N")));

        // A completed result and a pending window exist. Re-reading without new imports must
        // keep both (no self-invalidation loop).
        Assert.Equal(FaceRequest.Queued, rig.Store.QueueFace(media, 5_000, true, .55, false));
        while (rig.Store.Next([]) is { } job) rig.Store.End(job);
        var first = rig.Store.NextFace([])!;
        Assert.True(rig.Store.CompleteFace(first, media, [hit]));
        Assert.Equal(FaceRequest.Queued, rig.Store.QueueFace(media, 65_000, true, .55, false));
        Assert.Equal(1, RefData.Count(rig.Box.Db, "SELECT count(*) FROM face_windows WHERE pending=1"));
        Assert.Equal(1, RefData.Count(rig.Box.Db, "SELECT count(*) FROM face_windows WHERE pending=0"));
        Assert.True(rig.Store.Read(media).Lookup(media, 4_000, null, .5, .70).InScene);
        await rig.Refs.CandidatesAsync(media, settings);
        Assert.Equal(1, RefData.Count(rig.Box.Db, "SELECT count(*) FROM face_windows WHERE pending=1"));
        Assert.Equal(1, RefData.Count(rig.Box.Db, "SELECT count(*) FROM face_windows WHERE pending=0"));
        Assert.True(rig.Store.Read(media).Lookup(media, 4_000, null, .5, .70).InScene);

        // Ben's legacy portrait is a genuinely new import: completed results are discarded, the
        // pending window is kept and will run against the new reference set.
        Directory.CreateDirectory(rig.Box.Legacy);
        await File.WriteAllBytesAsync(Path.Combine(rig.Box.Legacy, ben.ToString("N") + ".jpg"), RefData.Jpeg(8, 8));
        candidates = await rig.Refs.CandidatesAsync(media, settings);
        Assert.Equal(new[] { FaceReferenceSources.JellyfinCache }, candidates[1].Sources);
        Assert.Equal(1, RefData.Count(rig.Box.Db, "SELECT count(*) FROM face_windows WHERE pending=1"));
        Assert.Equal(0, RefData.Count(rig.Box.Db, "SELECT count(*) FROM face_windows WHERE pending=0"));
        Assert.False(rig.Store.Read(media).Lookup(media, 4_000, null, .5, .70).InScene);
        // The kept pending window is still runnable.
        while (rig.Store.Next([]) is { } job) rig.Store.End(job);
        var pending = rig.Store.NextFace([])!;
        Assert.Equal(60_000, pending.StartMs);
    }

    [Fact]
    public async Task DeleteManaged_RemovesOperatorAndTmdbReferences_WithFiles_AndRejectsUnknownOrNonManaged()
    {
        using var rig = new RefRig();
        var op = await RefData.Upload(rig, "tmdb:7", "Anna", RefData.Jpeg(1));
        var opId = op.Reference!.Id!.Value;
        var opFile = Path.Combine(rig.Box.References, rig.Store.FaceReference("tmdb:7", opId)!.FileName);
        Assert.True(File.Exists(opFile));
        Assert.True(rig.Refs.DeleteManaged("tmdb:7", opId));
        Assert.False(File.Exists(opFile));
        Assert.Empty(rig.Store.FaceReferences("tmdb:7"));
        Assert.False(rig.Refs.DeleteManaged("tmdb:7", opId));
        Assert.False(rig.Refs.DeleteManaged("not-an-identity", 1));
        Assert.False(rig.Refs.DeleteManaged("tmdb:7", 123456));

        var tmdb = RefData.AddRow(rig, "tmdb:8", "Ben", FaceReferenceSources.Tmdb, RefData.Jpeg(2, 2),
            rig.Now + Store.FaceReferenceTmdbMaxAgeSeconds);
        var tmdbFile = Path.Combine(rig.Box.References, tmdb.FileName);
        Assert.True(File.Exists(tmdbFile));
        // TMDB references are deletable even when the TMDB source is not enabled/permitted.
        Assert.True(rig.Refs.DeleteManaged("tmdb:8", tmdb.Id));
        Assert.False(File.Exists(tmdbFile));
        Assert.Empty(rig.Store.FaceReferences("tmdb:8"));

        var auto = RefData.AddRow(rig, "tmdb:9", "Cara", FaceReferenceSources.Jellyfin, RefData.Jpeg(3, 3));
        Assert.False(rig.Refs.DeleteManaged("tmdb:9", auto.Id));
        Assert.Single(rig.Store.FaceReferences("tmdb:9"));
        Assert.True(File.Exists(Path.Combine(rig.Box.References, auto.FileName)));
    }

    [Fact]
    public async Task DeleteAllTmdbReferences_RemovesOnlyTmdbRowsAndFiles_AndResetsResults()
    {
        using var rig = new RefRig();
        var anna = RefData.Person(1);
        rig.Images.Add(anna);
        var keptOperator = await RefData.Upload(rig, "tmdb:7", "Anna", RefData.Jpeg(1));
        var tmdb1 = RefData.AddRow(rig, "tmdb:7", "Anna", FaceReferenceSources.Tmdb, RefData.Jpeg(2),
            rig.Now + Store.FaceReferenceTmdbMaxAgeSeconds);
        var tmdb2 = RefData.AddRow(rig, "tmdb:8", "Ben", FaceReferenceSources.Tmdb, RefData.Jpeg(3),
            rig.Now + Store.FaceReferenceTmdbMaxAgeSeconds);
        var jfRow = RefData.AddRow(rig, "jf:" + anna.ToString("N"), "Anna", FaceReferenceSources.Jellyfin, RefData.Jpeg(4));
        var operatorFile = Path.Combine(rig.Box.References, rig.Store.FaceReference("tmdb:7", keptOperator.Reference!.Id!.Value)!.FileName);
        var tmdbFile1 = Path.Combine(rig.Box.References, tmdb1.FileName);
        var tmdbFile2 = Path.Combine(rig.Box.References, tmdb2.FileName);
        var jfFile = Path.Combine(rig.Box.References, jfRow.FileName);

        Assert.Equal(2, rig.Refs.DeleteAllTmdbReferences());
        Assert.False(File.Exists(tmdbFile1));
        Assert.False(File.Exists(tmdbFile2));
        Assert.True(File.Exists(operatorFile));
        Assert.True(File.Exists(jfFile));
        var remainingAnna = rig.Store.FaceReferences("tmdb:7");
        Assert.Equal(FaceReferenceSources.Operator, Assert.Single(remainingAnna).Source);
        Assert.Empty(rig.Store.FaceReferences("tmdb:8"));
        Assert.Equal(FaceReferenceSources.Jellyfin, Assert.Single(rig.Store.FaceReferences("jf:" + anna.ToString("N"))).Source);
        Assert.Equal(0, rig.Refs.DeleteAllTmdbReferences());
        Assert.True(File.Exists(operatorFile));
        Assert.True(File.Exists(jfFile));
    }

    [Fact]
    public async Task Candidates_GroupMultipleCreditsPerActor_AndUseTheFirstCreditAsCanonicalKey()
    {
        using var rig = new RefRig();
        var anna = RefData.Person(1);
        var ben = RefData.Person(2);
        rig.Images.Add(anna);
        rig.Images.Add(ben);
        var a1 = RefData.LocalActor("Anna", anna, "Heldin");
        var a2 = new Credit("jf-" + anna.ToString("N") + "-zweiteRolle", "Anna", "Doppelgängerin", ImageId: anna.ToString("N"));
        var b1 = RefData.LocalActor("Ben", ben, "Pilot");
        var media = RefData.Media("A", [a1, a2, b1]);
        await RefData.Upload(rig, "jf:" + anna.ToString("N"), "Anna", RefData.Jpeg(1));
        await RefData.Upload(rig, "jf:" + ben.ToString("N"), "Ben", RefData.Jpeg(2));
        var settings = new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = false };

        var candidates = await rig.Refs.CandidatesAsync(media, settings);
        Assert.Equal(2, candidates.Length);
        var first = candidates[0];
        Assert.Equal("jf:" + anna.ToString("N"), first.Identity);
        Assert.Equal("Anna", first.Name);
        Assert.Equal("Heldin", first.Role);
        Assert.Equal(a1.Key, first.Key);
        Assert.Equal(anna.ToString("N"), first.JellyfinId);
        Assert.True(first.InJellyfin);
        Assert.False(first.InTmdb);
        Assert.Null(first.TmdbId);
        Assert.Equal(new[] { FaceReferenceSources.Operator }, first.Sources);
        var portrait = Assert.Single(first.Portraits);
        Assert.Equal(a1.Key, portrait.Key);
        Assert.StartsWith(rig.Box.References + Path.DirectorySeparatorChar, portrait.Path);
        Assert.True(File.Exists(portrait.Path));
        Assert.Empty(first.Gaps);
        // Every credit stays in the media cast for display; the second role is not a second candidate.
        Assert.Contains(a2, media.Cast);
        Assert.DoesNotContain(candidates, c => c.Key == a2.Key);
        Assert.Equal(b1.Key, candidates[1].Key);
        Assert.Single(candidates[1].Portraits);
        Assert.Equal(b1.Key, candidates[1].Portraits[0].Key);
    }

    [Fact]
    public async Task Candidates_LocalizeJellyfinPortraitOnce_AndImportLegacyCacheReadOnly()
    {
        using var rig = new RefRig();
        var anna = RefData.Person(1);
        rig.Images.Add(anna, image: RefData.Jpeg(1, 2, 3));
        var a = RefData.LocalActor("Anna", anna, "Heldin");
        var media = RefData.Media("A", [a]);
        var enabled = new Settings { FaceJellyfinReferences = true, FaceTmdbReferences = false };

        var actor = Assert.Single(await rig.Refs.CandidatesAsync(media, enabled));
        Assert.Equal(new[] { FaceReferenceSources.Jellyfin }, actor.Sources);
        Assert.Empty(actor.Gaps);
        var portrait = Assert.Single(actor.Portraits);
        Assert.Equal(a.Key, portrait.Key);
        Assert.True(File.Exists(portrait.Path));
        Assert.StartsWith(Path.Combine(rig.Box.Data, "smart-xray", "references") + Path.DirectorySeparatorChar, portrait.Path);
        Assert.Equal(1, rig.Images.Calls[anna]);
        var row = Assert.Single(rig.Store.FaceReferences("jf:" + anna.ToString("N")));
        Assert.Equal(FaceReferenceSources.Jellyfin, row.Source);
        Assert.Equal(FaceReferenceSources.JellyfinRights, row.Rights);
        Assert.Null(row.Expires);
        Assert.Equal(RefData.Jpeg(1, 2, 3), await File.ReadAllBytesAsync(portrait.Path));

        // Stored Jellyfin image is reused without another localisation attempt.
        var again = Assert.Single(await rig.Refs.CandidatesAsync(media, enabled));
        Assert.Equal(1, rig.Images.Calls[anna]);
        Assert.Single(again.Portraits);
        var view = await rig.Refs.DescribeAsync(media, enabled);
        var info = Assert.Single(Assert.Single(view.Actors).References);
        Assert.Null(info.Id); // automatically imported references are not deletable through the admin API
        Assert.Equal(FaceReferenceSources.Jellyfin, info.Source);
        Assert.Equal(FaceReferenceSources.JellyfinRights, info.Rights);

        // Legacy portrait: read-only source, copied into the managed directory, never modified.
        var ben = RefData.Person(2);
        rig.Images.Add(ben, image: null);
        var b = RefData.LocalActor("Ben", ben, "Pilot");
        Directory.CreateDirectory(rig.Box.Legacy);
        var legacyBytes = RefData.Jpeg(9, 9, 9);
        var legacy = Path.Combine(rig.Box.Legacy, ben.ToString("N") + ".jpg");
        await File.WriteAllBytesAsync(legacy, legacyBytes);
        var media2 = RefData.Media("B", [b]);
        var second = Assert.Single(await rig.Refs.CandidatesAsync(media2, enabled));
        Assert.Equal(new[] { FaceReferenceSources.JellyfinCache }, second.Sources);
        var legacyPortrait = Assert.Single(second.Portraits);
        Assert.NotEqual(legacy, legacyPortrait.Path);
        Assert.True(File.Exists(legacyPortrait.Path));
        Assert.Equal(legacyBytes, await File.ReadAllBytesAsync(legacy));
        Assert.Equal(legacyBytes, await File.ReadAllBytesAsync(legacyPortrait.Path));
        var legacyRow = Assert.Single(rig.Store.FaceReferences("jf:" + ben.ToString("N")));
        Assert.Equal(FaceReferenceSources.JellyfinCache, legacyRow.Source);
        Assert.Equal(FaceReferenceSources.JellyfinRights, legacyRow.Rights);
        Assert.False(rig.Refs.DeleteManaged("jf:" + ben.ToString("N"), legacyRow.Id));
        Assert.True(File.Exists(legacyPortrait.Path));
        Assert.True(File.Exists(legacy));
        // The legacy portrait is imported only once even though the Jellyfin source has no image.
        await rig.Refs.CandidatesAsync(media2, enabled);
        Assert.Single(rig.Store.FaceReferences("jf:" + ben.ToString("N")));
    }

    [Fact]
    public async Task DisabledJellyfinSource_IgnoresStoredPortraits_WhileOperatorUploadsStayUsable()
    {
        using var rig = new RefRig();
        var anna = RefData.Person(1);
        rig.Images.Add(anna, image: RefData.Jpeg(1));
        var media = RefData.Media("A", [RefData.LocalActor("Anna", anna, "Heldin")]);
        var enabled = new Settings { FaceJellyfinReferences = true, FaceTmdbReferences = false };
        var disabled = new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = false };

        Assert.Equal(new[] { FaceReferenceSources.Jellyfin }, Assert.Single(await rig.Refs.CandidatesAsync(media, enabled)).Sources);
        var calls = rig.Images.Calls[anna];
        var actor = Assert.Single(await rig.Refs.CandidatesAsync(media, disabled));
        Assert.Empty(actor.Portraits);
        Assert.Empty(actor.Sources);
        Assert.Equal(calls, rig.Images.Calls[anna]); // disabled source is never localised
        Assert.Equal(new[] { NoRefs, "jellyfin_disabled" }, actor.Gaps);
        var view = await rig.Refs.DescribeAsync(media, disabled);
        Assert.False(view.JellyfinEnabled);
        Assert.Empty(Assert.Single(view.Actors).References);
        Assert.Equal(new[] { NoRefs, "jellyfin_disabled" }, Assert.Single(view.Actors).Gaps);

        // Operator uploads are independent of both external sources.
        await RefData.Upload(rig, "jf:" + anna.ToString("N"), "Anna", RefData.Jpeg(5, 5));
        actor = Assert.Single(await rig.Refs.CandidatesAsync(media, disabled));
        Assert.Equal(new[] { FaceReferenceSources.Operator }, actor.Sources);
        Assert.Empty(actor.Gaps);
        var portrait = Assert.Single(actor.Portraits);
        Assert.Equal(FaceReferenceSources.Operator, Assert.Single(rig.Store.FaceReferences("jf:" + anna.ToString("N")),
            r => r.FileName == Path.GetFileName(portrait.Path)).Source);
        Assert.Equal(calls, rig.Images.Calls[anna]);
    }

    [Fact]
    public async Task Candidates_MapJellyfinTmdbIds_AndAddDisplayExtras_WithoutAnyHttp()
    {
        using var rig = new RefRig(_ => throw new InvalidOperationException("candidate resolution must not use HTTP"));
        var anna = RefData.Person(1);
        var ben = RefData.Person(2);
        var cara = RefData.Person(3);
        rig.Images.Add(anna, tmdb: 500);
        rig.Images.Add(ben, tmdb: 501);
        rig.Images.Add(cara);
        var a = RefData.LocalActor("Anna", anna, "Heldin");
        var b = RefData.LocalActor("Ben", ben, "Pilot");
        var c = RefData.LocalActor("Cara", cara, "Ärztin");
        var media = RefData.Media("A", [a, b, c], "movie:tmdb:550");
        rig.Store.SaveTmdbOk("movie:tmdb:550", TmdbJson.Encode([
            new TmdbCredit(600, "Dora", "Gast", "/dora1.jpg", 0),
            new TmdbCredit(601, "Anna", "Andere", "/anna.jpg", 1),      // local name: no extra
            new TmdbCredit(501, "Ben Anders", "Rolle", "/ben.jpg", 2),  // local TMDB id: no extra
            new TmdbCredit(600, "Dora Doppelt", "Rolle", "/dora2.jpg", 3), // duplicate person id
            new TmdbCredit(602, "Eli", "Gast", "/eli.jpg", 4),
            new TmdbCredit(603, "Dora", "Andere", "/dora3.jpg", 5)      // other role: display allows it
        ]), RefData.Clock);
        rig.Env = RefData.TmdbEnv;
        var settings = new Settings { Tmdb = true, FaceJellyfinReferences = false, FaceTmdbReferences = true };

        var candidates = await rig.Refs.CandidatesAsync(media, settings);
        Assert.Empty(rig.Handler.Requests); // fully permitted, yet candidate resolution never fetches TMDB
        Assert.Equal(6, candidates.Length);
        Assert.Equal(new[] { "tmdb:500", "tmdb:501", "jf:" + cara.ToString("N"), "tmdb:600", "tmdb:602", "tmdb:603" },
            candidates.Select(x => x.Identity).ToArray());
        var mapped = candidates[0];
        Assert.Equal(a.Key, mapped.Key);
        Assert.Equal("Anna", mapped.Name);
        Assert.Equal(anna.ToString("N"), mapped.JellyfinId);
        Assert.Equal(500, mapped.TmdbId);
        Assert.True(mapped.InJellyfin);
        Assert.True(mapped.InTmdb);
        Assert.Equal(new[] { NoRefs, "jellyfin_disabled", "tmdb_not_fetched" }, mapped.Gaps);
        Assert.Equal("tmdb:501", candidates[1].Identity);
        Assert.Equal(501, candidates[1].TmdbId);
        Assert.Equal(b.Key, candidates[1].Key);
        var unmapped = candidates[2];
        Assert.Equal("jf:" + cara.ToString("N"), unmapped.Identity);
        Assert.Null(unmapped.TmdbId);
        Assert.True(unmapped.InJellyfin);
        Assert.False(unmapped.InTmdb);
        var extra = candidates[3];
        Assert.Equal("tmdb:600", extra.Identity);
        Assert.Equal("Dora", extra.Name);
        Assert.Equal("Gast", extra.Role);
        Assert.Equal(TmdbJson.ExtraKey(600, "Gast"), extra.Key);
        Assert.Null(extra.JellyfinId);
        Assert.Equal(600, extra.TmdbId);
        Assert.False(extra.InJellyfin);
        Assert.True(extra.InTmdb);
        Assert.Equal("tmdb:602", candidates[4].Identity);
        Assert.Equal(TmdbJson.ExtraKey(602, "Gast"), candidates[4].Key);
        Assert.Equal("tmdb:603", candidates[5].Identity);
        Assert.Equal(TmdbJson.ExtraKey(603, "Andere"), candidates[5].Key);

        // Extras can be referenced through operator uploads (no local Jellyfin person required)
        // and then become face candidates with their own display key.
        await RefData.Upload(rig, "tmdb:600", "Dora", RefData.Jpeg(1));
        await RefData.Upload(rig, "tmdb:603", "Dora", RefData.Jpeg(2));
        candidates = await rig.Refs.CandidatesAsync(media, settings);
        var referencedExtra = candidates[3];
        Assert.Equal(extra.Key, referencedExtra.Key);
        Assert.Equal(new[] { FaceReferenceSources.Operator }, referencedExtra.Sources);
        var portrait = Assert.Single(referencedExtra.Portraits);
        Assert.Equal(extra.Key, portrait.Key);
        Assert.Empty(referencedExtra.Gaps);
        Assert.Single(candidates[5].Portraits);
        Assert.Empty(rig.Handler.Requests);

        // Without a cached display credit there are no extras: no TMDB lookup happens implicitly.
        var noCache = await rig.Refs.CandidatesAsync(RefData.Media("B", [a, b, c], "movie:tmdb:999"), settings);
        Assert.Equal(3, noCache.Length);
        Assert.All(noCache, x => Assert.NotEqual("tmdb:600", x.Identity));
        Assert.Empty(rig.Handler.Requests);

        // With the complete gate open, a stored TMDB reference is used by the extra and by a
        // local actor with a TMDB id, without any network request.
        var extraRow = RefData.AddRow(rig, "tmdb:602", "Eli", FaceReferenceSources.Tmdb, RefData.Jpeg(3, 3),
            RefData.Clock + Store.FaceReferenceTmdbMaxAgeSeconds);
        var localRow = RefData.AddRow(rig, "tmdb:500", "Anna", FaceReferenceSources.Tmdb, RefData.Jpeg(4, 4),
            RefData.Clock + Store.FaceReferenceTmdbMaxAgeSeconds);
        candidates = await rig.Refs.CandidatesAsync(media, settings);
        Assert.Equal(6, candidates.Length);
        Assert.Equal(new[] { FaceReferenceSources.Tmdb }, candidates[4].Sources);
        Assert.Single(candidates[4].Portraits);
        Assert.Equal(new[] { FaceReferenceSources.Tmdb }, candidates[0].Sources);
        Assert.Single(candidates[0].Portraits);
        Assert.Empty(candidates[0].Gaps);
        Assert.Empty(rig.Handler.Requests);

        // Without the environment permission the extra branch is closed entirely: the stored
        // TMDB-only extra is neither a candidate nor part of the face path. A local actor stays
        // a candidate, but its stored TMDB reference is not used while the gate is closed.
        rig.Env = name => name == "SMARTXRAY_TMDB_KEY" ? new string('a', 32) : null;
        candidates = await rig.Refs.CandidatesAsync(media, settings);
        Assert.Equal(3, candidates.Length);
        Assert.All(candidates, x => Assert.False(x.Key.StartsWith("tm-", StringComparison.Ordinal)));
        Assert.Empty(candidates[0].Sources);
        Assert.Empty(candidates[0].Portraits);
        Assert.Equal(new[] { NoRefs, "jellyfin_disabled", "tmdb_permission" }, candidates[0].Gaps);
        Assert.True(File.Exists(Path.Combine(rig.Box.References, extraRow.FileName))); // not deleted, only not used
        Assert.True(File.Exists(Path.Combine(rig.Box.References, localRow.FileName)));

        // Setting off with key and environment present behaves the same for candidates, while
        // the display cache is untouched and remains available for the display layer.
        rig.Env = RefData.TmdbEnv;
        var off = new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = false };
        candidates = await rig.Refs.CandidatesAsync(media, off);
        Assert.Equal(3, candidates.Length);
        Assert.All(candidates, x => Assert.False(x.Key.StartsWith("tm-", StringComparison.Ordinal)));
        Assert.Equal(new[] { NoRefs, "jellyfin_disabled", "tmdb_disabled" }, candidates[0].Gaps);
        var display = rig.Store.TmdbCredits("movie:tmdb:550", RefData.Clock);
        Assert.NotNull(display);
        Assert.Contains(display!, p => p.PersonId == 600);
        Assert.Contains(display!, p => p.PersonId == 602);
        Assert.Empty(rig.Handler.Requests);

        // Permission, key and setting together reopen the extra branch; no HTTP is needed for
        // cached display credits or stored references.
        candidates = await rig.Refs.CandidatesAsync(media, settings);
        Assert.Equal(6, candidates.Length);
        Assert.Empty(rig.Handler.Requests);
    }

    [Fact]
    public async Task Candidates_CapSixtyFourActors_AndSixtyFourPortraits_RoundRobinEightPerActor()
    {
        using var rig = new RefRig();
        var people = Enumerable.Range(1, 66).Select(RefData.Person).ToArray();
        var credits = people.Select((p, i) => RefData.LocalActor($"A{i}", p, "Rolle")).ToArray();
        for (int i = 0; i < people.Length; i++)
        {
            rig.Images.Add(people[i]);
            await RefData.Upload(rig, "jf:" + people[i].ToString("N"), $"A{i}", RefData.Jpeg((byte)(i + 1), 1));
        }
        var settings = new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = false };
        var candidates = await rig.Refs.CandidatesAsync(RefData.Media("big", credits), settings);
        Assert.Equal(FaceReferenceSources.MaxActors, candidates.Length);
        Assert.Equal(64, candidates.Length);
        Assert.Equal(credits.Take(64).Select(c => c.Key).ToArray(), candidates.Select(c => c.Key).ToArray());
        Assert.All(candidates, c => Assert.Single(c.Portraits));
        Assert.All(candidates, c => Assert.Equal(c.Key, c.Portraits[0].Key));
        Assert.Equal(64, candidates.Sum(c => c.Portraits.Length));
        var view = await rig.Refs.DescribeAsync(RefData.Media("big", credits), settings);
        Assert.Equal(64, view.Actors.Length);
        Assert.Equal(FaceReferenceSources.MaxReferencesPerActor, view.MaxReferencesPerActor);

        // Ten actors with eight stored references each: 80 stored, 64 used, evenly distributed.
        using var rig2 = new RefRig();
        var actors = Enumerable.Range(1, 10).Select(RefData.Person).ToArray();
        var cast = actors.Select((p, i) => RefData.LocalActor($"B{i}", p, "Rolle")).ToArray();
        foreach (var p in actors) rig2.Images.Add(p);
        for (int i = 0; i < actors.Length; i++)
            for (int k = 0; k < 8; k++)
                RefData.AddRow(rig2, "jf:" + actors[i].ToString("N"), $"B{i}", FaceReferenceSources.Operator,
                    RefData.Jpeg((byte)(i * 8 + k + 1), (byte)k));
        var fair = await rig2.Refs.CandidatesAsync(RefData.Media("rr", cast), settings);
        Assert.Equal(10, fair.Length);
        var counts = fair.Select(c => c.Portraits.Length).ToArray();
        Assert.Equal(new[] { 7, 7, 7, 7, 6, 6, 6, 6, 6, 6 }, counts);
        Assert.Equal(64, counts.Sum());
        for (int i = 0; i < fair.Length; i++)
        {
            var rows = rig2.Store.FaceReferences("jf:" + actors[i].ToString("N"));
            Assert.Equal(8, rows.Length);
            // Round-robin picks the oldest reference of every actor first, then the next one, ...
            Assert.Equal(rows.Take(counts[i]).Select(r => Path.Combine(rig2.Box.References, r.FileName)).ToArray(),
                fair[i].Portraits.Select(p => p.Path).ToArray());
            Assert.All(fair[i].Portraits, p => Assert.Equal(fair[i].Key, p.Key));
        }
    }

    [Fact]
    public async Task Candidates_ReturnExactGapCodes_OnlyWithoutUsableReferences()
    {
        using var rig = new RefRig();
        var anna = RefData.Person(1);
        rig.Images.Add(anna, tmdb: 7); // Jellyfin person with a TMDB id but without an image
        var media = RefData.Media("A", [RefData.LocalActor("Anna", anna, "Heldin")]);
        async Task<string[]> Gaps(Settings s) => Assert.Single(await rig.Refs.CandidatesAsync(media, s)).Gaps;

        Assert.Equal(new[] { NoRefs, "jellyfin_image_missing", "tmdb_disabled" },
            await Gaps(new Settings { FaceJellyfinReferences = true, FaceTmdbReferences = false }));
        Assert.Equal(new[] { NoRefs, "jellyfin_disabled", "tmdb_disabled" },
            await Gaps(new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = false }));
        Assert.Equal(new[] { NoRefs, "jellyfin_disabled", "tmdb_permission" },
            await Gaps(new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = true }));

        rig.Env = name => name == FaceReferenceSources.TmdbPermissionVariable ? "1" : null;
        Assert.Equal(new[] { NoRefs, "jellyfin_disabled", "tmdb_key_missing" },
            await Gaps(new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = true }));

        rig.Env = RefData.TmdbEnv;
        var both = new Settings { FaceJellyfinReferences = true, FaceTmdbReferences = true };
        Assert.Equal(new[] { NoRefs, "jellyfin_image_missing", "tmdb_not_fetched" }, await Gaps(both));
        Assert.True(rig.Refs.TmdbPermittedFor(both));
        Assert.False(rig.Refs.TmdbPermittedFor(new Settings { FaceJellyfinReferences = true, FaceTmdbReferences = false }));

        // A usable operator reference removes every gap, independent of both source switches.
        await RefData.Upload(rig, "tmdb:7", "Anna", RefData.Jpeg(1));
        Assert.Empty(await Gaps(both));
        Assert.Empty(await Gaps(new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = false }));

        // Describe: tmdbPermitted reflects only the environment attestation; tmdbConfigured the key.
        var view = await rig.Refs.DescribeAsync(media, both);
        Assert.True(view.JellyfinEnabled);
        Assert.True(view.TmdbEnabled);
        Assert.True(view.TmdbPermitted);
        Assert.True(view.TmdbConfigured);
        Assert.Equal(8, view.MaxReferencesPerActor);
        var viewer = Assert.Single(view.Actors);
        Assert.Single(viewer.References);
        Assert.Empty(viewer.Gaps);

        rig.Env = name => name == "SMARTXRAY_TMDB_KEY" ? new string('a', 32) : null;
        view = await rig.Refs.DescribeAsync(media, both);
        Assert.True(view.TmdbEnabled);
        Assert.False(view.TmdbPermitted);
        Assert.True(view.TmdbConfigured);
        Assert.False(rig.Refs.TmdbPermittedFor(both));
        viewer = Assert.Single(view.Actors);
        Assert.Empty(viewer.Gaps); // operator reference still usable
        Assert.Single(viewer.References);
    }

    [Fact]
    public async Task JellyfinFaceImageSource_LocalizesRemoteImage_ViaConvertImageToLocal_AndReadsTmdbProviderId()
    {
        using var rig = new RefRig();
        var proxy = DispatchProxy.Create<ILibraryManager, FakeLibraryProxy>();
        var fake = (FakeLibraryProxy)(object)proxy;
        var anna = RefData.Person(1);
        var localFile = Path.Combine(rig.Box.Root, "jellyfin-person.jpg");
        var localBytes = RefData.Jpeg(4, 4, 4);
        await File.WriteAllBytesAsync(localFile, localBytes);
        var remote = new ItemImageInfo { Path = "https://image.tmdb.org/t/p/w185/anna.jpg", Type = ImageType.Primary };
        fake.People[anna] = new Person
        {
            Id = anna, Name = "Anna", ProviderIds = new Dictionary<string, string> { ["Tmdb"] = "77" }, ImageInfos = [remote]
        };
        fake.LocalPath = localFile;
        var source = new JellyfinFaceImageSource(proxy);

        Assert.True(source.Exists(anna));
        Assert.False(source.Exists(RefData.Person(99)));
        Assert.Equal(77, source.TmdbId(anna));
        Assert.Null(source.TmdbId(RefData.Person(99)));
        Assert.Equal(localBytes, await source.ReadPrimaryAsync(anna, default));
        Assert.Equal(anna, Assert.Single(fake.Localized));
        // The original remote image info is untouched; Jellyfin's conversion updates the person.
        Assert.Equal("https://image.tmdb.org/t/p/w185/anna.jpg", remote.Path);
        Assert.Equal(localFile, fake.People[anna].ImageInfos[0].Path);

        // A local primary image is read without ConvertImageToLocal.
        var ben = RefData.Person(2);
        fake.People[ben] = new Person
        {
            Id = ben, Name = "Ben", ImageInfos = [new ItemImageInfo { Path = localFile, Type = ImageType.Primary }]
        };
        Assert.Equal(localBytes, await source.ReadPrimaryAsync(ben, default));
        Assert.Single(fake.Localized);
        Assert.Null(source.TmdbId(ben));

        // Invalid provider id, missing image and non-image content never yield a reference.
        var cara = RefData.Person(3);
        fake.People[cara] = new Person
        {
            Id = cara, Name = "Cara", ProviderIds = new Dictionary<string, string> { ["Tmdb"] = "abc" }, ImageInfos = []
        };
        Assert.Null(source.TmdbId(cara));
        Assert.Null(await source.ReadPrimaryAsync(cara, default));
        var bad = Path.Combine(rig.Box.Root, "bad.jpg");
        await File.WriteAllTextAsync(bad, "not an image");
        var dora = RefData.Person(4);
        fake.People[dora] = new Person
        {
            Id = dora, Name = "Dora", ImageInfos = [new ItemImageInfo { Path = bad, Type = ImageType.Primary }]
        };
        Assert.Null(await source.ReadPrimaryAsync(dora, default));
        Assert.Null(await source.ReadPrimaryAsync(RefData.Person(98), default));
    }

    [Fact]
    public async Task Candidates_WithProductionJellyfinSeam_LocalizesRemotePersonImageEndToEnd()
    {
        var proxy = DispatchProxy.Create<ILibraryManager, FakeLibraryProxy>();
        var fake = (FakeLibraryProxy)(object)proxy;
        using var rig = new RefRig(null, new JellyfinFaceImageSource(proxy));
        var anna = RefData.Person(1);
        var localFile = Path.Combine(rig.Box.Root, "anna-local.jpg");
        var localBytes = RefData.Jpeg(7, 7);
        await File.WriteAllBytesAsync(localFile, localBytes);
        fake.People[anna] = new Person
        {
            Id = anna, Name = "Anna", ImageInfos = [new ItemImageInfo { Path = "https://image.tmdb.org/t/p/w185/anna.jpg", Type = ImageType.Primary }]
        };
        fake.LocalPath = localFile;
        var media = RefData.Media("A", [RefData.LocalActor("Anna", anna, "Heldin")]);
        var actor = Assert.Single(await rig.Refs.CandidatesAsync(media,
            new Settings { FaceJellyfinReferences = true, FaceTmdbReferences = false }));
        Assert.Equal(new[] { FaceReferenceSources.Jellyfin }, actor.Sources);
        var portrait = Assert.Single(actor.Portraits);
        Assert.Equal(localBytes, await File.ReadAllBytesAsync(portrait.Path));
        Assert.Equal(anna, Assert.Single(fake.Localized));
        Assert.Equal(FaceReferenceSources.JellyfinRights,
            Assert.Single(rig.Store.FaceReferences("jf:" + anna.ToString("N"))).Rights);
    }

    [Fact]
    public void ReferenceSources_DefaultsAndPermissionHelper()
    {
        var settings = new Settings();
        Assert.True(settings.FaceJellyfinReferences);
        Assert.False(settings.FaceTmdbReferences);
        Assert.False(FaceReferenceSources.TmdbPermitted(_ => null));
        Assert.False(FaceReferenceSources.TmdbPermitted(_ => "true"));
        Assert.True(FaceReferenceSources.TmdbPermitted(name => name == FaceReferenceSources.TmdbPermissionVariable ? "1" : null));
        Assert.True(FaceReferenceSources.TmdbPermitted(name => name == FaceReferenceSources.TmdbPermissionVariable ? " 1 " : null));
    }

    [Fact]
    public async Task DisplayOff_ExcludesCachedTmdbExtrasEvenWithCompleteFaceGate()
    {
        using var rig = new RefRig(_ => throw new InvalidOperationException("candidate resolution must not use HTTP"));
        var anna = RefData.Person(1);
        rig.Images.Add(anna, tmdb: 500);
        var media = RefData.Media("A", [RefData.LocalActor("Anna", anna, "Heldin")], "movie:tmdb:550");
        rig.Store.SaveTmdbOk("movie:tmdb:550", TmdbJson.Encode([
            new TmdbCredit(600, "Dora", "Gast", "/dora.jpg", 0)
        ]), RefData.Clock);
        rig.Env = RefData.TmdbEnv;
        var displayOff = new Settings { Tmdb = false, FaceJellyfinReferences = false, FaceTmdbReferences = true };
        var displayOn = new Settings { Tmdb = true, FaceJellyfinReferences = false, FaceTmdbReferences = true };

        // The display option is a separate gate for TMDB-only extras. A complete face-reference
        // gate must not turn cached display credits into face candidates while display is off.
        var off = await rig.Refs.CandidatesAsync(media, displayOff);
        Assert.Equal(new[] { "tmdb:500" }, off.Select(x => x.Identity).ToArray());
        Assert.DoesNotContain(off, x => x.Key.StartsWith("tm-", StringComparison.Ordinal));
        var on = await rig.Refs.CandidatesAsync(media, displayOn);
        Assert.Equal(new[] { "tmdb:500", "tmdb:600" }, on.Select(x => x.Identity).ToArray());
        Assert.Empty(rig.Handler.Requests);
    }

    [Fact]
    public async Task Maintenance_PurgesExpiredTmdbReferencesWithoutResolvingATitle()
    {
        using var rig = new RefRig();
        rig.Env = RefData.TmdbEnv;
        var row = RefData.AddRow(rig, "tmdb:7", "Anna", FaceReferenceSources.Tmdb, RefData.Jpeg(1, 2),
            RefData.Clock + 10);
        var file = Path.Combine(rig.Box.References, row.FileName);
        var media = RefData.Media("maint", [RefData.LocalActor("Anna", RefData.Person(1), "Heldin")]);
        rig.Store.Observe(media, false, false);
        Assert.Equal(FaceRequest.Queued, rig.Store.QueueFace(media, 5_000, true, .55, false));
        while (rig.Store.Next([]) is { } job) rig.Store.End(job);
        var window = rig.Store.NextFace([])!;
        Assert.True(rig.Store.CompleteFace(window, media,
            [new Appearance(3000, 8000, media.Cast[0].Key, .72, "Lokaler Gesichtsabgleich · Trickplay")],
            JsonSerializer.Serialize(new Dictionary<string, string[]> { [media.Cast[0].Key] = ["tmdb"] })));

        rig.Now = RefData.Clock + 11;
        Assert.True(rig.Refs.Maintenance(force: true));
        Assert.False(File.Exists(file));
        Assert.Empty(rig.Store.FaceReferences("tmdb:7"));
        Assert.Equal(0, RefData.Count(rig.Box.Db, "SELECT count(*) FROM face_windows WHERE matches>0"));
        Assert.False(rig.Store.Read(media).Lookup(media, 4_000, null, .5, .70).InScene);
    }
}
