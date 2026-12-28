using System.Text.Json;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using SmartXRay;

namespace SmartXRay.Tests;

public class TmdbMergeTests
{
    private static readonly Media Film = new("A", "A1", 30_000, ["movie:tmdb:1"], 2, DateTime.UnixEpoch, "lib", []);

    private static Media WithCast(Credit[] cast) => Film with { Cast = cast };

    [Fact]
    public void Keys_UseMovieOrSeriesProviderIds_AndNeverTheEpisodeTmdbIdAsSeriesId()
    {
        var movie = new Movie();
        movie.ProviderIds["Tmdb"] = "550";
        Assert.Equal("movie:tmdb:550", TmdbKeys.For(movie));

        var series = new Series();
        series.ProviderIds["Tmdb"] = "500";
        var episode = new Episode { SeriesId = Guid.NewGuid(), ParentIndexNumber = 2, IndexNumber = 3 };
        episode.ProviderIds["Tmdb"] = "999";
        // Without a loadable series no key is produced; the episode's own TMDB id is not a series id.
        Assert.Null(TmdbKeys.For(episode));
        Assert.Equal("episode:tmdb:500:s2:e3", TmdbKeys.For(episode, id => id == episode.SeriesId ? series : null));
        Assert.Equal("episode:tmdb:500:s2:e3", TmdbKeys.Episode(series.ProviderIds, 2, 3));
        Assert.DoesNotContain("999", TmdbKeys.Episode(series.ProviderIds, 2, 3)!);

        Assert.Null(TmdbKeys.Episode(new Dictionary<string, string>(), 1, 1));
        Assert.Null(TmdbKeys.Episode(series.ProviderIds, null, 3));
        Assert.Null(TmdbKeys.Episode(series.ProviderIds, -1, 3));
        Assert.Null(TmdbKeys.Movie(new Dictionary<string, string> { ["Tmdb"] = "abc" }));
        Assert.Null(TmdbKeys.Movie(new Dictionary<string, string> { ["Tmdb"] = "0" }));
    }

    [Fact]
    public void TryParse_RoundTripsKeys_AndRejectsArbitraryPaths()
    {
        Assert.True(TmdbKeys.TryParse("movie:tmdb:550", out var film));
        Assert.False(film.Episode);
        Assert.Equal(550, film.MovieId);
        Assert.True(TmdbKeys.TryParse("episode:tmdb:500:s0:e12", out var episode));
        Assert.True(episode.Episode);
        Assert.Equal(500, episode.SeriesId);
        Assert.Equal(0, episode.Season);
        Assert.Equal(12, episode.EpisodeNumber);

        foreach (var bad in new[]
                 {
                     null, "", "movie:tmdb:0", "movie:tmdb:01", "movie:tmdb:1/../2", "movie:tmdb:1?x=1",
                     "episode:tmdb:1:s2", "episode:tmdb:1:s-1:e2", "episode:tmdb:1:s2:e", "tv:tmdb:1",
                     "https://api.themoviedb.org/3/movie/1/credits"
                 })
            Assert.False(TmdbKeys.TryParse(bad, out _));
    }

    [Fact]
    public void Json_RoundTripsValidatedCredits_AndRejectsMalformedDocuments()
    {
        var people = new[]
        {
            new TmdbCredit(1, "Anna", "Heldin", "/abc123.jpg", 0),
            new TmdbCredit(2, "Ben", null, null, 1)
        };
        var decoded = TmdbJson.Decode(TmdbJson.Encode(people))!;
        Assert.Equal(people, decoded);
        Assert.Null(TmdbJson.Decode("not json"));
        Assert.Null(TmdbJson.Decode("{\"v\":2,\"people\":[]}"));
        var unsafeProfile = TmdbJson.Decode("{\"v\":1,\"people\":[{\"personId\":1,\"name\":\"A\",\"role\":null,\"profile\":\"/../x.jpg\",\"order\":0}]}")!;
        Assert.Null(unsafeProfile.Single().Profile);
        var invalid = JsonSerializer.Serialize(new
        {
            v = 1,
            people = new[]
            {
                new { personId = 0, name = "Zero", role = (string?)null, profile = (string?)null, order = 0 },
                new { personId = 3, name = "", role = (string?)null, profile = (string?)null, order = 0 },
                new { personId = 4, name = "Ok", role = (string?)new string('r', 301), profile = (string?)null, order = 0 },
                new { personId = 5, name = "Gut", role = (string?)"Rolle", profile = (string?)null, order = 0 }
            }
        });
        Assert.Equal(new[] { 5 }, TmdbJson.Decode(invalid)!.Select(p => p.PersonId).ToArray());
    }

    [Fact]
    public void Json_ValidatesImagePathsNamesAndMagicBytes()
    {
        Assert.True(TmdbJson.Profile("/abc123.jpg"));
        Assert.True(TmdbJson.Profile("/abc123.webp"));
        Assert.False(TmdbJson.Profile("abc123.jpg"));
        Assert.False(TmdbJson.Profile("/../abc.jpg"));
        Assert.False(TmdbJson.Profile("/abc.jpg?x=1"));
        Assert.False(TmdbJson.Profile("/abc123.gif"));
        Assert.False(TmdbJson.Profile("https://image.tmdb.org/t/p/w185/abc.jpg"));

        Assert.Equal("anna maria", TmdbJson.NormalizeName("  Anna   MARIA  "));
        Assert.Equal(TmdbJson.RoleHash("Heldin"), TmdbJson.RoleHash("Heldin"));
        Assert.Equal(12, TmdbJson.RoleHash("Heldin").Length);
        Assert.StartsWith("tm-42-", TmdbJson.ExtraKey(42, "Heldin"));
        Assert.Equal(TmdbJson.RoleHash(""), TmdbJson.ExtraKey(42, null)[6..]);

        Assert.Equal("image/jpeg", TmdbJson.ImageContentType([0xFF, 0xD8, 0xFF, 0xE0]));
        Assert.Equal("image/png", TmdbJson.ImageContentType([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]));
        Assert.Equal("image/webp", TmdbJson.ImageContentType("RIFF0000WEBP"u8));
        Assert.Null(TmdbJson.ImageContentType("<html>"u8));
    }

