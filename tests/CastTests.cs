using System.Text.Json;
using SmartXRay;
using SmartXRay.Faces;

namespace SmartXRay.Tests;

public class CastTests : IDisposable
{
    private const long Duration = 30_000;
    private readonly string _db = Path.Combine(Path.GetTempPath(), "sxr-cast-" + Guid.NewGuid().ToString("N") + ".db");
    private static readonly Media Film = new("A", "A1", Duration, ["movie:tmdb:10"], 2, DateTime.UnixEpoch,
        "lib", [new("jf-fallback", "Fallback Person", "Nebenrolle")]);

    public void Dispose()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(_db + suffix);
    }

    private static Voice V(string language, string name, bool original, string source = "Demo-Quelle") =>
        new(language, name, original, source);

    private static Timeline CastDoc => new("smart-xray/1", "Demo-Fassung", Duration, "Demo-Metadaten",
        [
            new("spider-tom", "Demo Darsteller A", "Spider-Man",
                [V("en", "Demo Original A", true), V("en", "Demo Original A2", true),
                 V("de", "Demo Synchron A1", false), V("de", "Demo Synchron A2", false, "Zweite Demo-Quelle"),
                 V("it", "Demo Synchron IT", false)],
                CharacterId: "spider-man", ActorId: "demo-tom", Assignment: "confirmed",
                CharacterAliases: ["Peter Parker"], Masked: true),
            new("spider-andrew", "Demo Darsteller B", "Spider-Man",
                [V("en", "Demo Original B", true), V("de", "Demo Synchron B", false)],
                CharacterId: "spider-man", ActorId: "demo-andrew", Assignment: "confirmed", Masked: true),
            new("zack", "Demo Zwilling A", "Zack Martin", CharacterId: "zack-martin",
                ActorId: "demo-dylan", Assignment: "confirmed", TwinGroup: "martin-twins"),
            new("cody", "Demo Zwilling B", "Cody Martin", CharacterId: "cody-martin",
                ActorId: "demo-cole", Assignment: "confirmed", TwinGroup: "martin-twins"),
            new("nathan", "Demo Darsteller A", "Nathan Drake", CharacterId: "nathan-drake",
                ActorId: "demo-tom", Assignment: "confirmed")
        ],
        [
            new(0, 4_000, "spider-tom", 1, "Import"),
            new(0, 4_000, "zack", 1, "Import"),
            new(4_000, 8_000, "spider-andrew", 1, "Import"),
            new(4_000, 8_000, "cody", 1, "Import"),
            new(8_000, 12_000, "spider-tom", 1, "Import"),
            new(8_000, 12_000, "nathan", 1, "Import")
        ],
        Characters:
        [
            new("spider-man", "Spider-Man", ["Peter Parker", "Spider-Man / Peter Parker"], Masked: true, Image: true),
            new("zack-martin", "Zack Martin", TwinGroup: "martin-twins"),
            new("cody-martin", "Cody Martin", TwinGroup: "martin-twins"),
            new("nathan-drake", "Nathan Drake")
        ]);

    private static Timeline Parse(Timeline doc) =>
        Importer.Parse(JsonSerializer.SerializeToUtf8Bytes(doc), Film);

    [Fact]
    public void ExtendedTimeline_KeepsLegacyFieldsAndResolvesCharactersPerformersTwinsAndVoices()
    {
        var doc = Parse(CastDoc);
        using var db = new Store(_db);
        db.Observe(Film, false, false);
        Assert.True(db.Save(Film, doc, "admin"));

        var view = db.Read(Film);
        var first = view.Lookup(Film, 1_000, "de", .85);
        Assert.True(first.InScene);
        Assert.Equal(2, first.Entries.Length);
        var tom = Assert.Single(first.Entries, e => e.Key == "spider-tom");
        Assert.Equal("Demo Darsteller A", tom.Name);
        Assert.Equal("Spider-Man", tom.Role);
        Assert.Equal("Spider-Man", tom.CharacterName);
        Assert.Equal("spider-man", tom.CharacterId);
        Assert.Equal("demo-tom", tom.ActorId);
        Assert.Equal(new[] { "Peter Parker", "Spider-Man / Peter Parker" }, tom.CharacterAliases);
        Assert.True(tom.Masked);
        Assert.Equal(CastAssignments.Confirmed, tom.AssignmentCertainty);
        Assert.Equal("local", tom.CharacterImageId);
        // The scalar fields stay for older clients; all explicit speakers are preserved.
        Assert.Equal("Demo Original A", tom.OriginalVoice);
        Assert.Equal("Demo Synchron A1", tom.DubVoice);
        Assert.Equal(2, tom.OriginalVoices!.Length);
        Assert.Equal(2, tom.DubVoices!.Length);
        Assert.Equal(new[] { "Demo Synchron A1", "Demo Synchron A2" }, tom.DubVoices.Select(v => v.Name).ToArray());
        Assert.Equal(new[] { "Demo Original A", "Demo Original A2" }, tom.OriginalVoices.Select(v => v.Name).ToArray());
        Assert.All(tom.OriginalVoices, v => Assert.True(v.Original));
        Assert.All(tom.DubVoices, v => Assert.False(v.Original));

        var zack = Assert.Single(first.Entries, e => e.Key == "zack");
        Assert.Equal("zack-martin", zack.CharacterId);
        Assert.Equal("demo-dylan", zack.ActorId);
        Assert.Equal("martin-twins", zack.TwinGroup);

        // Two actors for the same character, selected by the scene timeline.
        var second = view.Lookup(Film, 5_000, "de", .85);
        var andrew = Assert.Single(second.Entries, e => e.Key == "spider-andrew");
        Assert.Equal("spider-man", andrew.CharacterId);
        Assert.Equal("demo-andrew", andrew.ActorId);
        Assert.Single(andrew.DubVoices!);
        Assert.Equal("Demo Synchron B", andrew.DubVoices![0].Name);
        var cody = Assert.Single(second.Entries, e => e.Key == "cody");
        Assert.Equal("cody-martin", cody.CharacterId);
        Assert.NotEqual(zack.ActorId, cody.ActorId);
        Assert.NotEqual(zack.CharacterId, cody.CharacterId);
        Assert.Equal("martin-twins", cody.TwinGroup);

        // One actor with two distinct characters is kept as two roles, not merged.
        var multiple = view.Lookup(Film, 9_000, null, .85);
        Assert.Equal(2, multiple.Entries.Count(e => e.ActorId == "demo-tom"));
        Assert.Equal(new[] { "nathan", "spider-tom" }, multiple.Entries.Where(e => e.ActorId == "demo-tom")
            .Select(e => e.Key).Order().ToArray());
        Assert.Equal(2, multiple.Entries.Where(e => e.ActorId == "demo-tom").Select(e => e.CharacterId).Distinct().Count());
    }

    [Fact]
    public void VoiceSelection_OnlyShowsTheSelectedDub_AndNeverInventsMissingSpeakers()
    {
        using var db = new Store(_db);
        db.Observe(Film, false, false);
        Assert.True(db.Save(Film, Parse(CastDoc), "admin"));
        Result At(string? language) => db.Read(Film).Lookup(Film, 1_000, language, .85);

        var italian = Assert.Single(At("it-IT").Entries, e => e.Key == "spider-tom");
        Assert.Single(italian.DubVoices!);
        Assert.Equal("Demo Synchron IT", italian.DubVoice);
        Assert.Equal("Demo Synchron IT", italian.DubVoices![0].Name);
        Assert.Equal(2, italian.OriginalVoices!.Length);
        Assert.Equal("Demo Original A", italian.OriginalVoice);

        var unknown = Assert.Single(At(null).Entries, e => e.Key == "spider-tom");
        Assert.Null(unknown.DubVoice);
        Assert.Empty(unknown.DubVoices!);
        Assert.Equal(2, unknown.OriginalVoices!.Length);

        var french = Assert.Single(At("fr").Entries, e => e.Key == "spider-tom");
        Assert.Null(french.DubVoice);
        Assert.Empty(french.DubVoices!);
        Assert.Equal(2, french.OriginalVoices!.Length);

        var zack = Assert.Single(At("de").Entries, e => e.Key == "zack");
        Assert.Null(zack.OriginalVoice);
        Assert.Null(zack.DubVoice);
        Assert.Empty(zack.OriginalVoices!);
        Assert.Empty(zack.DubVoices!);

        // A manual correction replaces only its slot and clearing restores imported evidence.
        db.Change(Film, new("spider-tom", "de", "Manuelle DE-Stimme", false));
        var replaced = Assert.Single(At("de").Entries, e => e.Key == "spider-tom");
        Assert.Equal("Manuelle DE-Stimme", replaced.DubVoice);
        Assert.Equal(new[] { "Manuelle DE-Stimme" }, replaced.DubVoices!.Select(v => v.Name).ToArray());
        Assert.Equal(2, replaced.OriginalVoices!.Length);
        db.Change(Film, new("spider-tom", "de", "", false));
        var restored = Assert.Single(At("de").Entries, e => e.Key == "spider-tom");
        Assert.Equal(2, restored.DubVoices!.Length);
        Assert.Equal("Demo Synchron A1", restored.DubVoice);
    }

    [Fact]
    public void MaskedAssignment_IsEstimatedUnlessDocumented_AndCostumeNeverConfirmsItself()
    {
        var masked = new Timeline("smart-xray/1", "Demo", Duration, "Demo-Quelle",
            [
                new("masked-default", "Demo Person", "Maskierte Figur", CharacterId: "masked-char", Masked: true),
                new("masked-confirmed", "Demo Person 2", "Maskierte Figur 2", CharacterId: "masked-char-2",
                    Masked: true, Assignment: "confirmed"),
                new("legacy", "Demo Person 3", "Alltagsrolle")
            ], [], Characters: [new("masked-char", "Maskierte Figur", Masked: true)]);
        using var db = new Store(_db);
        db.Observe(Film, false, false);
        Assert.True(db.Save(Film, Parse(masked), "admin"));
        var entries = db.Read(Film).Lookup(Film, null, null, .85).Entries.ToDictionary(e => e.Key);
        Assert.True(entries["masked-default"].Masked);
        Assert.Equal(CastAssignments.Estimated, entries["masked-default"].AssignmentCertainty);
        Assert.Equal(CastAssignments.Confirmed, entries["masked-confirmed"].AssignmentCertainty);
        Assert.False(entries["legacy"].Masked);
        Assert.Equal(CastAssignments.Confirmed, entries["legacy"].AssignmentCertainty);

        // An overlay that labels a role as masked but supplies no confirmation stays estimated.
        db.SaveCastEdit(Film, new("jf-fallback", CharacterId: "masked-char", CharacterName: "Maskierte Figur",
            Masked: true, ActorId: "demo-fallback"));
        var estimated = Assert.Single(db.Read(Film).Lookup(Film, null, null, .85).Entries, e => e.Key == "jf-fallback");
        Assert.Equal("masked-char", estimated.CharacterId);
        Assert.Equal("Maskierte Figur", estimated.Role);
        Assert.Equal("demo-fallback", estimated.ActorId);
        Assert.True(estimated.Masked);
        Assert.Equal(CastAssignments.Estimated, estimated.AssignmentCertainty);

        db.SaveCastEdit(Film, new("jf-fallback", CharacterId: "masked-char", CharacterName: "Maskierte Figur",
            Masked: true, ActorId: "demo-fallback", Assignment: "confirmed"));
        var confirmed = Assert.Single(db.Read(Film).Lookup(Film, null, null, .85).Entries, e => e.Key == "jf-fallback");
        Assert.Equal(CastAssignments.Confirmed, confirmed.AssignmentCertainty);
    }

    [Fact]
    public void ManualCastEdit_IsPersistentAndRevokedWhenTheRoleOrVersionChanges()
    {
        using (var db = new Store(_db))
        {
            db.Observe(Film, false, false);
            Assert.True(db.Save(Film, Parse(CastDoc), "admin"));
            db.SaveCastEdit(Film, new("spider-tom", ActorId: "manual-tom", ActorName: "Manueller Darsteller",
                CharacterId: "friendly-neighborhood", CharacterName: "Freundlicher Nachbar",
                Aliases: ["Spider-Man", "Peter Parker"], Masked: true, TwinGroup: "manual-twins",
                Assignment: "confirmed", CharacterImage: true));
            var entry = Assert.Single(db.Read(Film).Lookup(Film, 1_000, null, .85).Entries, e => e.Key == "spider-tom");
            Assert.Equal("Manueller Darsteller", entry.Name);
            Assert.Equal("Freundlicher Nachbar", entry.Role);
            Assert.Equal("friendly-neighborhood", entry.CharacterId);
            Assert.Equal(new[] { "Spider-Man", "Peter Parker" }, entry.CharacterAliases);
            Assert.Equal("manual-tom", entry.ActorId);
            Assert.Equal("manual-twins", entry.TwinGroup);
            Assert.Equal("local", entry.CharacterImageId);
            Assert.Equal(CastAssignments.Confirmed, entry.AssignmentCertainty);
            Assert.Single(db.CastEdits("A"));
        }
        using (var reopened = new Store(_db))
        {
            var entry = Assert.Single(reopened.Read(Film).Lookup(Film, 1_000, null, .85).Entries, e => e.Key == "spider-tom");
            Assert.Equal("Manueller Darsteller", entry.Name);
            // A replacement import that reuses the same key for a different role removes the overlay.
            var replacement = CastDoc with
            {
                People = CastDoc.People.Select(p => p.Key == "spider-tom"
                    ? p with { Name = "Andere Person", Role = "Andere Rolle", CharacterId = null } : p).ToArray()
            };
            Assert.True(reopened.Save(Film, replacement, "admin"));
            Assert.Empty(reopened.CastEdits("A"));
        }
        using (var version = new Store(_db))
        {
            version.Observe(Film with { Fingerprint = "A2" }, false, false);
            Assert.Empty(version.CastEdits("A"));
            Assert.False(version.Read(Film).Contains("spider-andrew"));
        }
    }

    [Fact]
    public void ImportValidation_RejectsUnsafeIdsAliasesAssignmentsAndDuplicates()
    {
        byte[] Bytes(Timeline d) => JsonSerializer.SerializeToUtf8Bytes(d);
        Timeline One(Credit c, Character[]? characters = null) => new("smart-xray/1", "Demo", Duration, "Quelle",
            [c], [], Characters: characters);
        Assert.Throws<InvalidDataException>(() => Parse(One(new("a", "A", "Rolle", CharacterId: "bad id"))));
        Assert.Throws<InvalidDataException>(() => Parse(One(new("a", "A", "Rolle", ActorId: "bad actor"))));
        Assert.Throws<InvalidDataException>(() => Parse(One(new("a", "A", "Rolle", TwinGroup: "bad group"))));
        Assert.Throws<InvalidDataException>(() => Parse(One(new("a", "A", "Rolle", Assignment: "guessed"))));
        Assert.Throws<InvalidDataException>(() => Parse(One(new("a", "A", "Rolle",
            CharacterAliases: Enumerable.Repeat("Alias", 21).ToArray()))));
        Assert.Throws<InvalidDataException>(() => Parse(One(new("a", "A", "Rolle"),
            [new("char", "Char", Masked: true, TwinGroup: "bad group")])));
        Assert.Throws<InvalidDataException>(() => Parse(One(new("a", "A", "Rolle"), [
            new("duplicate", "Char A"), new("duplicate", "Char B")])));
        Assert.Throws<InvalidDataException>(() => Importer.Parse(Bytes(One(new("a", "A", "Rolle",
            [V("de", "Stimme", false), V("de-DE", "Stimme", false)]))), Film));
        // Multiple explicit voices of the same language are valid when they are distinct claims.
        var valid = Parse(One(new("a", "A", "Rolle", [V("de", "Stimme A", false), V("de", "Stimme B", false)])));
        Assert.Equal(2, valid.People[0].Voices!.Length);
        Assert.Throws<InvalidDataException>(() => CastResolver.Normalize(new CastEdit("bad key")));
        Assert.Throws<InvalidDataException>(() => CastResolver.Normalize(new CastEdit("ok", Assignment: "guess")));
    }

    [Fact]
    public void AmbiguousMultiRoleActor_IsNotChosenByFaceEvidence()
    {
        using var db = new Store(_db);
        var media = new Media("A", "A1", Duration, [], 2, DateTime.UnixEpoch, "lib",
            [new("role-hallie", "Demo Zwilling", "Hallie"), new("role-annie", "Demo Zwilling", "Annie")]);
        db.Observe(media, false, false);
        Assert.Equal(FaceRequest.Queued, db.QueueFace(media, 5_000, true, .55, false));
        while (db.Next([]) is { } job) db.End(job);
        var face = db.NextFace([])!;
        Assert.True(db.CompleteFace(face, media,
            [new(3_000, 8_000, "role-hallie", .72, "Lokaler Gesichtsabgleich · Trickplay")]));
        var view = db.Read(media);
        // The same actor is credited as two distinct characters; a face must not pick one.
        var result = view.Lookup(media, 4_000, null, .95, .70);
        Assert.False(result.InScene);
        Assert.Equal(2, result.Entries.Length);
        Assert.Contains(result.Entries, e => e.Key == "role-hallie");
        Assert.Contains(result.Entries, e => e.Key == "role-annie");
    }

    [Fact]
    public void TwinGroups_UseAHigherMarginOnlyForDocumentedTwinActors()
    {
        var cast = CastResolver.Build(Parse(CastDoc), Film.Cast);
        FaceCandidate Candidate(string key, string name, string? role) =>
            new("id-" + key, name, role, key, null, null, true, false, [], [], []);
        var twins = FaceRecognition.TwinGroupsFor(
            [Candidate("zack", "Demo Zwilling A", "Zack Martin"), Candidate("cody", "Demo Zwilling B", "Cody Martin")], cast);
        var group = Assert.Single(twins);
        Assert.Equal(new[] { "cody", "zack" }, group.Order().ToArray());

        // A single twin in view does not enlarge the margin.
        Assert.Empty(FaceRecognition.TwinGroupsFor([Candidate("zack", "Demo Zwilling A", "Zack Martin")], cast));
        // The actor with two characters is handled by withholding the role, not by a twin group.
        Assert.Empty(FaceRecognition.TwinGroupsFor([Candidate("spider-tom", "Demo Darsteller A", "Spider-Man")], cast));
        var ambiguous = CastResolver.AmbiguousRoleKeys(cast);
        Assert.Contains("spider-tom", ambiguous);
        Assert.Contains("nathan", ambiguous);
        Assert.DoesNotContain("zack", ambiguous);
        Assert.DoesNotContain("cody", ambiguous);
        Assert.Throws<InvalidDataException>(() => FaceEngine.ValidateRequest(
            [new Portrait("zack", "a.jpg"), new Portrait("cody", "b.jpg")], [], .55, 1, 512,
            [["zack", "zack"]]));
        Assert.Throws<InvalidDataException>(() => FaceEngine.ValidateRequest(
            [new Portrait("zack", "a.jpg")], [], .55, 1, 512, [["zack", "unknown"]]));
        FaceEngine.ValidateRequest([new Portrait("zack", "a.jpg"), new Portrait("cody", "b.jpg")], [], .55, 1, 512,
            [["zack", "cody"]], .15);
    }

    [Fact]
    public void LegacyTimelineAndExistingDatabase_RemainCompatible()
    {
        using (var raw = new Microsoft.Data.Sqlite.SqliteConnection(
                   new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = _db, Pooling = false }.ToString()))
        {
            raw.Open();
            using var command = raw.CreateCommand();
            command.CommandText = """
                CREATE TABLE legacy_marker(value TEXT NOT NULL);
                INSERT INTO legacy_marker VALUES('keep');
                PRAGMA user_version=5;
                """;
            command.ExecuteNonQuery();
        }
        using var db = new Store(_db);
        using (var check = new Microsoft.Data.Sqlite.SqliteConnection(
                   new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = _db, Pooling = false }.ToString()))
        {
            check.Open();
            using var command = check.CreateCommand();
            command.CommandText = "SELECT value FROM legacy_marker";
            Assert.Equal("keep", command.ExecuteScalar());
        }
        db.Observe(Film, false, false);
        var legacy = Parse(new Timeline("smart-xray/1", "Alt", Duration, "Altquelle",
            [new("a", "Person A", "Rolle A", [V("deu", "Altstimme", false)])],
            [new(0, 4_000, "a", 1)]));
        Assert.True(db.Save(Film, legacy, "admin"));
        var entry = Assert.Single(db.Read(Film).Lookup(Film, 1_000, "de", .85).Entries);
        Assert.Equal("a", entry.Key);
        Assert.Equal("Person A", entry.Name);
        Assert.Equal("Rolle A", entry.Role);
        Assert.Equal("a", entry.CharacterId);
        Assert.Equal("Altstimme", entry.DubVoice);
        Assert.False(entry.Masked);
        Assert.Equal(CastAssignments.Confirmed, entry.AssignmentCertainty);
        using var verify = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = _db, Pooling = false }.ToString());
        verify.Open();
        using var version = verify.CreateCommand();
        version.CommandText = "PRAGMA user_version";
        Assert.Equal(6L, Convert.ToInt64(version.ExecuteScalar()));
    }

    [Fact]
    public void ShippedExampleDocuments_AreValidAndContainTheExtendedFields()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../examples"));
        var media = new Media("A", "A1", 40_000, [], 2, DateTime.UnixEpoch, "lib", []);
        var animation = Importer.Parse(File.ReadAllBytes(Path.Combine(root, "Animation.smartxray.json")), media);
        Assert.Equal(2, animation.Characters!.Length);
        Assert.All(animation.People.Where(p => p.Key.StartsWith("nova-")), p => Assert.Equal("nova", p.CharacterId));
        Assert.Equal(3, animation.People.First(p => p.Key == "nova-adult").Voices!.Length);
        var masked = Importer.Parse(File.ReadAllBytes(Path.Combine(root, "MaskedTwins.smartxray.json")), media);
        Assert.Contains(masked.People, p => p.Assignment == "estimated");
        Assert.True(masked.Characters!.Single(c => c.Id == "night-moth").Masked);
        var resolved = new SceneView([], masked, []).Lookup(media, null, null, .5);
        var estimated = resolved.Entries.Single(e => e.Key == "night-moth-estimate");
        Assert.True(estimated.Masked);
        Assert.Equal(CastAssignments.Estimated, estimated.AssignmentCertainty);
        Assert.Equal(CastAssignments.Confirmed,
            resolved.Entries.Single(e => e.Key == "night-moth-confirmed").AssignmentCertainty);
        var zack = masked.People.Single(p => p.Key == "zack");
        var cody = masked.People.Single(p => p.Key == "cody");
        Assert.NotEqual(zack.ActorId, cody.ActorId);
        Assert.NotEqual(zack.CharacterId, cody.CharacterId);
        Assert.Equal(masked.Characters!.Single(c => c.Id == "zack").TwinGroup,
            masked.Characters!.Single(c => c.Id == "cody").TwinGroup);
        var legacy = Importer.Parse(File.ReadAllBytes(Path.Combine(root, "Film.smartxray.json")), media);
        Assert.Null(legacy.Characters);
        Assert.Null(legacy.People[0].CharacterId);
    }
}
