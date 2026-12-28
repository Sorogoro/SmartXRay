namespace SmartXRay;

/// <summary>Immutable view of a single version. Boundaries include entries below the display threshold.</summary>
public sealed class SceneView
{
    private readonly Dictionary<string, ResolvedCredit> _credits;
    private readonly Dictionary<string, TmdbCredit> _tmdb = [];
    private readonly Dictionary<(string Key, string Language), Voice[]> _voices = [];
    private readonly long[] _edges;
    private readonly Appearance[][] _members;
    private readonly string _edition;
    private readonly bool _estimates;
    public int Weight { get; }
    public bool Contains(string key) => _credits.ContainsKey(key);
    public TmdbCredit? TmdbExtra(string key) => _tmdb.GetValueOrDefault(key);

    public SceneView(Credit[] fallback, Timeline? timeline, IEnumerable<ChangeVoice> changes, bool estimates = false,
        TmdbCredit[]? tmdb = null, string[]? tmdbEstimateExtras = null,
        IReadOnlyDictionary<string, CastEdit>? edits = null)
    {
        _estimates = estimates;
        _edition = timeline?.Edition ?? "";
        _credits = CastResolver.Build(timeline, fallback, edits).ToDictionary(c => c.Credit.Key);
        if (tmdb is { Length: > 0 })
        {
            // Face estimates may use a TMDB-only extra key. Only keys explicitly marked by
            // FaceEstimates are eligible here; imported timeline keys can never be re-labelled.
            var estimateExtras = (tmdbEstimateExtras ?? []).ToHashSet(StringComparer.Ordinal);
            foreach (var person in tmdb)
            {
                var role = string.IsNullOrWhiteSpace(person.Role) ? null : person.Role.Trim();
                var key = TmdbJson.ExtraKey(person.PersonId, role);
                if (!estimateExtras.Contains(key)) continue;
                if (_credits.ContainsKey(key)) _tmdb[key] = person;
            }
            // Display-only fallback: local Jellyfin cast and already-present timeline people win.
            var present = fallback.Concat(timeline?.People ?? [])
                .Select(c => TmdbJson.NormalizeName(c.Name)).Where(n => n.Length > 0).ToHashSet(StringComparer.Ordinal);
            var pairs = _credits.Values.Select(c => (TmdbJson.NormalizeName(c.ActorName), c.CharacterName))
                .ToHashSet();
            var people = new HashSet<int>();
            var added = 0;
            foreach (var person in tmdb)
            {
                if (added >= TmdbJson.MaxPeople) break;
                var name = person.Name?.Trim() ?? "";
                if (!Importer.Text(name)) continue;
                var role = string.IsNullOrWhiteSpace(person.Role) ? null : person.Role.Trim();
                if (role != null && !Importer.Text(role, 300)) continue;
                var normalized = TmdbJson.NormalizeName(name);
                if (normalized.Length == 0 || present.Contains(normalized) || !people.Add(person.PersonId)) continue;
                var key = TmdbJson.ExtraKey(person.PersonId, role);
                if (estimateExtras.Contains(key)) continue;
                if (!Importer.KeyPattern().IsMatch(key) || _credits.ContainsKey(key) || !pairs.Add((normalized, role ?? name))) continue;
                var credit = new Credit(key, name, role, ImageId: null);
                _credits[key] = CastResolver.Resolve(credit, null, null);
                _tmdb[key] = person;
                added++;
            }
        }
        // Voices are explicit claims on a credited role. Multiple original speakers and multiple
        // speakers per dub language are preserved; the audio track only selects the dub slot.
        foreach (var credit in _credits.Values)
            foreach (var voice in credit.Credit.Voices ?? [])
                Add(credit.Credit.Key, voice.Original ? "" : Languages.Normalize(voice.Language), voice);
        foreach (var change in changes)
            _voices[(change.Key, change.Original ? "" : change.Language)] =
                [new(change.Language, change.Name, change.Original, "Manuell")];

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
        Weight = 1024 + total * 96 + _edges.Length * 48 + _credits.Count * 1024 +
            _voices.Sum(v => Math.Max(1, v.Value.Length)) * 512 +
            _credits.Values.Sum(c => c.Aliases.Length) * 128;
        Source = timeline?.Source ?? "Jellyfin";
    }

    private void Add(string key, string language, Voice voice)
    {
        if (_voices.TryGetValue((key, language), out var known))
            _voices[(key, language)] = [.. known, voice];
        else _voices[(key, language)] = [voice];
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
        Entry Describe(ResolvedCredit credit, Appearance? a)
        {
            var key = credit.Credit.Key;
            var original = _voices.GetValueOrDefault((key, "")) ?? [];
            var dub = lang == "" ? [] : _voices.GetValueOrDefault((key, lang)) ?? [];
            var firstOriginal = original.FirstOrDefault();
            var firstDub = dub.FirstOrDefault();
            return new(key, credit.ActorName, credit.CharacterName, firstOriginal?.Name, firstDub?.Name,
                credit.Credit.ImageId,
                credit.CharacterImage ? "local" : _tmdb.ContainsKey(key) ? "tmdb" : null,
                a?.Source ?? (a == null ? "Besetzung" : Source), a?.Confidence,
                firstOriginal?.Source, firstDub?.Source, credit.CharacterId, credit.CharacterName, credit.Aliases,
                credit.Masked, credit.TwinGroup, credit.ActorId, credit.Assignment, original, dub);
        }
        var entries = scene.Length > 0
            ? scene.Select(a => Describe(_credits[a.Key], a)).ToArray()
            : _credits.Values.Select(c => Describe(c, null)).ToArray();
        return new(m.Id, scene.Length > 0, index >= 0 ? _edges[index] : 0,
            ms.HasValue && index + 1 < _edges.Length ? Math.Min(m.DurationMs, _edges[index + 1]) : m.DurationMs,
            lang, _edition, entries, entries.Any(e => e.CharacterImageId == "tmdb"), _estimates && scene.Length > 0);
    }
}
