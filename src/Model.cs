using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using SmartXRay.Analysis;

namespace SmartXRay;

public sealed record Media(string Id, string Fingerprint, long DurationMs, string[] Identities,
    long Size, DateTime ModifiedUtc, string LibraryId, Credit[] Cast, string? TmdbKey = null);
public sealed record Voice(string Language, string Name, [property:JsonRequired] bool Original, string Source);
/// <summary>Canonical character data for a title or episode. Credited role keys remain the scene identifiers.</summary>
public sealed record Character(string Id, string Name, string[]? Aliases = null, bool Masked = false,
    string? TwinGroup = null, bool Image = false);
public sealed record Credit(string Key, string Name, string? Role = null, Voice[]? Voices = null,
    string? ImageId = null, bool CharacterImage = false, string? CharacterId = null, string? ActorId = null,
    string? Assignment = null, string[]? CharacterAliases = null, bool? Masked = null, string? TwinGroup = null);
public sealed record Appearance([property:JsonRequired] long StartMs, long EndMs, string Key,
    [property:JsonRequired] double Confidence, string? Source = null);
public sealed record Timeline(string Format, string Edition, long DurationMs, string Source, Credit[] People,
    Appearance[] Scenes, string? MediaId = null, FrameMark[]? Anchors = null, string? License = null,
    bool RequireSync = false, Character[]? Characters = null);
public sealed record ChangeVoice(string Key, string Language, string Name, [property:JsonRequired] bool Original);
/// <summary>Manual, additive correction of one credited role. Null fields clear the manual value.</summary>
public sealed record CastEdit(string Key, string? ActorId = null, string? ActorName = null,
    string? CharacterId = null, string? CharacterName = null, string[]? Aliases = null, bool? Masked = null,
    string? TwinGroup = null, string? Assignment = null, bool? CharacterImage = null);
public sealed record Entry(string Key, string Name, string? Role, string? OriginalVoice, string? DubVoice,
    string? ImageId, string? CharacterImageId, string Source, double? Confidence,
    string? OriginalSource, string? DubSource, string? CharacterId = null, string? CharacterName = null,
    string[]? CharacterAliases = null, bool Masked = false, string? TwinGroup = null, string? ActorId = null,
    string AssignmentCertainty = "confirmed", Voice[]? OriginalVoices = null, Voice[]? DubVoices = null);
public sealed record Result(string ItemId, bool InScene, long StartMs, long EndMs, string Language,
    string Edition, Entry[] Entries, bool Tmdb = false, bool Estimated = false);

public static class Languages
{
    private static readonly Dictionary<string,string> Aliases = Build();
    private static Dictionary<string,string> Build()
    {
        var map = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach (var culture in CultureInfo.GetCultures(CultureTypes.NeutralCultures))
        {
            var code = culture.TwoLetterISOLanguageName;
            map[code] = code;
            map[culture.ThreeLetterISOLanguageName] = code;
        }

        map["ger"] = "de";
        map["fre"] = "fr";
        map["chi"] = "zh";
        map["dut"] = "nl";
        map["cze"] = "cs";
        map["gre"] = "el";
        return map;
    }

    public static string Normalize(string? value)
    {
        var code = value?.Trim().Split('-', '_')[0] ?? "";
        return code.Length is 2 or 3 && code.All(char.IsAsciiLetter) &&
            code.ToLowerInvariant() is not ("und" or "mul" or "zxx" or "iv")
            ? Aliases.GetValueOrDefault(code, code.ToLowerInvariant()) : "";
    }
}