    [Fact]
    public void View_AddsOnlyMissingNormalisedTmdbNames_AndMarksThemAsTmdb()
    {
        var local = new[]
        {
            new Credit("jf-anna-role", "Anna", "Heldin", ImageId: "11111111111111111111111111111111"),
            new Credit("jf-ben-role", "Ben", "Pilot", ImageId: "22222222222222222222222222222222")
        };
        var tmdb = new[]
        {
            new TmdbCredit(1, " anna ", "Andere", null, 0),
            new TmdbCredit(2, "Cara", "Selbst", "/abc123.jpg", 1),
            new TmdbCredit(3, "Dana", "Gast", null, 2)
        };
        var view = new SceneView(local, null, [], tmdb: tmdb);
        var result = view.Lookup(WithCast(local), null, null, 0.5);

        Assert.True(result.Tmdb);
        Assert.Equal(new[] { "Anna", "Ben", "Cara", "Dana" }, result.Entries.Select(e => e.Name).ToArray());
        var cara = result.Entries.Single(e => e.Name == "Cara");
        Assert.Equal("tm-2-" + TmdbJson.RoleHash("Selbst"), cara.Key);
        Assert.Equal("Selbst", cara.Role);
        Assert.Null(cara.ImageId);
        Assert.Equal("tmdb", cara.CharacterImageId);
        Assert.Null(cara.Confidence);
        Assert.Equal("Besetzung", cara.Source);
        Assert.Equal(2, view.TmdbExtra(cara.Key)!.PersonId);
        Assert.Null(result.Entries.Single(e => e.Name == "Anna").CharacterImageId);
        Assert.Equal("11111111111111111111111111111111", result.Entries.Single(e => e.Name == "Anna").ImageId);
        var json = JsonSerializer.Serialize(result, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Contains("\"tmdb\":true", json, StringComparison.Ordinal);
        Assert.Contains("\"characterImageId\":\"tmdb\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void View_CapsAddedEntriesAt100_AndValidatesLabels()
    {
        var tmdb = Enumerable.Range(1, 130)
            .Select(i => new TmdbCredit(i, $"Person {i}", "Rolle", null, i))
            .Prepend(new TmdbCredit(999, "\u0001bad", null, null, 0))
            .Append(new TmdbCredit(1000, "Lange Rolle", new string('r', 301), null, 0))
            .ToArray();
        var view = new SceneView([], null, [], tmdb: tmdb);
        var entries = view.Lookup(Film, null, null, 0.5).Entries;
        Assert.Equal(100, entries.Length);
        Assert.All(entries, e => Assert.Equal("tmdb", e.CharacterImageId));
        Assert.Equal("Person 1", entries[0].Name);
        Assert.DoesNotContain(entries, e => e.Name == "Person 101");
        Assert.DoesNotContain(entries, e => e.Name == "\u0001bad" || e.Name == "Lange Rolle");
    }

    [Fact]
    public void View_KeepsTimelinePeopleAndImportedKeysAwayFromTmdbMarking()
    {
        var importedKey = TmdbJson.ExtraKey(9, "Rolle");
        var timeline = new Timeline("smart-xray/1", "Import", 30_000, "Importquelle",
            [new("imp-tim", "Tim", "Rolle"), new(importedKey, "Import", "Rolle")],
            [new(0, 10_000, "imp-tim", 0.9, "Quelle")]);
        var tmdb = new[]
        {
            new TmdbCredit(7, "Tim", "Andere", null, 0),       // already present in the timeline
            new TmdbCredit(8, "Cara", "Rolle", null, 1),       // genuinely new
            new TmdbCredit(9, "Tmd", "Rolle", null, 2)         // key collides with an imported key
        };
        var view = new SceneView([], timeline, [], tmdb: tmdb);

        var inScene = view.Lookup(Film, 5_000, null, 0.5);
        Assert.False(inScene.Tmdb);
        Assert.Equal("imp-tim", Assert.Single(inScene.Entries).Key);

        var general = view.Lookup(Film, null, null, 0.5);
        Assert.True(general.Tmdb);
        Assert.Equal(new[] { "imp-tim", importedKey, TmdbJson.ExtraKey(8, "Rolle") },
            general.Entries.Select(e => e.Key).ToArray());
        Assert.Null(general.Entries.Single(e => e.Key == importedKey).CharacterImageId);
        Assert.Equal("tmdb", general.Entries.Single(e => e.Key == TmdbJson.ExtraKey(8, "Rolle")).CharacterImageId);
        Assert.Null(view.TmdbExtra(importedKey));
        Assert.Null(view.TmdbExtra("imp-tim"));
    }

    [Fact]
    public void View_WithoutTmdbData_KeepsResultFalseAndDoesNotMarkEntries()
    {
        var local = new[] { new Credit("jf-a", "Anna", "Heldin", ImageId: "11111111111111111111111111111111", CharacterImage: true) };
        var view = new SceneView(local, null, []);
        var result = view.Lookup(WithCast(local), null, null, 0.5);
        Assert.False(result.Tmdb);
        var entry = Assert.Single(result.Entries);
        Assert.Equal("local", entry.CharacterImageId);
        Assert.Null(view.TmdbExtra(entry.Key));
        Assert.False(new SceneView([], null, []).Lookup(Film, null, null, 0.5).Tmdb);
    }
}
