using System.Text;
using System.Text.Json;
using SmartXRay;
using SmartXRay.Analysis;

public class StoreTests : IDisposable
{
    private readonly string _db = Path.Combine(Path.GetTempPath(), Guid.NewGuid()+".db");
    private readonly Media _media = new("A", "A1", 30000, ["movie:tmdb:10"], 2, DateTime.UnixEpoch,
        "lib", [new("jf", "Person", "Figur")]);
    private static readonly Timeline Doc = new("smart-xray/1", "Test", 30000, "Studio",
        [new("a","A", "Pilot", [new("en","Original",true,"Abspann"),new("deu","Stimme",false,"Abspann")]),
         new("b","B")],
        [new(0,10000,"a",1),new(9000,15000,"b",.9),new(15000,30000,"b",.4)]);
    public void Dispose()
    {
        foreach (var suffix in new[]{"","-wal","-shm"}) File.Delete(_db+suffix);
    }

    [Fact]
    public void SqlitePersistsAndInvalidatesVersions()
    {
        using (var db = new Store(_db))
        {
            db.Observe(_media, true, true);
            Assert.Equal("A",db.Next([])!.Id);
            db.Save(_media, Doc,"admin");
            Assert.Null(db.Next([]));
            Assert.False(db.Save(_media, Doc with { Scenes=[] }, "sidecar"));
            Assert.True(db.Read(_media).Lookup(_media, 9999,"eng",.8).InScene);
        }
        using var reopened = new Store(_db);
        Assert.True(reopened.Read(_media).Lookup(_media, 0,null,.8).InScene);
        var replacement = _media with { Fingerprint="A2" };
        reopened.Observe(replacement,false,true);
        Assert.False(reopened.Read(replacement).Lookup(replacement, 0,null,.8).InScene);
        Assert.False(reopened.Save(_media,Doc,"admin"));
        Assert.Equal(1, reopened.Stats(0,false).Missing);
    }

    [Fact]
    public void OverlapSeekAndVoiceCorrections()
    {
        using var db = new Store(_db);
        db.Observe(_media, false, false);
        db.Save(_media, Doc, "admin");
        Result At(int n, string? language = "ger") => db.Read(_media).Lookup(_media,n,language,.85);
        Assert.Equal(9000,At(0).EndMs);
        Assert.Equal(2,At(9000).Entries.Length);
        Assert.Equal("B",Assert.Single(At(10000).Entries).Name);
        Assert.False(At(15000).InScene);
        Assert.Equal("Stimme",At(8000,"de-DE").Entries.Single().DubVoice);
        Assert.Null(At(0,null).Entries.Single().DubVoice);
        Assert.Equal("Original",At(0,"it").Entries.Single().OriginalVoice);
        db.Change(_media,new("a","de","Neu",false));
        Assert.Equal("Neu",At(0).Entries.Single().DubVoice);
        db.Change(_media,new("a","de","",false));
        Assert.Equal("Stimme",At(0).Entries.Single().DubVoice);
        Assert.Throws<InvalidDataException>(()=>db.Change(_media,new("fremd","it","Name",false)));
        db.Change(_media,new("a","de","Neu",false));
        db.Save(_media, Doc with { People=[new("a","Other"),new("b","B")] },"admin");
        Assert.Null(At(0).Entries.Single().DubVoice);
    }

    [Fact]
    public void LegacyRequiresMatchingFileAndIgnoresBiometrics()
    {
        var bytes = Encoding.UTF8.GetBytes("""
            {"version":1,"duration":30,"media":{"size":2,"modifiedUtc":"1970-01-01T00:00:00Z"},
             "people":[{"id":0,"name":"A"}],"clusters":[{"personId":0,"confidence":0.93,
             "signature":"PrivateData","appearances":[{"start":1.5,"end":2}]}]}
            """);
        var doc = Importer.Parse(bytes,_media);
        Assert.Equal(1500,doc.Scenes.Single().StartMs);
        Assert.DoesNotContain("PrivateData",JsonSerializer.Serialize(doc));
        Assert.Throws<InvalidDataException>(() => Importer.Parse(bytes,_media with {Size=3}));
    }

    [Fact]
    public void RejectsWrongIdentityAndUnprovenRemoteVersion()
    {
        byte[] Bytes(Timeline d) => JsonSerializer.SerializeToUtf8Bytes(d);
        Assert.Throws<InvalidDataException>(()=>Importer.Parse(Bytes(Doc with {MediaId="movie:tmdb:9"}),_media));
        Assert.Throws<InvalidDataException>(()=>Importer.Parse(Bytes(Doc),_media,true));
        Assert.Throws<InvalidDataException>(()=>Importer.Parse(Bytes(Doc with {Scenes=[new(0,1,"other",1)]}),_media));
        Assert.Throws<InvalidDataException>(()=>Importer.Parse(Bytes(Doc with {People=[null!]}),_media));
        Assert.Throws<InvalidDataException>(()=>Importer.Parse(Bytes(Doc with {DurationMs=40000}),_media));
        Assert.Throws<InvalidDataException>(()=>Importer.Parse(new byte[Importer.Limit+1],_media));
        var input = Doc with {People = [new("a","A",ImageId:"foreign"),new("b","B")]};
        Assert.Null(Importer.Parse(Bytes(input),_media).People[0].ImageId);
    }

    [Fact]
    public void QueueResumesAndPrefersStreaming()
    {
        using (var db = new Store(_db))
        {
            db.Observe(_media,true,true);
            db.Observe(_media with {Id="B"},false,true);
            Assert.Equal("B",db.Next(["B"])!.Id);
            db.Plan(_media,Doc,"admin");
            db.Checkpoint(_media,5000,[new FrameMark(0,"0f0f0f0f0f0f0f0f")]);
        }
        using var db2 = new Store(_db);
        Assert.Equal(5000,db2.Next([])!.Cursor);
        Assert.Single(db2.PlanFor("A")!.Value.Marks);
    }
}
