using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SmartXRay;

namespace SmartXRay.Tests;

public class TmdbClientTests
{
    private const string EnvToken = "SMARTXRAY_TMDB_TOKEN";
    private const string EnvKey = "SMARTXRAY_TMDB_KEY";
    private const long Now = 1_800_000_000;

    private sealed class Sandbox : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "sxr-tmdb-" + Guid.NewGuid().ToString("N"));
        public string Data => Path.Combine(Root, "data");
        public string Plugins => Path.Combine(Root, "plugins");
        public string Db => Path.Combine(Data, "smart-xray", "cache.db");
        public Sandbox()
        {
            Directory.CreateDirectory(Data);
            Directory.CreateDirectory(Plugins);
        }
        public void Dispose()
        {
            try { Directory.Delete(Root, true); } catch (IOException) { }
        }
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(reply(request));
        }
    }

    private sealed class Capture<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
    }

    private static string Key(char c = 'a') => new(c, 32);
    private static string Token() => "eyJhbGciOiJIUzI1NiJ9." + new string('x', 40) + ".sig";

    private static HttpResponseMessage Json(string value) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(value, Encoding.UTF8, "application/json")
    };

    private static HttpResponseMessage Status(HttpStatusCode code) => new(code);

    private static string MovieJson(params (int Id, string Name, string? Role, string? Profile, int Order)[] people) =>
        JsonSerializer.Serialize(new
        {
            cast = people.Select(p => new
            {
                id = p.Id, name = p.Name, character = p.Role, profile_path = p.Profile, order = p.Order
            }).ToArray()
        });

    private static string EpisodeJson(
        (int Id, string Name, string? Role, string? Profile, int Order)[] cast,
        (int Id, string Name, string? Role, string? Profile, int Order)[] guests) =>
        JsonSerializer.Serialize(new
        {
            cast = cast.Select(p => new { id = p.Id, name = p.Name, character = p.Role, profile_path = p.Profile, order = p.Order }).ToArray(),
            guest_stars = guests.Select(p => new { id = p.Id, name = p.Name, character = p.Role, profile_path = p.Profile, order = p.Order }).ToArray()
        });

    private static byte[] Jpeg(params byte[] tail) => [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, .. tail];

    private static string WriteXml(Sandbox sandbox, string value, bool dtd = false)
    {
        var path = Path.Combine(sandbox.Plugins, "Jellyfin.Plugin.Tmdb.xml");
        var prefix = dtd ? "<!DOCTYPE x [<!ENTITY a \"b\">]>" : "";
        File.WriteAllText(path, $"<?xml version=\"1.0\"?>{prefix}<PluginConfiguration><TmdbApiKey>{value}</TmdbApiKey></PluginConfiguration>");
        return path;
    }

    private static Tmdb Make(Store store, Sandbox sandbox, FakeHandler handler, Func<string, string?>? env = null,
        Func<long>? now = null, ILogger<Tmdb>? log = null) =>
        new(store, sandbox.Data, sandbox.Plugins, log ?? new Capture<Tmdb>(), handler, env ?? (_ => null), now ?? (() => Now));

    [Fact]
    public async Task TokenWinsOverKeyAndPluginXml_AndIsSentAsBearer()
    {
        using var box = new Sandbox();
        using var store = new Store(box.Db);
        WriteXml(box, Key('c'));
        var handler = new FakeHandler(req =>
        {
            Assert.Equal("https://api.themoviedb.org/3/movie/550/credits", req.RequestUri!.GetLeftPart(UriPartial.Path));
            Assert.Equal("Bearer " + Token(), req.Headers.Authorization!.ToString());
            return Json(MovieJson((1, "Anna", "Heldin", "/abc123.jpg", 0)));
        });
        var tmdb = Make(store, box, handler, name => name switch
        {
            EnvToken => Token(), EnvKey => Key('b'), _ => null
        });
        Assert.True(tmdb.Configured);
        Assert.True(tmdb.Ready);
        Assert.Equal("environment", tmdb.KeySource);

        await tmdb.EnsureAsync("movie:tmdb:550", default);
        Assert.Single(handler.Requests);
        Assert.DoesNotContain("api_key", handler.Requests[0].RequestUri!.Query, StringComparison.Ordinal);
        Assert.Equal("ok", store.Tmdb("movie:tmdb:550")!.State);
    }

    [Fact]
    public async Task InvalidTokenFallsBackToV3Key_AndMissingEnvFallsBackToPluginXml()
    {
        using var box = new Sandbox();
        using var store = new Store(box.Db);
        var handler = new FakeHandler(req =>
        {
            Assert.Contains("api_key=" + Key('b'), req.RequestUri!.Query, StringComparison.Ordinal);
            Assert.Null(req.Headers.Authorization);
            return Json(MovieJson((1, "Anna", "Heldin", null, 0)));
        });
        var withKey = Make(store, box, handler, name => name switch
        {
            EnvToken => "short", EnvKey => Key('b'), _ => null
        });
        await withKey.EnsureAsync("movie:tmdb:1", default);
        Assert.Single(handler.Requests);

        using var store2 = new Store(Path.Combine(box.Data, "second.db"));
        WriteXml(box, Key('c'));
        var xmlHandler = new FakeHandler(req =>
        {
            Assert.Contains("api_key=" + Key('c'), req.RequestUri!.Query, StringComparison.Ordinal);
            return Json(MovieJson((2, "Ben", "Pilot", null, 0)));
        });
        var withXml = Make(store2, box, xmlHandler);
        Assert.True(withXml.Ready);
        Assert.Equal("jellyfin-plugin", withXml.KeySource);
        await withXml.EnsureAsync("movie:tmdb:2", default);
        Assert.Single(xmlHandler.Requests);
    }

    [Fact]
    public void MissingOrUnsafeKeyConfiguration_IsNotConfiguredAndSendsNothing()
    {
        using var box = new Sandbox();
        using var store = new Store(box.Db);
        var handler = new FakeHandler(_ => throw new InvalidOperationException("must not be called"));
        var missing = Make(store, box, handler);
        Assert.False(missing.Configured);
        Assert.False(missing.Ready);
        Assert.Equal("missing", missing.KeySource);

        WriteXml(box, Key('a'), dtd: true);
        Assert.False(missing.Configured);
        Assert.Equal("missing", missing.KeySource);
        WriteXml(box, "not-a-key");
        Assert.False(missing.Configured);
        WriteXml(box, Key('a'), dtd: false);
        Assert.True(missing.Configured);
    }

    [Fact]
    public async Task MovieCredits_AreNormalisedDeduplicatedAndValidated()
    {
        using var box = new Sandbox();
        using var store = new Store(box.Db);
        var handler = new FakeHandler(_ => Json(MovieJson(
            (10, " Anna ", " Heldin ", "/abc123.jpg", 2),
            (10, "Anna Duplicate", "Andere", "/dup123.jpg", 3),
            (11, "", "Leer", null, 1),
            (12, "Ben\u0001", "Steuer", null, 1),
            (13, "Cara", "Figur", "https://evil.example/x.jpg", 4),
            (14, "Dora", "Rolle", "/../x.jpg", 5),
            (15, "Eli", "Rolle", "/abc123.gif", 6),
            (16, "Fay", new string('R', 301), null, 0),
            (17, "Gus", "Ok", "/ok1234.png", 7),
            (18, "Hal", "Negativ", null, -1))));
        var tmdb = Make(store, box, handler, name => name == EnvKey ? Key() : null);

        await tmdb.EnsureAsync("movie:tmdb:550", default);
        var row = store.Tmdb("movie:tmdb:550")!;
        Assert.Equal("ok", row.State);
        Assert.Equal(Now + Store.TmdbFreshSeconds, row.NextAttempt);
        var people = store.TmdbCredits("movie:tmdb:550", Now)!;
        Assert.Equal(new[] { 10, 13, 14, 15, 17 }, people.Select(p => p.PersonId).ToArray());
        Assert.Equal("Anna", people[0].Name);
        Assert.Equal("Heldin", people[0].Role);
        Assert.Equal("/abc123.jpg", people[0].Profile);
        Assert.Equal(2, people[0].Order);
        // Invalid/unsafe profile paths never survive validation, but the cast entry itself stays.
        Assert.Null(people[1].Profile);
        Assert.Null(people[2].Profile);
        Assert.Null(people[3].Profile);
        Assert.Equal("/ok1234.png", people[4].Profile);
        // Unknown fields and entries with invalid role/order/name are ignored.
        Assert.DoesNotContain(people, p => p.PersonId is 11 or 12 or 16 or 18);

        await tmdb.EnsureAsync("movie:tmdb:550", default);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task EpisodeCredits_UseSeriesIdAndSeasonEpisode_AndIncludeGuestStars()
    {
        using var box = new Sandbox();
        using var store = new Store(box.Db);
        var handler = new FakeHandler(req =>
        {
            Assert.Equal("https://api.themoviedb.org/3/tv/500/season/2/episode/3/credits",
                req.RequestUri!.GetLeftPart(UriPartial.Path));
            return Json(EpisodeJson(
                [(1, "Anna", "Heldin", "/abc123.jpg", 0), (2, "Ben", "Pilot", null, 1)],
                [(2, "Ben", "Gast", "/ben1234.jpg", 0), (3, "Cara", "Gast", "/cara123.jpg", 1)]));
        });
        var tmdb = Make(store, box, handler, name => name == EnvKey ? Key() : null);
        await tmdb.EnsureAsync("episode:tmdb:500:s2:e3", default);
        var people = store.TmdbCredits("episode:tmdb:500:s2:e3", Now)!;
        Assert.Equal(new[] { 1, 2, 3 }, people.Select(p => p.PersonId).ToArray());
        Assert.Equal("Pilot", people[1].Role);
        Assert.Equal("/cara123.jpg", people[2].Profile);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Credits_RefreshAfter30Days_KeepValidStaleCopyOnFailure_AndExpireAfter180Days()
    {
        using var box = new Sandbox();
        using var store = new Store(box.Db);
        long clock = Now;
        var responses = new Queue<Func<HttpResponseMessage>>(new Func<HttpResponseMessage>[]
        {
            () => Json(MovieJson((1, "Alt", "Rolle", null, 0))),
            () => Status(HttpStatusCode.InternalServerError),
            () => Json(MovieJson((1, "Neu", "Rolle", null, 0)))
        });
        var handler = new FakeHandler(_ => responses.Dequeue()());
        var tmdb = Make(store, box, handler, name => name == EnvKey ? Key() : null, () => clock);

        await tmdb.EnsureAsync("movie:tmdb:1", default);
        Assert.Equal("Alt", store.TmdbCredits("movie:tmdb:1", clock)![0].Name);
        clock += Store.TmdbFreshSeconds + 1;
        await tmdb.EnsureAsync("movie:tmdb:1", default);
        Assert.Equal(2, handler.Requests.Count);
        var failed = store.Tmdb("movie:tmdb:1")!;
        Assert.Equal("ok", failed.State);
        Assert.Equal("Alt", store.TmdbCredits("movie:tmdb:1", clock)![0].Name);
        Assert.True(failed.NextAttempt > clock);

        clock = failed.NextAttempt;
        await tmdb.EnsureAsync("movie:tmdb:1", default);
        Assert.Equal("Neu", store.TmdbCredits("movie:tmdb:1", clock)![0].Name);
        var refreshed = store.Tmdb("movie:tmdb:1")!;
        clock = refreshed.Fetched + Store.TmdbMaxAgeSeconds + 1;
        Assert.Null(store.TmdbCredits("movie:tmdb:1", clock));
        Assert.Empty(store.PurgeTmdb(clock));
        Assert.Null(store.Tmdb("movie:tmdb:1"));
    }

    [Fact]
    public async Task ServerErrors_BackoffAndRetry_404AndEmptyAreNegativelyCached()
    {
        using var box = new Sandbox();
        using var store = new Store(box.Db);
        long clock = Now;
        var handler = new FakeHandler(_ => Status(HttpStatusCode.InternalServerError));
        var tmdb = Make(store, box, handler, name => name == EnvKey ? Key() : null, () => clock);
        await tmdb.EnsureAsync("movie:tmdb:30", default);
        var row = store.Tmdb("movie:tmdb:30")!;
        Assert.Equal("error", row.State);
        Assert.Equal(30, row.NextAttempt - clock);
        await tmdb.EnsureAsync("movie:tmdb:30", default);
        Assert.Single(handler.Requests);

        using var box2 = new Sandbox();
        using var store2 = new Store(box2.Db);
        var notFound = Make(store2, box2, new FakeHandler(_ => Status(HttpStatusCode.NotFound)),
            name => name == EnvKey ? Key() : null, () => clock);
        await notFound.EnsureAsync("movie:tmdb:31", default);
        var negative = store2.Tmdb("movie:tmdb:31")!;
        Assert.Equal("notfound", negative.State);
        Assert.Equal(Store.TmdbNegativeSeconds, negative.NextAttempt - clock);
        Assert.Equal(1, negative.Attempts);
        await notFound.EnsureAsync("movie:tmdb:31", default);
        Assert.Equal(1, store2.Tmdb("movie:tmdb:31")!.Attempts);

        var empty = new FakeHandler(_ => Json("{\"cast\":[]}"));
        var emptyTmdb = Make(store2, box2, empty, name => name == EnvKey ? Key() : null, () => clock);
        await emptyTmdb.EnsureAsync("movie:tmdb:32", default);
        Assert.Equal("notfound", store2.Tmdb("movie:tmdb:32")!.State);
        Assert.Single(empty.Requests);
        await emptyTmdb.EnsureAsync("movie:tmdb:32", default);
        Assert.Single(empty.Requests);
    }

    [Fact]
    public async Task Unauthorized_IsRememberedAndStopsRetriesUntilBackoff()
    {
        using var box = new Sandbox();
        using var store = new Store(box.Db);
        long clock = Now;
        var unauthorized = new FakeHandler(_ => Status(HttpStatusCode.Unauthorized));
        var tmdb = Make(store, box, unauthorized, name => name == EnvKey ? Key() : null, () => clock);
        await tmdb.EnsureAsync("movie:tmdb:40", default);
        Assert.Single(unauthorized.Requests);
        Assert.False(tmdb.Ready);
        Assert.Equal("invalid", tmdb.KeySource);
        Assert.True(tmdb.Configured);
        await tmdb.EnsureAsync("movie:tmdb:40", default);
        Assert.Single(unauthorized.Requests);
        Assert.Null(store.Tmdb("movie:tmdb:40"));

        clock += 24 * 60 * 60 + 1;
        var ok = new FakeHandler(_ => Json(MovieJson((1, "A", "R", null, 0))));
        var tmdb2 = Make(store, box, ok, name => name == EnvKey ? Key() : null, () => clock);
        await tmdb2.EnsureAsync("movie:tmdb:40", default);
        Assert.Single(ok.Requests);
        Assert.Equal("ok", store.Tmdb("movie:tmdb:40")!.State);
        Assert.True(tmdb2.Ready);
    }

    [Fact]
    public async Task MalformedOrOversizedJson_IsRejectedAndBackedOff()
    {
        using var box = new Sandbox();
        using var store = new Store(box.Db);
        var malformed = new FakeHandler(_ => Json("not json"));
        var tmdb = Make(store, box, malformed, name => name == EnvKey ? Key() : null);
        await tmdb.EnsureAsync("movie:tmdb:50", default);
        Assert.Equal("error", store.Tmdb("movie:tmdb:50")!.State);
        Assert.Null(store.TmdbCredits("movie:tmdb:50", Now));

        var huge = new FakeHandler(_ => Json(new string(' ', 1024 * 1024 + 10)));
        var tmdb2 = Make(store, box, huge, name => name == EnvKey ? Key() : null);
        await tmdb2.EnsureAsync("movie:tmdb:51", default);
        Assert.Equal("error", store.Tmdb("movie:tmdb:51")!.State);
    }

    [Fact]
    public async Task InvalidKeysAndOversizedOrWrongImages_AreNeverRequestedOrStored()
    {
        using var box = new Sandbox();
        using var store = new Store(box.Db);
        var handler = new FakeHandler(_ => throw new InvalidOperationException("must not be called"));
        var tmdb = Make(store, box, handler, name => name == EnvKey ? Key() : null);

        foreach (var key in new[]
                 {
                     "movie:tmdb:0", "movie:tmdb:01", "movie:tmdb:1/../x", "episode:tmdb:1:s2", "episode:tmdb:1:s-1:e2", "tv:tmdb:1"
                 })
            await tmdb.EnsureAsync(key, default);
        foreach (var path in new[] { "https://evil.example/x.jpg", "//evil/x.jpg", "/../x.jpg", "/abc123.gif", "/abc123.jpg?x=1", "/" })
            Assert.Null(await tmdb.EnsurePortraitAsync(7, path, default));
        Assert.Empty(handler.Requests);
        var portraits = Path.Combine(box.Data, "smart-xray", "tmdb", "portraits");
        Assert.False(Directory.Exists(portraits));
        var row = store.Tmdb("person:7");
        Assert.Null(row);
    }

    [Fact]
    public async Task PortraitDownload_UsesFixedHost_ValidatesMagicAndCaches()
    {
        using var box = new Sandbox();
        using var store = new Store(box.Db);
        var jpeg = Jpeg(1, 2, 3);
        var requests = new List<string>();
        var handler = new FakeHandler(req =>
        {
            requests.Add(req.RequestUri!.AbsoluteUri);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(jpeg)
            };
        });
        var tmdb = Make(store, box, handler, name => name == EnvKey ? Key() : null);
        var image = await tmdb.EnsurePortraitAsync(7, "/abc123.jpg", default);
        Assert.NotNull(image);
        Assert.Equal("image/jpeg", image!.ContentType);
        Assert.Equal(jpeg, image.Bytes);
        Assert.Equal("https://image.tmdb.org/t/p/w185/abc123.jpg", Assert.Single(requests));
        var file = Path.Combine(box.Data, "smart-xray", "tmdb", "portraits", "7.jpg");
        Assert.Equal(jpeg, await File.ReadAllBytesAsync(file));
        Assert.Equal("ok", store.Tmdb("person:7")!.State);

        var again = await tmdb.EnsurePortraitAsync(7, "/abc123.jpg", default);
        Assert.Equal(jpeg, again!.Bytes);
        Assert.Single(requests);
    }

    [Fact]
    public async Task PortraitDownload_RejectsWrongTypeTooLargeAndFailures_ThenBacksOff()
    {
        using var box = new Sandbox();
        using var store = new Store(box.Db);
        long clock = Now;
        var responses = new Queue<Func<HttpResponseMessage>>(new Func<HttpResponseMessage>[]
        {
            () => new(HttpStatusCode.OK) { Content = new StringContent("<html>nein</html>", Encoding.UTF8, "text/html") },
            () => new(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[2 * 1024 * 1024 + 1]) },
            () => new(HttpStatusCode.Found) { Headers = { Location = new Uri("https://evil.example/x.jpg") } },
            () => new(HttpStatusCode.OK) { Content = new ByteArrayContent(Jpeg(9)) }
        });
        var handler = new FakeHandler(_ => responses.Dequeue()());
        var tmdb = Make(store, box, handler, name => name == EnvKey ? Key() : null, () => clock);

        Assert.Null(await tmdb.EnsurePortraitAsync(8, "/abc123.jpg", default));
        Assert.Equal("error", store.Tmdb("person:8")!.State);
        clock += 31;
        Assert.Null(await tmdb.EnsurePortraitAsync(8, "/abc123.jpg", default));
        clock += 61;
        Assert.Null(await tmdb.EnsurePortraitAsync(8, "/abc123.jpg", default));
        Assert.Equal(3, handler.Requests.Count);
        Assert.Single(responses); // the queued success has not been consumed
        Assert.DoesNotContain(handler.Requests, r => r.RequestUri!.AbsoluteUri.Contains("evil", StringComparison.Ordinal));
        clock += 121;
        Assert.NotNull(await tmdb.EnsurePortraitAsync(8, "/abc123.jpg", default));
        Assert.Equal(4, handler.Requests.Count);
    }

    [Fact]
    public async Task Cleanup_RemovesPortraitOlderThan180Days()
    {
        using var box = new Sandbox();
        using var store = new Store(box.Db);
        long clock = Now;
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(Jpeg(5))
        });
        var tmdb = Make(store, box, handler, name => name == EnvKey ? Key() : null, () => clock);
        Assert.NotNull(await tmdb.EnsurePortraitAsync(9, "/abc123.jpg", default));
        var file = Path.Combine(box.Data, "smart-xray", "tmdb", "portraits", "9.jpg");
        Assert.True(File.Exists(file));

        // Move only the cache metadata past the hard limit, exactly as an aged row would look.
        store.SaveTmdbOk("person:9", TmdbJson.ImageDoc("image/jpeg"), clock - Store.TmdbMaxAgeSeconds - 1);
        tmdb.Cleanup();
        Assert.False(File.Exists(file));
        Assert.Null(store.Tmdb("person:9"));
    }

    [Fact]
    public async Task RequestFailures_NeverLogTheKeyOrRequestUrl()
    {
        using var box = new Sandbox();
        using var store = new Store(box.Db);
        var log = new Capture<Tmdb>();
        var handler = new FakeHandler(_ => throw new HttpRequestException(
            "synthetic https://api.themoviedb.org/3/movie/1/credits?api_key=" + Key()));
        var tmdb = Make(store, box, handler, name => name == EnvKey ? Key() : null, log: log);
        await tmdb.EnsureAsync("movie:tmdb:1", default);
        Assert.Single(handler.Requests);
        Assert.NotEmpty(log.Messages);
        Assert.All(log.Messages, m =>
        {
            Assert.DoesNotContain(Key(), m, StringComparison.Ordinal);
            Assert.DoesNotContain("api_key", m, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("themoviedb", m, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void Settings_DefaultTmdbOff_AndNoSecretProperties()
    {
        var settings = new Settings();
        Assert.False(settings.Tmdb);
        Assert.DoesNotContain(typeof(Settings).GetProperties(),
            p => p.Name.Contains("Key", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Token", StringComparison.OrdinalIgnoreCase));
    }
}
