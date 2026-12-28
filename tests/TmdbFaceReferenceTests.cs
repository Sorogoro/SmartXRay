using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using SmartXRay;
using SmartXRay.Faces;

namespace SmartXRay.Tests;

public class TmdbFaceReferenceTests
{
    private static HttpResponseMessage Listing(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };

    private static HttpResponseMessage Image(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };

    private static string Profiles(params string[] paths) =>
        JsonSerializer.Serialize(new { profiles = paths.Select(p => new { file_path = p }).ToArray() });

    [Fact]
    public async Task FetchFaceImages_WithoutPermissionOrKey_SendsNothing()
    {
        using var rig = new RefRig(_ => throw new InvalidOperationException("must not be called"));
        // Key present, environment permission missing.
        rig.Env = name => name == "SMARTXRAY_TMDB_KEY" ? new string('a', 32) : null;
        Assert.Empty(await rig.Tmdb.FetchFaceImagesAsync(7, default));
        // Permission present, key missing.
        rig.Env = name => name == FaceReferenceSources.TmdbPermissionVariable ? "1" : null;
        Assert.Empty(await rig.Tmdb.FetchFaceImagesAsync(7, default));
        // Invalid person ids never start a request, even with all gates open.
        rig.Env = RefData.TmdbEnv;
        Assert.Empty(await rig.Tmdb.FetchFaceImagesAsync(0, default));
        Assert.Empty(await rig.Tmdb.FetchFaceImagesAsync(-5, default));
        Assert.Empty(rig.Handler.Requests);
        Assert.False(Directory.Exists(rig.Box.References));
    }

    [Fact]
    public async Task FetchFaceImages_WithPermission_UsesPersonImages_AtMostSixH632_WithoutDisplayCache()
    {
        var jpeg = RefData.Jpeg(1, 2, 3);
        var listing = JsonSerializer.Serialize(new
        {
            profiles = Enumerable.Range(1, 9).Select(i => new { file_path = $"/p{i}.jpg", width = 600, height = 900 }).ToArray()
        });
        var requests = new List<string>();
        using var rig = new RefRig(req =>
        {
            var uri = req.RequestUri!;
            requests.Add(uri.AbsoluteUri);
            if (uri.AbsolutePath == "/3/person/7/images") return Listing(listing);
            if (uri.Host == "image.tmdb.org") return Image(jpeg);
            throw new InvalidOperationException("unexpected request");
        });
        rig.Env = RefData.TmdbEnv;

        var images = await rig.Tmdb.FetchFaceImagesAsync(7, default);
        Assert.Equal(6, images.Length);
        Assert.All(images, image =>
        {
            Assert.Equal("image/jpeg", image.ContentType);
            Assert.Equal(jpeg, image.Bytes);
        });
        Assert.Equal(7, requests.Count);
        Assert.Equal("https://api.themoviedb.org/3/person/7/images?api_key=" + new string('a', 32), requests[0]);
        for (int i = 1; i < requests.Count; i++)
            Assert.Equal($"https://image.tmdb.org/t/p/h632/p{i}.jpg", requests[i]);
        // No display credits, no display portraits, no tmdb_cache rows; this layer only downloads to memory.
        Assert.Null(rig.Store.Tmdb("person:7"));
        Assert.Equal(0L, RefData.Count(rig.Box.Db, "SELECT count(*) FROM tmdb_cache"));
        Assert.False(Directory.Exists(Path.Combine(rig.Box.Data, "smart-xray", "tmdb", "portraits")));
        Assert.False(Directory.Exists(rig.Box.References));
    }

