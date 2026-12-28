using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using SmartXRay.Faces;

namespace SmartXRay;

/// <summary>One validated face reference image fetched from TMDB's fixed image host.</summary>
public sealed record TmdbFaceImage(byte[] Bytes, string ContentType);

/// <summary>
/// Explicit, gated face-reference image fetch. This is deliberately separate from the
/// display-only TMDB cache: it never requests credits, never reads or writes
/// tmdb/portraits and never stores reference images in tmdb_cache. Only the existing
/// authentication back-off row is shared so an invalid key does not keep hitting TMDB.
/// </summary>
public sealed partial class Tmdb
{
    private const int FaceImagesPerPerson = 6;
    private const int MaxFaceImagesJsonBytes = 256 * 1024;
    private const string FaceImageBase = "https://image.tmdb.org/t/p/h632/";
    private const string FaceImageHost = "image.tmdb.org";
    private static readonly TimeSpan FaceFetchBudget = TimeSpan.FromSeconds(30);

    private sealed record PersonImagesDto(
        [property: JsonPropertyName("profiles")] PersonImageDto[]? Profiles);

    private sealed record PersonImageDto(
        [property: JsonPropertyName("file_path")] string? FilePath);

    /// <summary>
    /// Fetches at most six validated primary/profile images for one person from
    /// /person/{id}/images. No request is sent without the environment attestation and a
    /// usable key; the caller (FaceReferences) additionally enforces the setting and the
    /// eight-reference/per-actor limits. All failures are contained.
    /// </summary>
    public async Task<TmdbFaceImage[]> FetchFaceImagesAsync(int personId, CancellationToken ct)
    {
        var images = new List<TmdbFaceImage>(FaceImagesPerPerson);
        if (personId <= 0 || !FaceReferenceSources.TmdbPermitted(_env)) return [];
        var key = ResolveKey();
        if (key == null) return [];
        TrackKey(key);
        if (AuthInvalid(key)) return [];
        var now = _now();
        try
        {
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
            budget.CancelAfter(FaceFetchBudget);
            var token = budget.Token;
            using var listingRequest = new HttpRequestMessage(HttpMethod.Get, PersonImagesUri(personId, key));
            listingRequest.Headers.Accept.ParseAdd("application/json");
            if (key.Bearer) listingRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key.Value);
            using var listing = await _client.SendAsync(listingRequest, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (listing.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                _store.SaveTmdbAuth(key.Source, now, now + AuthBackoffSeconds);
                _log.LogWarning("Smart X-Ray TMDB authentication rejected");
                return [];
            }
            if (!listing.IsSuccessStatusCode) return [];
            var body = await ReadBoundedAsync(listing.Content, MaxFaceImagesJsonBytes, token).ConfigureAwait(false);
            _store.ClearTmdbAuth();
            var profiles = ParseFaceProfiles(body);
            foreach (var profile in profiles)
            {
                if (images.Count == FaceImagesPerPerson) break;
                ct.ThrowIfCancellationRequested();
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(TimeSpan.FromSeconds(10));
                    using var request = new HttpRequestMessage(HttpMethod.Get, FaceImageUri(profile));
                    using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                    if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    {
                        _store.SaveTmdbAuth(key.Source, now, now + AuthBackoffSeconds);
                        _log.LogWarning("Smart X-Ray TMDB authentication rejected");
                        break;
                    }
                    if (!response.IsSuccessStatusCode) continue;
                    var bytes = await ReadBoundedAsync(response.Content, FaceReferenceSources.MaxReferenceBytes, timeout.Token).ConfigureAwait(false);
                    if (bytes.Length is < 4 or > FaceReferenceSources.MaxReferenceBytes) continue;
                    var type = TmdbJson.ImageContentType(bytes);
                    if (type == null) continue;
                    images.Add(new(bytes, type));
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (OperationCanceledException) { break; } // per-image timeout or overall budget
                catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException)
                {
                    // A failed image must not expose its URL; continue with the remaining profiles.
                    _log.LogWarning("Smart X-Ray TMDB face image request failed ({Type})", ex.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { } // overall request budget
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or InvalidDataException)
        {
            _log.LogWarning("Smart X-Ray TMDB face reference request failed ({Type})", ex.GetType().Name);
        }
        return images.ToArray();
    }

    private static Uri PersonImagesUri(int personId, Secret secret)
    {
        var uri = new Uri(new Uri(ApiBase), $"person/{personId.ToString(CultureInfo.InvariantCulture)}/images");
        if (secret.Bearer) return uri;
        return new UriBuilder(uri) { Query = "api_key=" + Uri.EscapeDataString(secret.Value) }.Uri;
    }

    private static Uri FaceImageUri(string profilePath)
    {
        // Only validated profile names from the listing reach this method; still enforce the
        // fixed host, the h632 size path and the absence of query, fragment or user info.
        var relative = profilePath.TrimStart('/');
        var uri = new Uri(new Uri(FaceImageBase), relative);
        if (uri.Scheme != Uri.UriSchemeHttps || !string.Equals(uri.Host, FaceImageHost, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(uri.AbsolutePath, "/t/p/h632/" + relative, StringComparison.Ordinal) ||
            uri.UserInfo != "" || uri.Query != "" || uri.Fragment != "")
            throw new InvalidDataException("Invalid TMDB face image path.");
        return uri;
    }

    private static string[] ParseFaceProfiles(byte[] body)
    {
        var dto = JsonSerializer.Deserialize<PersonImagesDto>(body, Importer.Json) ?? throw new JsonException();
        var result = new List<string>(FaceImagesPerPerson);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in dto.Profiles ?? [])
        {
            if (row is null) continue;
            var path = row.FilePath?.Trim() ?? "";
            if (!TmdbJson.Profile(path) || !seen.Add(path)) continue;
            result.Add(path);
            if (result.Count == FaceImagesPerPerson) break;
        }
        return result.ToArray();
    }
}
