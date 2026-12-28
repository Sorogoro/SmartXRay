using SmartXRay.Faces;

namespace SmartXRay.Tests;

/// <summary>
/// Real-model proof with local, operator-provided test fixtures. Skipped unless
/// SXR_FACE_PROOF_HOME points to a worker home (venv, models) with david1.jpg,
/// david2.jpg and 100040721_1.jpg, and SXR_FACE_PROOF_SCRIPT to worker.py.
/// </summary>
public sealed class RealFaceProofTests
{
    private const string Source = "Lokaler Gesichtsabgleich · Trickplay";

    private sealed class FaceProofFactAttribute : FactAttribute
    {
        public FaceProofFactAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SXR_FACE_PROOF_HOME")) ||
                string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SXR_FACE_PROOF_SCRIPT")))
                Skip = "Set SXR_FACE_PROOF_HOME and SXR_FACE_PROOF_SCRIPT for the real-model proof.";
        }
    }

    private static FaceFrame Frame(string path, long atMs, bool inline) => inline
        ? new FaceFrame(atMs, Jpeg: Convert.ToBase64String(File.ReadAllBytes(path)))
        : new FaceFrame(atMs, Path: path, Columns: 1, Rows: 1, Index: 0);

    [FaceProofFact]
    public async Task RealWorker_ConfirmsTwoViewsOfOnePerson_AndRejectsAbsentOrContradictoryIdentity()
    {
        var home = Environment.GetEnvironmentVariable("SXR_FACE_PROOF_HOME")!;
        var script = Environment.GetEnvironmentVariable("SXR_FACE_PROOF_SCRIPT")!;
        var first = Path.Combine(home, "david1.jpg");
        var second = Path.Combine(home, "david2.jpg");
        var other = Path.Combine(home, "100040721_1.jpg");
        foreach (var path in new[] { first, second, other }) Assert.True(File.Exists(path), path);

        using var engine = new FaceEngine(home, script);
        Assert.True(engine.Ready);
        var anna = new Portrait("jf-anna-role", first);
        var ben = new Portrait("jf-ben-role", other);

        // Two different views of the same test person plus an unrelated reference:
        // one actor must win clearly, and two sufficiently separated observations
        // must survive the unchanged evidence rules.
        var positiveFrames = new[]
        {
            Frame(second, 5_000, inline: true),
            Frame(second, 6_000, inline: false),
            Frame(other, 12_000, inline: false),
            Frame(other, 13_000, inline: true)
        };
        var positive = await engine.AnalyzeAsync([anna, ben], positiveFrames, .55, 1, 512, CancellationToken.None);
        Assert.Equal(2, positive.ReferenceCount);
        Assert.All(positive.Frames.Take(2), f => Assert.Contains(f.Matches, m => m.Key == "jf-anna-role"));
        // The unrelated reference is a different test person: those frames must name Ben,
        // never Anna.
        Assert.All(positive.Frames.Skip(2), f => Assert.Contains(f.Matches, m => m.Key == "jf-ben-role"));
        Assert.All(positive.Frames.Skip(2), f => Assert.DoesNotContain(f.Matches, m => m.Key == "jf-anna-role"));
        var confirmed = FaceRecognition.Evidence(positive.Frames, 0, 60_000, Source, .55);
        Assert.Contains(confirmed, a => a.Key == "jf-anna-role" && a.Confidence > .55);
        Assert.Contains(confirmed, a => a.Key == "jf-ben-role" && a.Confidence > .55);

        // No permitted reference for the observed person: the worker must not name anyone.
        var unknown = await engine.AnalyzeAsync([anna], [Frame(other, 12_000, false), Frame(other, 13_000, true)],
            .55, 1, 512, CancellationToken.None);
        Assert.All(unknown.Frames, f => Assert.Empty(f.Matches));
        Assert.Empty(FaceRecognition.Evidence(unknown.Frames, 0, 60_000, Source, .55));

        // The same portrait assigned to two different actors is contradictory identity
        // evidence. The actor margin must reject it rather than picking one at random.
        var contradictory = await engine.AnalyzeAsync([anna, new Portrait("jf-ben-role", first)],
            [Frame(second, 5_000, false), Frame(second, 6_000, true)], .55, 1, 512, CancellationToken.None);
        Assert.All(contradictory.Frames, f => Assert.Empty(f.Matches));
        Assert.Empty(FaceRecognition.Evidence(contradictory.Frames, 0, 60_000, Source, .55));
    }
}
