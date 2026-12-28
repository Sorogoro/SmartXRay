using System.Security.Cryptography;
using System.Text;

namespace SmartXRay;

/// <summary>A credit after character metadata, manual corrections, and safety defaults are applied.</summary>
public sealed record ResolvedCredit(Credit Credit, string ActorId, string ActorName, string CharacterId,
    string CharacterName, string[] Aliases, bool Masked, string? TwinGroup, string Assignment, bool CharacterImage);

/// <summary>
/// Resolves additive character data without changing legacy role keys. Scene appearances keep
/// referring to <see cref="Credit.Key"/>; character and actor identifiers only describe them.
/// </summary>
public static class CastResolver
{
    public const int MaxAliases = 20;
    private const int MaxName = 180;

    public static CastEdit Normalize(CastEdit edit)
    {
        Importer.Check(edit != null && edit.Key != null && Importer.KeyPattern().IsMatch(edit.Key));
        var aliases = edit.Aliases?.Select(alias => alias?.Trim() ?? "").Where(alias => alias.Length > 0)
            .Distinct(StringComparer.Ordinal).ToArray();
        var normalized = edit with
        {
            ActorId = Id(edit.ActorId), CharacterId = Id(edit.CharacterId), TwinGroup = Id(edit.TwinGroup),
            ActorName = Name(edit.ActorName), CharacterName = Name(edit.CharacterName),
            Aliases = aliases, Assignment = string.IsNullOrWhiteSpace(edit.Assignment) ? null :
                edit.Assignment.Trim().ToLowerInvariant()
        };
        Importer.Check(normalized.ActorId == null || Importer.KeyPattern().IsMatch(normalized.ActorId));
        Importer.Check(normalized.CharacterId == null || Importer.KeyPattern().IsMatch(normalized.CharacterId));
        Importer.Check(normalized.TwinGroup == null || Importer.KeyPattern().IsMatch(normalized.TwinGroup));
        Importer.Check(normalized.ActorName == null || Importer.Text(normalized.ActorName, MaxName));
        Importer.Check(normalized.CharacterName == null || Importer.Text(normalized.CharacterName));
        Importer.Check(normalized.Aliases == null || normalized.Aliases is { Length: <= MaxAliases } &&
            normalized.Aliases.All(alias => Importer.Text(alias, MaxName)));
        Importer.Check(normalized.Assignment == null || CastAssignments.IsValid(normalized.Assignment));
        return normalized;
    }

    private static string? Id(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static string? Name(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static string DefaultActorId(string actorName)
    {
        var normalized = TmdbJson.NormalizeName(actorName);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized))).ToLowerInvariant();
        return "actor-" + hash[..16];
    }

    public static ResolvedCredit Resolve(Credit credit, Character? character, CastEdit? edit)
    {
        var actorName = edit?.ActorName ?? credit.Name;
        var characterId = edit?.CharacterId ?? credit.CharacterId ?? credit.Key;
        var characterName = edit?.CharacterName ?? character?.Name ?? credit.Role ?? actorName;
        var aliases = edit?.Aliases ??
            (character?.Aliases ?? []).Concat(credit.CharacterAliases ?? [])
            .Select(alias => alias?.Trim() ?? "").Where(alias => alias.Length > 0)
            .Distinct(StringComparer.Ordinal).ToArray();
        var masked = edit?.Masked ?? credit.Masked ?? character?.Masked ?? false;
        var twinGroup = edit?.TwinGroup ?? credit.TwinGroup ?? character?.TwinGroup;
        // A costume or mask is never proof of a performer. Without an explicit confirmation,
        // such a mapping stays visibly estimated. Non-masked legacy claims keep their old meaning.
        var assignment = edit?.Assignment ?? credit.Assignment ??
            (masked ? CastAssignments.Estimated : CastAssignments.Confirmed);
        var actorId = edit?.ActorId ?? credit.ActorId ?? DefaultActorId(actorName);
        var characterImage = edit?.CharacterImage ?? (credit.CharacterImage || character?.Image == true);
        return new(credit, actorId, actorName, characterId, characterName, aliases, masked, twinGroup,
            CastAssignments.Normalize(assignment), characterImage);
    }

    public static ResolvedCredit[] Build(Timeline? timeline, Credit[] fallback,
        IReadOnlyDictionary<string, CastEdit>? edits = null)
    {
        // Preserve the established credit selection: timeline entries win by key and by label,
        // then timeline people are restored under their own keys.
        var credits = (timeline?.People ?? []).Concat(fallback)
            .DistinctBy(c => c.Key).DistinctBy(c => (c.Name, c.Role)).ToDictionary(c => c.Key);
        foreach (var c in timeline?.People ?? []) credits[c.Key] = c;
        var characters = (timeline?.Characters ?? []).GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First());
        return credits.Values.Select(credit =>
        {
            var edit = edits?.GetValueOrDefault(credit.Key);
            var characterId = edit?.CharacterId ?? credit.CharacterId ?? credit.Key;
            return Resolve(credit, characters.GetValueOrDefault(characterId), edit);
        }).ToArray();
    }

    /// <summary>
    /// Keys whose performer identity is ambiguous at character level: one actor credited as
    /// several distinct characters. A face can support presence, but must not silently choose
    /// one of these roles. Twin characters played by different actors remain resolvable; the
    /// worker applies an increased margin between actors of one twin group.
    /// </summary>
    public static HashSet<string> AmbiguousRoleKeys(IEnumerable<ResolvedCredit> cast)
    {
        var rows = cast.ToArray();
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in rows.GroupBy(c => c.ActorId, StringComparer.Ordinal))
        {
            var characters = group.Select(c => c.CharacterId).Distinct(StringComparer.Ordinal).ToArray();
            if (characters.Length > 1) foreach (var row in group) result.Add(row.Credit.Key);
        }
        return result;
    }
}
