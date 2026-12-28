using System.Globalization;
using System.Numerics;

namespace SmartXRay.Analysis;

/// <summary>Whole-picture 64-bit horizontal difference hash and media position.</summary>
public sealed record FrameMark(long AtMs, string Hash);

/// <summary>A bounded, monotonically increasing mapping from reference time to local time.</summary>
public sealed record SpanMap(long FromMs, long ToMs, long LocalFromMs, long LocalToMs, double Confidence)
{
    public long Map(long sourceMs)
    {
        if (sourceMs < FromMs || sourceMs > ToMs || FromMs >= ToMs || LocalFromMs >= LocalToMs)
            throw new ArgumentOutOfRangeException(nameof(sourceMs));
        return LocalFromMs + (long)Math.Round((sourceMs - FromMs) * (double)(LocalToMs - LocalFromMs) / (ToMs - FromMs));
    }
}

public static class Alignment
{
    private const int MaxDistance = 4;
    private const int Margin = 3;
    private const int ToleranceMs = 250;
    private readonly record struct Anchor(long Time, ulong Hash);
    private readonly record struct Pair(long Source, long Local, int Distance);

    // Keep only mutual, unambiguous matches. In particular, seeing the same shot
    // twice must not select the first occurrence just because it comes first.
    private struct Nearest
    {
        public int Index;
        public int Best;
        private int _second;
        public Nearest() => (Index, Best, _second) = (-1, 65, 65);
        public readonly bool Unique => Best <= MaxDistance && _second >= Best + Margin;

        public void Add(int index, int distance)
        {
            if (distance < Best)
                (Index, Best, _second) = (index, distance, Best);
            else if (distance < _second)
                _second = distance;
        }
    }

    public static SpanMap[] Match(IReadOnlyList<FrameMark> reference, IReadOnlyList<FrameMark> local,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (reference.Count is < 3 or > 20_000 || local.Count is < 3 or > 20_000)
            return [];

        var a = Anchors(reference);
        var b = Anchors(local);
        var forward = Enumerable.Repeat(new Nearest(), a.Length).ToArray();
        var reverse = Enumerable.Repeat(new Nearest(), b.Length).ToArray();

        // One pass over both directions, no distance matrix. For a typical movie
        // with 720 marks per timeline this is about half a million popcounts.
        for (int i = 0; i < a.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int j = 0; j < b.Length; j++)
            {
                var distance = BitOperations.PopCount(a[i].Hash ^ b[j].Hash);
                if (distance >= MaxDistance + Margin)
                    continue;
                forward[i].Add(j, distance);
                reverse[j].Add(i, distance);
            }
        }

        var pairs = new List<Pair>();
        for (int i = 0; i < a.Length; i++)
        {
            int j = forward[i].Index;
            if (forward[i].Unique && reverse[j].Unique && reverse[j].Index == i)
                pairs.Add(new Pair(a[i].Time, b[j].Time, forward[i].Best));
        }

        var spans = new List<SpanMap>();
        for (int first = 0; first + 2 < pairs.Count;)
        {
            var start = pairs[first];
            double minSlope = .95, maxSlope = 1.05;
            int last = first;
            int worst = start.Distance;
            for (int i = first + 1; i < pairs.Count; i++)
            {
                var current = pairs[i];
                var gap = current.Source - pairs[i - 1].Source;
                var step = current.Local - pairs[i - 1].Local;
                var delta = current.Source - start.Source;
                var slope = (current.Local - start.Local) / (double)delta;
                if (gap > 30_000 || step <= 0 || Math.Abs(gap - step) > gap * .05 + ToleranceMs ||
                    slope < minSlope || slope > maxSlope)
                    break;

                // A later endpoint may only change the fitted slope as long as
                // every previous anchor still lands within 250 ms.
                minSlope = Math.Max(minSlope, slope - (double)ToleranceMs / delta);
                maxSlope = Math.Min(maxSlope, slope + (double)ToleranceMs / delta);
                worst = Math.Max(worst, current.Distance);
                last = i;
            }
            if (last >= first + 2 && pairs[last].Source - start.Source >= 8_000)
            {
                var end = pairs[last];
                if (spans.Count == 0 || spans[^1].LocalToMs <= start.Local)
                    spans.Add(new SpanMap(start.Source, end.Source, start.Local, end.Local, .98 - worst * .03));
            }
            first = Math.Max(first + 1, last);
        }
        return spans.ToArray();
    }

    private static Anchor[] Anchors(IEnumerable<FrameMark> marks)
    {
        var unique = new Dictionary<long, ulong>();
        foreach (var mark in marks)
        {
            if (mark is not { AtMs: >= 0 and <= 2_678_400_000, Hash.Length: 16 } ||
                !ulong.TryParse(mark.Hash, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value) ||
                BitOperations.PopCount(value) is < 8 or > 56)
                continue;
            if (unique.TryGetValue(mark.AtMs, out var previous) && previous != value)
                value = 0; // Two different marks at one timestamp are unusable.
            unique[mark.AtMs] = value;
        }
        return unique.Where(x => x.Value != 0).OrderBy(x => x.Key).Select(x => new Anchor(x.Key, x.Value)).ToArray();
    }
}
