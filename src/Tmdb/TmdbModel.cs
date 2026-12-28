using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SmartXRay;

/// <summary>One display-only TMDB cast entry as allowed to leave the server.</summary>
public sealed record TmdbCredit(int PersonId, string Name, string? Role, string? Profile, int Order);

/// <summary>On-disk cache representation. Only the minimal display fields are stored.</summary>
public sealed record TmdbDoc(int V, TmdbCredit[] People);

public sealed record TmdbRow(string State, string? Doc, long Fetched, long NextAttempt, int Attempts);

public sealed record TmdbImage(byte[] Bytes, string ContentType);

public static class TmdbJson
{
    public const int Version = 1;
    public const int MaxPeople = 100;
    public const int MaxDocLength = 256 * 1024;

    private static readonly Regex ProfilePattern = new(@"^/[A-Za-z0-9_-]{1,80}\.(?:jpg|jpeg|png|webp)$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static string Encode(TmdbCredit[] people) =>
        JsonSerializer.Serialize(new TmdbDoc(Version, people), Importer.Json);

    public static TmdbCredit[]? Decode(string? doc)
    {
        if (string.IsNullOrEmpty(doc) || doc.Length > MaxDocLength) return null;
        try
        {
            var parsed = JsonSerializer.Deserialize<TmdbDoc>(doc, Importer.Json);
            if (parsed is not { V: Version, People: not null } || parsed.People.Length > MaxPeople) return null;
            var people = new List<TmdbCredit>(parsed.People.Length);
            var seen = new HashSet<int>();
            foreach (var p in parsed.People)
            {
                if (p is null || p.PersonId <= 0 || !seen.Add(p.PersonId)) continue;
                var name = p.Name?.Trim() ?? "";
                if (!Importer.Text(name)) continue;
                var role = string.IsNullOrWhiteSpace(p.Role) ? null : p.Role.Trim();
                if (role != null && !Importer.Text(role, 300)) continue;
                if (p.Order is < 0 or > 100000) continue;
                people.Add(new(p.PersonId, name, role, Profile(p.Profile) ? p.Profile : null, p.Order));
                if (people.Count == MaxPeople) break;
            }
            return people.Count == 0 ? null : people.ToArray();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static bool Profile(string? path) => path != null && ProfilePattern.IsMatch(path);

    /// <summary>Case-folded, Unicode-normalised name used only for display-side duplicate detection.</summary>
    public static string NormalizeName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        string text;
        try { text = value.Normalize(NormalizationForm.FormKC).Trim(); }
        catch (ArgumentException) { text = value.Trim(); }
        var buffer = new StringBuilder(text.Length);
        var space = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c)) { space = buffer.Length > 0; continue; }
            if (space) { buffer.Append(' '); space = false; }
            buffer.Append(char.ToLowerInvariant(c));
        }
        return buffer.ToString();
    }

    public static string RoleHash(string? role) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(role ?? "")))[..12];

    public static string ExtraKey(int personId, string? role) =>
        $"tm-{personId.ToString(CultureInfo.InvariantCulture)}-{RoleHash(role)}";

    public static string? ImageContentType(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return "image/jpeg";
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47 &&
            bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A) return "image/png";
        if (bytes.Length >= 12 && bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F' &&
            bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P') return "image/webp";
        return null;
    }

    public static string ImageDoc(string contentType) => JsonSerializer.Serialize(new { contentType }, Importer.Json);
}
