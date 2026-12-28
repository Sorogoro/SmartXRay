using SmartXRay.Faces;

namespace SmartXRay.Tests;

/// <summary>
/// Pure transport validation. No worker process, model file or reference image is needed;
/// the Python suite covers the scoring protocol itself.
/// </summary>
public class FaceEngineTests
{
    private static Portrait[] Portraits(int images,int actors) =>
        Enumerable.Range(0,images).Select(i=>new Portrait($"actor{i%actors}",$"/refs/{i}.jpg")).ToArray();

    private static FaceFrame[] Frames(int count) =>
        Enumerable.Range(0,count).Select(i=>new FaceFrame(i*1000L)).ToArray();

    private static FaceMatch[] Matches(params (string Key,double Score)[] values) =>
        values.Select(v=>new FaceMatch(v.Key,v.Score)).ToArray();

    private static FaceReply Reply(int referenceCount,params Observation[] frames) =>
        new(true,referenceCount,frames);

    private static Observation Observed(long atMs,params (string Key,double Score)[] matches) =>
        new(atMs,true,Matches(matches));

    [Fact]
    public void ProtocolConstantsMatchDocumentedLimits()
    {
        Assert.Equal(64,FaceEngine.MaxPortraits);
        Assert.Equal(64,FaceEngine.MaxActors);
        Assert.Equal(16,FaceEngine.MaxFrames);
        Assert.Equal(8,FaceEngine.MaxMatches);
    }

    [Fact]
    public void RequestAccepts64ReferencesAcross64ActorsWithDuplicateKeys()
    {
        var portraits=Portraits(64,32);
        Assert.Equal(64,portraits.Length);
        Assert.Equal(32,portraits.Select(p=>p.Key).Distinct().Count());
        // Round robin: two images per actor, duplicate keys are not adjacent.
        Assert.Equal(portraits[0].Key,portraits[32].Key);
        Assert.NotEqual(portraits[0].Key,portraits[1].Key);
        var frames=Frames(16);
        FaceEngine.ValidateRequest(portraits,frames,.55,2,512);
        // Boundary values for threshold, threads and memory remain valid.
        FaceEngine.ValidateRequest(portraits,frames,.5,1,256);
        FaceEngine.ValidateRequest(portraits,frames,.85,8,2048);
        // 64 distinct actors with one image each, and 64 images spread over 33 actors.
        FaceEngine.ValidateRequest(Portraits(64,64),frames,.55,2,512);
        FaceEngine.ValidateRequest(Portraits(64,33),frames,.55,2,512);
        // One actor may own all 64 images, and 32 actors may have only one image each.
        FaceEngine.ValidateRequest(Portraits(64,1),[],.55,1,512);
        FaceEngine.ValidateRequest(Portraits(32,32),[],.55,1,512);
        FaceEngine.ValidateRequest(Portraits(1,1),Frames(16),.55,1,512);
    }

