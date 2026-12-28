namespace SmartXRay;

/// <summary>Immutable view of a single version. Boundaries include entries below the display threshold.</summary>
public sealed class SceneView
{
    private readonly Dictionary<string, Credit> _credits;
    private readonly Dictionary<(string Key, string Language), Voice> _voices = [];
    private readonly long[] _edges;
    private readonly Appearance[][] _members;
    private readonly string _edition;
    private readonly bool _estimates;
    public int Weight { get; }
    public bool Contains(string key) => _credits.ContainsKey(key);

    public SceneView(Credit[] fallback, Timeline? timeline, IEnumerable<ChangeVoice> changes, bool estimates = false)
    {
        _estimates = estimates;
        _edition = timeline?.Edition ?? "";
        _credits = (timeline?.People ?? []).Concat(fallback)
            .DistinctBy(c => c.Key).DistinctBy(c => (c.Name, c.Role)).ToDictionary(c => c.Key);
        // Keep distinct imported character keys even when credits have identical labels.
        foreach (var c in timeline?.People ?? []) _credits[c.Key] = c;
        foreach (var c in _credits.Values)
            foreach (var v in c.Voices ?? [])
                _voices[(c.Key, v.Original ? "" : Languages.Normalize(v.Language))] = v;
        foreach (var v in changes)
            _voices[(v.Key, v.Original ? "" : v.Language)] = new(v.Language, v.Name, v.Original, "Manuell");

        var events = (timeline?.Scenes ?? []).SelectMany(a => new[] { (At:a.StartMs, Add:true, Value:a),
            (At:a.EndMs, Add:false, Value:a) }).OrderBy(e => e.At).ThenBy(e => e.Add);
        var active = new HashSet<Appearance>();
        var edges = new List<long>();
        var members = new List<Appearance[]>();
        int total = 0;
        foreach (var group in events.GroupBy(e => e.At))
        {
            foreach (var e in group)
                if (e.Add) active.Add(e.Value); else active.Remove(e.Value);
            total += active.Count;
            Importer.Check(active.Count <= 256 && total <= 500000);
            edges.Add(group.Key);
            members.Add(active.GroupBy(a => a.Key).Select(g => g.MaxBy(a => a.Confidence)!).ToArray());
        }
        _edges = edges.ToArray();
        _members = members.ToArray();
        Weight = 1024 + total * 96 + _edges.Length * 48 + _credits.Count * 1024 + _voices.Count * 512;
        Source = timeline?.Source ?? "Jellyfin";
    }

    private string Source { get; }

    public Result Lookup(Media m, long? ms, string? language, double minimum, double? faceThreshold = null)
    {
        // Cosine similarity is not a calibrated probability. Only use the face-specific cutoff.
        if (_estimates) minimum = faceThreshold ?? double.PositiveInfinity;
        var lang = Languages.Normalize(language);
        var index = ms.HasValue ? Array.BinarySearch(_edges, ms.Value) : -1;
        if (index < 0) index = ~index - 1;
        var scene = index >= 0 ? _members[index].Where(a => a.Confidence >= minimum).ToArray() : [];
        Entry Describe(Credit c, Appearance? a)
        {
            var original = _voices.GetValueOrDefault((c.Key, ""));
            var dub = lang == "" ? null : _voices.GetValueOrDefault((c.Key, lang));
            return new(c.Key, c.Name, c.Role, original?.Name, dub?.Name, c.ImageId,
                c.CharacterImage ? "local" : null, a?.Source ?? (a == null ? "Besetzung" : Source), a?.Confidence,
                original?.Source, dub?.Source);
        }
        return new(m.Id, scene.Length > 0, index >= 0 ? _edges[index] : 0,
            ms.HasValue && index + 1 < _edges.Length ? Math.Min(m.DurationMs, _edges[index + 1]) : m.DurationMs,
            lang, _edition, scene.Length > 0
                ? scene.Select(a => Describe(_credits[a.Key], a)).ToArray()
                : _credits.Values.Select(c => Describe(c, null)).ToArray());
    }
}
