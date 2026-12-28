using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SmartXRay;
using SmartXRay.Analysis;

public class CentralTests
{
    private static readonly Media Film = new("internal","localFingerprint",30000,["episode:imdb:tt100"],99,DateTime.UnixEpoch,"library",[]);
    private static readonly Timeline Doc = new("smart-xray/1","Edition",30000,"Studio",
        [new("character","Name")], [new(0,20000,"character",.98)],"episode:imdb:tt100",
        [new(0,"0123456789abcdef"),new(10000,"fff1112223334445"),new(20000,"0000ffff0000ffff")],"CC0-1.0");
    private static readonly string Token = new string('x',32);
    private sealed class Handler(Func<HttpRequestMessage,HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Count { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            Count++;
            return Task.FromResult(respond(req));
        }
    }

    [Fact]
    public async Task RemoteUsesOnlyWorkIdAndStillRequiresLocalMatching()
    {
        var requests = new Handler(req => {
            Assert.Equal(HttpMethod.Get,req.Method);
            Assert.Equal("https://example.invalid/x/v1/timelines/episode/imdb/tt100",req.RequestUri!.AbsoluteUri);
            Assert.Null(req.Content);
            Assert.Equal("Bearer "+Token,req.Headers.Authorization!.ToString());
            return new(HttpStatusCode.OK) { Content=JsonContent.Create(Doc) };
        });
        using var remote = new Central("https://example.invalid/x/",Token,requests);
        var response=await remote.GetAsync(Film,1,default);
        Assert.True(response.Data!.RequireSync);
        Assert.True((await remote.GetAsync(Film,1,default)).DelaySeconds > 0);
        Assert.Equal(1,requests.Count);
    }

    [Theory]
    [InlineData("http://example.invalid/")]
    [InlineData("https://user:pw@example.invalid/")]
    [InlineData("https://example.invalid/?accessToken=a")]
    [InlineData(null)]
    public async Task InvalidAddressDoesNotSend(string? address)
    {
        var requests = new Handler(_=>throw new Exception());
        using var remote = new Central(address,Token,requests);
        Assert.False(remote.Ready);
        Assert.Null((await remote.GetAsync(Film,6,default)).Data);
        Assert.Equal(0,requests.Count);
    }

    [Fact]
    public async Task BackoffRespectsRetryAfter()
    {
        var requests = new Handler(_ => new(HttpStatusCode.TooManyRequests)
            { Headers={ RetryAfter=new RetryConditionHeaderValue(TimeSpan.FromSeconds(120)) } });
        using var remote = new Central("https://example.invalid/", Token, requests);
        Assert.Equal(120,(await remote.GetAsync(Film,6,default)).DelaySeconds);
        Assert.InRange((await remote.GetAsync(Film,6,default)).DelaySeconds,118,120);
        Assert.Equal(1,requests.Count);
    }

    [Fact]
    public void RemoteNeedsLicenseAndVoiceEvidence()
    {
        Assert.Throws<InvalidDataException>(() => Importer.Parse(
            JsonSerializer.SerializeToUtf8Bytes(Doc with {License=null}),Film,true));
        var voice=Doc with { People=[new("character","Name",Voices:[new("de","Voice",false,"")])] };
        Assert.Throws<InvalidDataException>(()=>Importer.Parse(JsonSerializer.SerializeToUtf8Bytes(voice),Film));
        var data=JsonSerializer.Serialize(voice).Replace("\"Original\":false,",string.Empty);
        Assert.Throws<JsonException>(()=>Importer.Parse(System.Text.Encoding.UTF8.GetBytes(data),Film));
    }

    [Fact]
    public void StaleWorkerCannotOverwriteNewPlan()
    {
        var file=Path.Join(Path.GetTempPath(),Guid.NewGuid()+".db");
        try
        {
            using var db=new Store(file);
            db.Observe(Film,true,true);
            var j=db.Next([])!;
            db.Plan(Film,Doc,"remote",j);
            db.Plan(Film,Doc with {Edition="New"},"admin");
            db.End(j);
            db.Checkpoint(Film,30000,Doc.Anchors!,j);
            Assert.False(db.Save(Film,Doc,"remote",[],j));
            Assert.Equal("New",db.PlanFor(Film.Id)!.Value.Doc.Edition);
            Assert.Empty(db.PlanFor(Film.Id)!.Value.Marks);
            Assert.Equal(0, db.Next([])!.Cursor);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void SeriesAndMovieNamespacesAreSeparate()
    {
        var film=new MediaBrowser.Controller.Entities.Movies.Movie();
        var episode=new MediaBrowser.Controller.Entities.TV.Episode();
        film.ProviderIds["Tmdb"]="222";
        episode.ProviderIds["Tmdb"]="222";
        episode.ProviderIds["Imdb"]="tt77";
        episode.ProviderIds["Tvdb"]="bad/extra";
        Assert.Equal(["movie:tmdb:222"], Catalog.Identities(film));
        Assert.Equal(["episode:tmdb:222","episode:imdb:tt77"],Catalog.Identities(episode));
    }
}