    [Fact]
    public async Task FetchFaceImages_RejectsUnsafeProfilesWrongImagesAndOversizedContent()
    {
        var listing = Profiles("https://evil.example/x.jpg", "/../x.jpg", "/abc123.gif", "/ok.png", "/ok.png", "/huge.jpg", "/good.jpg");
        int imageRequests = 0;
        using var rig = new RefRig(req =>
        {
            var uri = req.RequestUri!;
            if (uri.AbsolutePath == "/3/person/8/images") return Listing(listing);
            imageRequests++;
            if (uri.AbsolutePath.EndsWith("/ok.png", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>no</html>", Encoding.UTF8, "text/html") };
            if (uri.AbsolutePath.EndsWith("/huge.jpg", StringComparison.Ordinal))
                return Image(new byte[FaceReferenceSources.MaxReferenceBytes + 1]);
            return Image(RefData.Jpeg(2));
        });
        rig.Env = RefData.TmdbEnv;

        var images = await rig.Tmdb.FetchFaceImagesAsync(8, default);
        var only = Assert.Single(images);
        Assert.Equal(RefData.Jpeg(2), only.Bytes);
        // /ok.png appears twice (deduplicated), /huge.jpg is rejected, only /good.jpg yields an image.
        Assert.Equal(3, imageRequests);
        Assert.All(rig.Handler.Requests, request =>
        {
            var uri = request.RequestUri!;
            Assert.Equal("https", uri.Scheme);
            Assert.True(uri.Host is "api.themoviedb.org" or "image.tmdb.org");
            Assert.DoesNotContain("evil", uri.AbsoluteUri, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("..", uri.AbsoluteUri, StringComparison.Ordinal);
            Assert.DoesNotContain(".gif", uri.AbsoluteUri, StringComparison.OrdinalIgnoreCase);
            if (uri.Host == "image.tmdb.org")
                Assert.StartsWith("https://image.tmdb.org/t/p/h632/", uri.AbsoluteUri, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task FetchFaceImages_Unauthorized_IsRemembered_AndStopsFurtherRequests()
    {
        using var rig = new RefRig(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));
        rig.Env = RefData.TmdbEnv;
        Assert.Empty(await rig.Tmdb.FetchFaceImagesAsync(9, default));
        var request = Assert.Single(rig.Handler.Requests);
        Assert.Equal("https://api.themoviedb.org/3/person/9/images?api_key=" + new string('a', 32), request.RequestUri!.AbsoluteUri);
        var auth = rig.Store.Tmdb("__auth__");
        Assert.NotNull(auth);
        Assert.Equal("auth", auth!.State);
        Assert.Equal(24 * 60 * 60, auth.NextAttempt - rig.Now);
        // Remembered: no further request until the backoff ends.
        Assert.Empty(await rig.Tmdb.FetchFaceImagesAsync(9, default));
        Assert.Single(rig.Handler.Requests);
        rig.Now += 24 * 60 * 60 + 1;
        Assert.Empty(await rig.Tmdb.FetchFaceImagesAsync(9, default));
        Assert.Equal(2, rig.Handler.Requests.Count);
    }

    [Fact]
    public async Task FetchFaceImages_BearerToken_IsSentWithoutApiKey()
    {
        var token = "eyJhbGciOiJIUzI1NiJ9." + new string('x', 40) + ".sig";
        using var rig = new RefRig(req =>
        {
            var uri = req.RequestUri!;
            if (uri.AbsolutePath == "/3/person/7/images")
            {
                Assert.Equal("Bearer " + token, req.Headers.Authorization?.ToString());
                Assert.Equal("", uri.Query);
                return Listing(Profiles("/p1.jpg"));
            }
            return Image(RefData.Jpeg(1));
        });
        rig.Env = name => name switch
        {
            "SMARTXRAY_TMDB_TOKEN" => token,
            FaceReferenceSources.TmdbPermissionVariable => "1",
            _ => null
        };
        var images = await rig.Tmdb.FetchFaceImagesAsync(7, default);
        Assert.Single(images);
        var listing = rig.Handler.Requests.First(r => r.RequestUri!.AbsolutePath.EndsWith("/images", StringComparison.Ordinal));
        Assert.Equal("https://api.themoviedb.org/3/person/7/images", listing.RequestUri!.AbsoluteUri);
        Assert.DoesNotContain("api_key", listing.RequestUri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FetchTmdbAsync_WithoutAllGates_ReturnsZero_AndSendsNoHttp()
    {
        using var rig = new RefRig(_ => throw new InvalidOperationException("must not be called"));
        var guid = RefData.Person(1);
        rig.Images.Add(guid, tmdb: 7);
        var media = RefData.Media("A", [RefData.LocalActor("Anna", guid, "Heldin")]);
        var on = new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = true };
        var off = new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = false };

        // Setting off, even with key and environment permission.
        rig.Env = RefData.TmdbEnv;
        Assert.Equal((0, 0), await rig.Refs.FetchTmdbAsync(media, off));
        Assert.False(rig.Refs.TmdbPermittedFor(off));
        Assert.True(rig.Refs.TmdbPermittedFor(on));
        // Environment permission missing, key present.
        rig.Env = name => name == "SMARTXRAY_TMDB_KEY" ? new string('a', 32) : null;
        Assert.Equal((0, 0), await rig.Refs.FetchTmdbAsync(media, on));
        Assert.False(rig.Refs.TmdbPermittedFor(on));
        // Permission present, key missing.
        rig.Env = name => name == FaceReferenceSources.TmdbPermissionVariable ? "1" : null;
        Assert.Equal((0, 0), await rig.Refs.FetchTmdbAsync(media, on));
        Assert.False(rig.Refs.TmdbPermittedFor(on));

        Assert.Empty(rig.Handler.Requests);
        Assert.Empty(rig.Store.FaceReferences("tmdb:7"));
        Assert.False(Directory.Exists(rig.Box.References) && Directory.GetFiles(rig.Box.References).Length > 0);
        Assert.False(Directory.Exists(Path.Combine(rig.Box.Data, "smart-xray", "tmdb", "portraits")));
    }

    [Fact]
    public async Task FetchTmdbAsync_WithPermission_SavesSeparateReferences_AndSkipsExisting()
    {
        var listing = JsonSerializer.Serialize(new
        {
            profiles = Enumerable.Range(1, 9).Select(i => new { file_path = $"/p{i}.jpg" }).ToArray()
        });
        using var rig = new RefRig(req =>
        {
            var uri = req.RequestUri!;
            if (uri.AbsolutePath == "/3/person/7/images") return Listing(listing);
            // Distinct bytes per downloaded image so all six are stored.
            var index = int.Parse(Path.GetFileNameWithoutExtension(uri.AbsolutePath)[1..], CultureInfo.InvariantCulture);
            return Image(RefData.Jpeg((byte)index, 1));
        });
        var guid = RefData.Person(1);
        rig.Images.Add(guid, tmdb: 7);
        rig.Env = RefData.TmdbEnv;
        var media = RefData.Media("A", [RefData.LocalActor("Anna", guid, "Heldin")]);
        var settings = new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = true };

        var (saved, skipped) = await rig.Refs.FetchTmdbAsync(media, settings);
        Assert.Equal(6, saved);
        Assert.Equal(0, skipped);
        Assert.Equal(7, rig.Handler.Requests.Count);
        Assert.All(rig.Handler.Requests, request =>
        {
            var uri = request.RequestUri!;
            Assert.DoesNotContain("/credits", uri.AbsolutePath, StringComparison.Ordinal);
            Assert.DoesNotContain("/t/p/w185/", uri.AbsoluteUri, StringComparison.Ordinal);
            Assert.True(uri.Host is "api.themoviedb.org" or "image.tmdb.org");
        });
        var rows = rig.Store.FaceReferences("tmdb:7");
        Assert.Equal(6, rows.Length);
        Assert.All(rows, row =>
        {
            Assert.Equal(FaceReferenceSources.Tmdb, row.Source);
            Assert.Equal(FaceReferenceSources.TmdbRights, row.Rights);
            Assert.Equal("Anna", row.Name);
            Assert.Equal(rig.Now, row.Added);
            Assert.Equal(rig.Now + Store.FaceReferenceTmdbMaxAgeSeconds, row.Expires!.Value);
            Assert.Null(row.Note);
            Assert.True(row.Id > 0);
            Assert.True(File.Exists(Path.Combine(rig.Box.References, row.FileName)));
        });
        Assert.Equal(6, Directory.GetFiles(rig.Box.References).Length);
        // Separate storage: nothing in the display portrait cache or its metadata table.
        Assert.False(Directory.Exists(Path.Combine(rig.Box.Data, "smart-xray", "tmdb", "portraits")));
        Assert.Null(rig.Store.Tmdb("person:7"));
        Assert.Equal(0L, RefData.Count(rig.Box.Db, "SELECT count(*) FROM tmdb_cache"));

        // Candidates use the fetched references under the canonical actor key.
        var actor = Assert.Single(await rig.Refs.CandidatesAsync(media, settings));
        Assert.Equal(new[] { FaceReferenceSources.Tmdb }, actor.Sources);
        Assert.Equal(6, actor.Portraits.Length);
        Assert.All(actor.Portraits, p => Assert.Equal(actor.Key, p.Key));
        Assert.All(actor.Portraits, p => Assert.StartsWith(rig.Box.References + Path.DirectorySeparatorChar, p.Path));
        Assert.Empty(actor.Gaps);
        // A second call is a complete no-op: the actor already has a complete TMDB reference,
        // so it is not part of the fetch and nothing is saved or skipped.
        var before = rig.Handler.Requests.Count;
        Assert.Equal((0, 0), await rig.Refs.FetchTmdbAsync(media, settings));
        Assert.Equal(before, rig.Handler.Requests.Count);
        Assert.Equal(6, rig.Store.FaceReferences("tmdb:7").Length);
        Assert.Equal(6, Directory.GetFiles(rig.Box.References).Length);
    }

    [Fact]
    public async Task FetchTmdbAsync_LimitsSixteenPerCall_AndContinuesOnTheNextCall()
    {
        var listingOrder = new List<int>();
        using var rig = new RefRig(req =>
        {
            var uri = req.RequestUri!;
            var segments = uri.AbsolutePath.Split('/');
            if (segments.Length == 5 && segments[2] == "person" && segments[4] == "images")
            {
                var id = int.Parse(segments[3], CultureInfo.InvariantCulture);
                listingOrder.Add(id);
                return Listing(Profiles($"/p{id}.jpg"));
            }
            var index = int.Parse(Path.GetFileNameWithoutExtension(uri.AbsolutePath)[1..], CultureInfo.InvariantCulture);
            return Image(RefData.Jpeg((byte)index, 2));
        });
        var people = Enumerable.Range(1, 20).Select(RefData.Person).ToArray();
        for (int i = 0; i < people.Length; i++) rig.Images.Add(people[i], tmdb: i + 1);
        rig.Env = RefData.TmdbEnv;
        var credits = people.Select((p, i) => RefData.LocalActor($"A{i}", p, "Rolle")).ToArray();
        var media = RefData.Media("big", credits);
        var settings = new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = true };
        // The first four actors already have a usable operator reference.
        for (int i = 1; i <= 4; i++)
            await RefData.Upload(rig, $"tmdb:{i}", $"A{i - 1}", RefData.Jpeg((byte)(100 + i)));

        // 16 actors without any reference are fetched first, in candidate order: tmdb ids 5..20.
        var (saved1, skipped1) = await rig.Refs.FetchTmdbAsync(media, settings);
        Assert.Equal(16, saved1);
        Assert.Equal(4, skipped1);
        Assert.Equal(Enumerable.Range(5, 16).ToArray(), listingOrder.ToArray());
        Assert.Equal(32, rig.Handler.Requests.Count); // 16 listings + 16 images
        // The next call continues with the four skipped local actors (tmdb ids 1..4).
        var (saved2, skipped2) = await rig.Refs.FetchTmdbAsync(media, settings);
        Assert.Equal(4, saved2);
        Assert.Equal(0, skipped2);
        Assert.Equal(Enumerable.Range(1, 4).ToArray(), listingOrder.Skip(16).ToArray());
        Assert.Equal(40, rig.Handler.Requests.Count);
        Assert.All(Enumerable.Range(1, 20), id =>
            Assert.Contains(rig.Store.FaceReferences($"tmdb:{id}"), r => r.Source == FaceReferenceSources.Tmdb));
        // Operator references were not touched and still come first in the portrait order.
        for (int i = 1; i <= 4; i++)
            Assert.Contains(rig.Store.FaceReferences($"tmdb:{i}"), r => r.Source == FaceReferenceSources.Operator);
        // A third call finds nothing missing and sends no request.
        Assert.Equal((0, 0), await rig.Refs.FetchTmdbAsync(media, settings));
        Assert.Equal(40, rig.Handler.Requests.Count);
    }

    [Fact]
    public async Task FetchTmdbAsync_PrioritisesWithoutReference_ThenLocalCast_ThenExtras_AndUsesCachedDisplayCreditsOnly()
    {
        var listingOrder = new List<int>();
        using var rig = new RefRig(req =>
        {
            var uri = req.RequestUri!;
            var segments = uri.AbsolutePath.Split('/');
            if (segments.Length == 5 && segments[2] == "person" && segments[4] == "images")
            {
                var id = int.Parse(segments[3], CultureInfo.InvariantCulture);
                listingOrder.Add(id);
                return Listing(Profiles($"/p{id}.jpg"));
            }
            Assert.DoesNotContain("/credits", uri.AbsolutePath, StringComparison.Ordinal);
            var index = int.Parse(Path.GetFileNameWithoutExtension(uri.AbsolutePath)[1..], CultureInfo.InvariantCulture);
            return Image(RefData.Jpeg((byte)index, 3));
        });
        var l1 = RefData.Person(1);
        var l2 = RefData.Person(2);
        rig.Images.Add(l1, tmdb: 1);
        rig.Images.Add(l2, tmdb: 2);
        rig.Env = RefData.TmdbEnv;
        var media = RefData.Media("prio", [RefData.LocalActor("L1", l1, "Rolle1"), RefData.LocalActor("L2", l2, "Rolle2")], "movie:tmdb:550");
        // Extras come from the already cached display credits; no credit fetch may happen.
        rig.Store.SaveTmdbOk("movie:tmdb:550", TmdbJson.Encode([
            new TmdbCredit(3, "E1", "Gast", "/e1.jpg", 0),
            new TmdbCredit(4, "E2", "Gast", "/e2.jpg", 1)
        ]), RefData.Clock);
        var settings = new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = true };
        await RefData.Upload(rig, "tmdb:1", "L1", RefData.Jpeg(50)); // local actor with a reference
        await RefData.Upload(rig, "tmdb:3", "E1", RefData.Jpeg(51)); // TMDB extra with a reference

        var (saved, skipped) = await rig.Refs.FetchTmdbAsync(media, settings);
        Assert.Equal(4, saved);
        Assert.Equal(0, skipped);
        // No reference: L2 (local, id 2), E2 (extra, id 4). With reference: L1 (id 1), E1 (id 3).
        Assert.Equal(new[] { 2, 4, 1, 3 }, listingOrder.ToArray());
        Assert.Equal(8, rig.Handler.Requests.Count);
        Assert.All(rig.Handler.Requests, request =>
        {
            var uri = request.RequestUri!;
            Assert.True(uri.Host is "api.themoviedb.org" or "image.tmdb.org");
            Assert.Equal("https", uri.Scheme);
        });
        var extras = rig.Store.FaceReferences("tmdb:4");
        Assert.Single(extras);
        Assert.Equal(FaceReferenceSources.Tmdb, extras[0].Source);
        Assert.Equal("E2", extras[0].Name);
        // The display cache is unchanged (still only the two display credits; no person rows).
        Assert.Equal(2, rig.Store.TmdbCredits("movie:tmdb:550", RefData.Clock)!.Length);
        Assert.Null(rig.Store.Tmdb("person:1"));
        Assert.Null(rig.Store.Tmdb("person:4"));
        // A second call: all four actors now have a TMDB reference; nothing is eligible or fetched.
        Assert.Equal((0, 0), await rig.Refs.FetchTmdbAsync(media, settings));
        Assert.Equal(8, rig.Handler.Requests.Count);
        // The now-referenced extras are face candidates using their display keys.
        var candidates = await rig.Refs.CandidatesAsync(media, settings);
        Assert.Equal(4, candidates.Length);
        Assert.Equal(TmdbJson.ExtraKey(3, "Gast"), candidates[2].Key);
        Assert.Equal(TmdbJson.ExtraKey(4, "Gast"), candidates[3].Key);
        Assert.Contains(candidates[2].Sources, s => s == FaceReferenceSources.Operator);
        Assert.Contains(candidates[3].Sources, s => s == FaceReferenceSources.Tmdb);
    }

    [Fact]
    public async Task FetchTmdbAsync_ExpiredReferences_ArePurgedWithFiles_AndFetchedAgain()
    {
        var listing = JsonSerializer.Serialize(new
        {
            profiles = Enumerable.Range(1, 9).Select(i => new { file_path = $"/p{i}.jpg" }).ToArray()
        });
        int imageRequests = 0;
        using var rig = new RefRig(req =>
        {
            var uri = req.RequestUri!;
            if (uri.AbsolutePath == "/3/person/7/images") return Listing(listing);
            imageRequests++;
            var index = int.Parse(Path.GetFileNameWithoutExtension(uri.AbsolutePath)[1..], CultureInfo.InvariantCulture);
            return Image(RefData.Jpeg((byte)index, 7));
        });
        var guid = RefData.Person(1);
        rig.Images.Add(guid, tmdb: 7);
        rig.Env = RefData.TmdbEnv;
        var media = RefData.Media("A", [RefData.LocalActor("Anna", guid, "Heldin")]);
        var settings = new Settings { FaceJellyfinReferences = false, FaceTmdbReferences = true };

        Assert.Equal((6, 0), await rig.Refs.FetchTmdbAsync(media, settings));
        var first = rig.Store.FaceReferences("tmdb:7");
        Assert.Equal(6, first.Length);
        var firstFiles = first.Select(r => Path.Combine(rig.Box.References, r.FileName)).ToArray();
        Assert.All(firstFiles, f => Assert.True(File.Exists(f)));
        Assert.Equal(6, imageRequests);

        // Past the 150-day hard limit the old rows and files are removed and fetched again.
        rig.Now += Store.FaceReferenceTmdbMaxAgeSeconds + 1;
        Assert.Equal((6, 0), await rig.Refs.FetchTmdbAsync(media, settings));
        var second = rig.Store.FaceReferences("tmdb:7");
        Assert.Equal(6, second.Length);
        Assert.All(second, r =>
        {
            Assert.Equal(rig.Now + Store.FaceReferenceTmdbMaxAgeSeconds, r.Expires!.Value);
            Assert.Equal(rig.Now, r.Added);
            Assert.True(File.Exists(Path.Combine(rig.Box.References, r.FileName)));
        });
        Assert.All(firstFiles, f => Assert.False(File.Exists(f)));
        Assert.Equal(6, Directory.GetFiles(rig.Box.References).Length);
        Assert.Equal(12, imageRequests);
        Assert.Equal(14, rig.Handler.Requests.Count);
    }
}