    [Fact]
    public void RequestRejectsMoreThan64ImagesOr64Actors()
    {
        var frames=Array.Empty<FaceFrame>();
        // 65 images for exactly 64 actors: image limit (the actor count itself is allowed).
        var tooManyImages=Portraits(65,64);
        Assert.Equal(64,tooManyImages.Select(p=>p.Key).Distinct().Count());
        Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateRequest(tooManyImages,frames,.55,1,512));
        // 65 distinct actor keys need at least 65 images and violate the actor limit.
        var tooManyKeys=Portraits(65,65);
        Assert.Equal(65,tooManyKeys.Select(p=>p.Key).Distinct().Count());
        Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateRequest(tooManyKeys,frames,.55,1,512));
        // Exactly 64 images for exactly 64 actors stays valid.
        FaceEngine.ValidateRequest(Portraits(64,64),frames,.55,1,512);
    }

    [Fact]
    public void RequestRejectsInvalidKeysFramesAndBounds()
    {
        var frames=Array.Empty<FaceFrame>();
        foreach (var key in new[]{"","bad key","a.b","a/b","ä","a\n","a\tb",new string('x',81)})
        {
            var portraits=new[]{new Portrait("ok","/refs/ok.jpg"),new Portrait(key,"/refs/bad.jpg")};
            Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateRequest(portraits,frames,.55,1,512));
        }
        var boundary=new[]{new Portrait("a","/1.jpg"),new Portrait("A-z_09","/2.jpg"),
            new Portrait(new string('x',80),"/3.jpg")};
        FaceEngine.ValidateRequest(boundary,frames,.55,1,512);
        Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateRequest([],frames,.55,1,512));
        Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateRequest(Portraits(1,1),Frames(17),.55,1,512));
        Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateRequest([null!],frames,.55,1,512));
        Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateRequest(
            [new Portrait(null!,"/1.jpg")],frames,.55,1,512));
        foreach (var threshold in new[]{.49,.86,double.NaN})
            Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateRequest(Portraits(1,1),frames,threshold,1,512));
        foreach (var threads in new[]{0,9})
            Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateRequest(Portraits(1,1),frames,.55,threads,512));
        foreach (var mb in new[]{255,2049})
            Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateRequest(Portraits(1,1),frames,.55,1,mb));
        // The validators are pure: paths refer to no existing files and are never opened.
        FaceEngine.ValidateRequest(Portraits(2,2),Frames(1),.55,1,512);
    }

    [Fact]
    public void ReplyAccepts64EmbeddedReferencesAndEightExistingActorKeys()
    {
        var portraits=Portraits(64,64);
        var frames=Frames(2);
        var full=Reply(64,
            Observed(0,("actor0",.55),("actor1",.6),("actor2",.7),("actor3",.8),
                ("actor4",.9),("actor5",1.0),("actor6",.56),("actor7",.57)),
            Observed(1000));
        Assert.Same(full,FaceEngine.ValidateReply(full,portraits,frames,.55));
        FaceEngine.ValidateReply(Reply(0,Observed(0),Observed(1000)),portraits,frames,.55);
    }

    [Fact]
    public void ReplyReferenceCountIsBoundedByPortraitCount()
    {
        var portraits=Portraits(64,64);
        var frames=Frames(1);
        FaceEngine.ValidateReply(Reply(64,Observed(0)),portraits,frames,.55);
        FaceEngine.ValidateReply(Reply(0,Observed(0)),portraits,frames,.55);
        foreach (var count in new[]{-1,65})
            Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateReply(Reply(count,Observed(0)),portraits,frames,.55));
        // Duplicate keys are separate embedded reference images and count individually.
        var duplicate=Portraits(2,1);
        Assert.Equal(duplicate[0].Key,duplicate[1].Key);
        FaceEngine.ValidateReply(Reply(2,Observed(0)),duplicate,frames,.55);
        Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateReply(Reply(3,Observed(0)),duplicate,frames,.55));
    }

    [Fact]
    public void ReplyRejectsUnknownKeysTooManyMatchesAndInvalidScores()
    {
        var portraits=Portraits(64,64);
        var frames=Frames(1);
        // Only keys that really occur in the request are accepted, case-sensitively.
        foreach (var key in new[]{"actor64","unknown","","ACTOR0"})
            Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateReply(
                Reply(64,Observed(0,(key,.9))),portraits,frames,.55));
        var nine=Enumerable.Range(0,9).Select(i=>(Key:$"actor{i}",Score:.9)).ToArray();
        Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateReply(
            Reply(64,Observed(0,nine)),portraits,frames,.55));
        var eight=Enumerable.Range(0,8).Select(i=>(Key:$"actor{i}",Score:.9)).ToArray();
        FaceEngine.ValidateReply(Reply(64,Observed(0,eight)),portraits,frames,.55);
        // Scores must be finite and lie between the request threshold and 1 (inclusive).
        foreach (var score in new[]{.5499,1.0001,double.NaN,double.PositiveInfinity,double.NegativeInfinity})
            Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateReply(
                Reply(64,Observed(0,("actor0",score))),portraits,frames,.55));
        FaceEngine.ValidateReply(Reply(64,Observed(0,("actor0",.55),("actor1",1.0))),portraits,frames,.55);
    }

    [Fact]
    public void ReplyMustMatchFrameCountOrderAndTimestamps()
    {
        var portraits=Portraits(4,2);
        var frames=Frames(2);
        Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateReply(null,portraits,frames,.55));
        Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateReply(
            new FaceReply(false,4,[Observed(0),Observed(1000)]),portraits,frames,.55));
        Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateReply(
            new FaceReply(true,4,null!),portraits,frames,.55));
        Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateReply(
            Reply(4,Observed(0)),portraits,frames,.55));
        Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateReply(
            Reply(4,Observed(0),Observed(2000)),portraits,frames,.55));
        // The order of the observations must equal the request order.
        Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateReply(
            Reply(4,Observed(1000),Observed(0)),portraits,frames,.55));
        Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateReply(
            Reply(4,null!,Observed(1000)),portraits,frames,.55));
        Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateReply(
            Reply(4,new Observation(0,true,null!),Observed(1000)),portraits,frames,.55));
        Assert.Throws<InvalidDataException>(()=>FaceEngine.ValidateReply(
            Reply(4,new Observation(0,true,[null!]),Observed(1000)),portraits,frames,.55));
    }
}