public static partial class Importer
{
    public const int Limit = 4 * 1024 * 1024;
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 20, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict
    };

    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,80}$", RegexOptions.CultureInvariant)]
    public static partial Regex KeyPattern();
    public static bool Text(string? value, int max = 180) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= max && !value.Any(char.IsControl);
    public static void Check([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool ok)
    {
        if (!ok) throw new InvalidDataException("Ungültiges Format oder unpassende Medienfassung.");
    }

    public static Timeline Parse(ReadOnlyMemory<byte> data, Media media, bool remote = false)
    {
        Check(data.Length is > 0 and <= Limit);
        using var root = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 20 });
        Check(root.RootElement.ValueKind == JsonValueKind.Object);
        var doc = !remote && root.RootElement.TryGetProperty("clusters", out _)
            ? ConvertLegacy(root.RootElement.Deserialize<Legacy>(Json)!, media)
            : root.RootElement.Deserialize<Timeline>(Json)!;
        Check(doc.Format == "smart-xray/1" && Text(doc.Source) && Text(doc.Edition) &&
            doc.DurationMs is > 0 and <= 172800000 && doc.People is { Length: > 0 and <= 1000 }
            && doc.Scenes is { Length: <= 50000 } && (doc.MediaId == null || media.Identities.Contains(doc.MediaId))
            && doc.Characters is not { Length: > 2000 });
        if (remote)
        {
            Check(Text(doc.License, 300) && doc.MediaId != null && doc.MediaId == media.Identities.FirstOrDefault());
            doc = doc with { RequireSync = true };
        }
        if (Math.Abs(doc.DurationMs - media.DurationMs) > 250)
            doc = doc with { RequireSync = true };
        Check(!doc.RequireSync || doc.Anchors is { Length: >= 3 });
        long last = -1;
        Check(doc.Anchors is not { Length: > 20000 });
        foreach (var mark in doc.Anchors ?? [])
        {
            Check(mark != null && mark.AtMs > last && mark.AtMs < doc.DurationMs &&
                mark.Hash is { Length: 16 } && mark.Hash.All(char.IsAsciiHexDigit));
            last = mark!.AtMs;
        }
        var characters = new HashSet<string>();
        foreach (var character in doc.Characters ?? [])
        {
            Check(character != null && KeyPattern().IsMatch(character.Id) &&
                Text(character.Name) && character.Aliases is not { Length: > 20 } &&
                (character.TwinGroup == null || KeyPattern().IsMatch(character.TwinGroup)));
            Check(character!.Aliases == null || character.Aliases.All(alias => Text(alias)));
            Check(characters.Add(character.Id));
        }
        var keys = new HashSet<string>();
        foreach (var c in doc.People)
        {
            Check(c != null && c.Key != null && KeyPattern().IsMatch(c.Key) && !c.Key.StartsWith("jf-",StringComparison.Ordinal) && keys.Add(c.Key)
                && Text(c.Name) && (string.IsNullOrEmpty(c.Role) || Text(c.Role, 300)) && c.Voices is not { Length: > 80 }
                && (c.CharacterId == null || KeyPattern().IsMatch(c.CharacterId))
                && (c.ActorId == null || KeyPattern().IsMatch(c.ActorId))
                && (c.TwinGroup == null || KeyPattern().IsMatch(c.TwinGroup))
                && (c.Assignment == null || CastAssignments.IsValid(c.Assignment))
                && c.CharacterAliases is not { Length: > 20 });
            Check(c!.CharacterAliases == null || c.CharacterAliases.All(alias => Text(alias)));
            // Multiple original speakers and several dub speakers for one language are valid.
            // Only exact duplicate claims are rejected; the source stays an explicit part of each claim.
            var claims = new HashSet<(bool Original, string Language, string Name, string Source)>();
            foreach (var v in c!.Voices ?? [])
            {
                Check(v != null && Text(v.Language, 35) && Languages.Normalize(v.Language) != "" && Text(v.Name)
                    && Text(v.Source) && claims.Add((v.Original, Languages.Normalize(v.Language), v.Name, v.Source)));
            }
        }
        foreach (var s in doc.Scenes)
            Check(s != null && s.StartMs >= 0 && s.EndMs <= doc.DurationMs && s.StartMs < s.EndMs
                && keys.Contains(s.Key) && s.Confidence is >= 0 and <= 1 && (s.Source == null || Text(s.Source)));

        // Never allow imported IDs to point the client at an unrelated Jellyfin item.
        var portraits = media.Cast.DistinctBy(x => x.Name).ToDictionary(x => x.Name, x => x.ImageId);
        return doc with {
            People = doc.People.Select(c => c with {
                ImageId = portraits.GetValueOrDefault(c.Name), CharacterImage = !remote && c.CharacterImage,
                CharacterId = string.IsNullOrEmpty(c.CharacterId) ? null : c.CharacterId,
                ActorId = string.IsNullOrEmpty(c.ActorId) ? null : c.ActorId,
                TwinGroup = string.IsNullOrEmpty(c.TwinGroup) ? null : c.TwinGroup,
                Assignment = string.IsNullOrEmpty(c.Assignment) ? null : CastAssignments.Normalize(c.Assignment)
            }).ToArray(),
            Scenes = doc.Scenes.Distinct().OrderBy(x => x.StartMs).ToArray()
        };
    }

    private sealed record Stamp(long Size, DateTime ModifiedUtc);
    private sealed record Person(int Id, string Name, string? Role);
    private sealed record Range(double Start, double End);
    private sealed record Cluster(int? PersonId, double Confidence, Range[] Appearances);
    private sealed record Legacy(int Version, bool Preview, double Duration, Stamp Media, Person[] People, Cluster[] Clusters);

    private static Timeline ConvertLegacy(Legacy d, Media m)
    {
        Check(d.Version == 1 && d.Media is not null && d.Media.Size == m.Size &&
            d.Media.ModifiedUtc.Kind == DateTimeKind.Utc && d.Media.ModifiedUtc == m.ModifiedUtc &&
            d.Duration is > 0 and <= 172800 && Math.Abs(d.Duration * 1000 - m.DurationMs) <= 250 &&
            d.People is { Length: <= 1000 } && d.Clusters != null);
        var people = d.People.Select(p => {
            Check(p is { Id: >= 0 });
            return new Credit($"x{p.Id}", p.Name, p.Role);
        }).ToArray();
        var events = new List<Appearance>();
        foreach (var c in d.Clusters)
        {
            Check(c != null && c.Appearances != null);
            if (c!.PersonId == null) continue;
            foreach (var r in c.Appearances)
            {
                Check(r != null && r.Start >= 0 && r.End <= d.Duration + .001);
                events.Add(new((long)Math.Round(r!.Start * 1000), (long)Math.Round(r.End * 1000),
                    $"x{c.PersonId}", c.Confidence));
            }
        }
        return new("smart-xray/1", "Jellyfin " + m.Id, (long)Math.Round(d.Duration * 1000),
            d.Preview ? "X-Ray v1 (Vorschau)" : "X-Ray v1", people, events.ToArray());
    }
}

public static class CastAssignments
{
    public const string Confirmed = "confirmed";
    public const string Estimated = "estimated";
    public static bool IsValid(string? value) => value?.Trim().ToLowerInvariant() is Confirmed or Estimated;
    public static string Normalize(string? value) =>
        value?.Trim().ToLowerInvariant() == Estimated ? Estimated : Confirmed;
}
