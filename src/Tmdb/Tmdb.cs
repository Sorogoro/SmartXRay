using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;

namespace SmartXRay;

/// <summary>
/// Optional, display-only TMDB enrichment. Credits are fetched on demand from the fixed
/// public TMDB hosts, cached in SQLite and exposed to the view layer. It never feeds the
/// face-recognition pipeline and never stores scenes, appearances or voice data.
/// </summary>
public sealed partial class Tmdb : IDisposable
{
    private const string ApiBase = "https://api.themoviedb.org/3/";
    private const string ImageBase = "https://image.tmdb.org/t/p/w185/";
    private const string ImageHost = "image.tmdb.org";
    private const int MaxJsonBytes = 1024 * 1024;
    private const int MaxImageBytes = 2 * 1024 * 1024;
    private const long AuthBackoffSeconds = 24 * 60 * 60;
    private const long CleanupIntervalSeconds = 10 * 60;

    private readonly Store _store;
    private readonly string _portraits;
    private readonly string _pluginConfigurationsPath;
    private readonly ILogger<Tmdb> _log;
    private readonly HttpClient _client;
    private readonly Func<string, string?> _env;
    private readonly Func<long> _now;
    private long _lastCleanup;
    private string? _lastKeyFingerprint;

    public Tmdb(Store store, IApplicationPaths paths, ILogger<Tmdb> log)
        : this(store, paths.DataPath, paths.PluginConfigurationsPath, log) { }

    /// <summary>String-path constructor for tests; production uses the IApplicationPaths overload.</summary>
    public Tmdb(Store store, string dataPath, string pluginConfigurationsPath, ILogger<Tmdb> log,
        HttpMessageHandler? handler = null, Func<string, string?>? env = null, Func<long>? now = null)
    {
        _store = store;
        _portraits = Path.Combine(dataPath, "smart-xray", "tmdb", "portraits");
        _pluginConfigurationsPath = pluginConfigurationsPath;
        _log = log;
        _env = env ?? Environment.GetEnvironmentVariable;
        _now = now ?? (() => Store.Now);
        _client = new HttpClient(handler ?? new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        }) { Timeout = TimeSpan.FromSeconds(10) };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("SmartXRay/1.0");
    }

    private sealed record Secret(string Value, bool Bearer, string Source);

    /// <summary>True when any supported key exists, regardless of its current acceptance.</summary>
    public bool Configured
    {
        get
        {
            var key = ResolveKey();
            if (key == null) return false;
            TrackKey(key);
            return true;
        }
    }

    public bool Ready
    {
        get
        {
            var key = ResolveKey();
            if (key == null) return false;
            TrackKey(key);
            return !AuthInvalid(key);
        }
    }

    /// <summary>Never contains the key: missing, invalid, environment or jellyfin-plugin.</summary>
    public string KeySource
    {
        get
        {
            var key = ResolveKey();
            if (key == null) return "missing";
            TrackKey(key);
            return AuthInvalid(key) ? "invalid" : key.Source;
        }
    }

    /// <summary>Clears an authentication backoff, e.g. after the operator saved settings.</summary>
    public void ResetAuth()
    {
        _store.ClearTmdbAuth();
        _lastKeyFingerprint = null;
    }

    private static bool ValidBearer(string? value) =>
        value is { Length: >= 20 and <= 2048 } && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    private static bool ValidApiKey(string? value) =>
        value is { Length: 32 } && value.All(char.IsAsciiHexDigit);

    private Secret? ResolveKey()
    {
        var token = _env("SMARTXRAY_TMDB_TOKEN")?.Trim();
        if (ValidBearer(token)) return new(token!, true, "environment");
        var key = _env("SMARTXRAY_TMDB_KEY")?.Trim();
        if (ValidApiKey(key)) return new(key!, false, "environment");
        var plugin = ReadPluginKey();
        return plugin == null ? null : new(plugin, false, "jellyfin-plugin");
    }

    private string? ReadPluginKey()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_pluginConfigurationsPath)) return null;
            var path = Path.Combine(_pluginConfigurationsPath, "Jellyfin.Plugin.Tmdb.xml");
            var info = new FileInfo(path);
            if (!info.Exists || info.LinkTarget != null || info.Length is <= 0 or > 128 * 1024) return null;
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 65536,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
                CloseInput = true
            };
            using var reader = XmlReader.Create(path, settings);
            var document = XDocument.Load(reader, LoadOptions.None);
            var element = document.Descendants().FirstOrDefault(e => e.Name.LocalName == "TmdbApiKey");
            var value = element?.Value?.Trim();
            return ValidApiKey(value) ? value : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException or ArgumentException
            or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }

    private void TrackKey(Secret key)
    {
        var fingerprint = AuthFingerprint(key);
        if (_lastKeyFingerprint != null && _lastKeyFingerprint != fingerprint) _store.ClearTmdbAuth();
        _lastKeyFingerprint = fingerprint;
    }

    /// <summary>
    /// Stored in the shared auth row instead of the key. It binds a 24-hour backoff to the exact
    /// credential and source, so a corrected key is tried after a restart without waiting 24 h.
    /// The hash is not reversible but still treated as server-only metadata; no key material is stored.
    /// </summary>
    private static string AuthFingerprint(Secret key) =>
        key.Source + ":" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key.Source + ":" + key.Value)));

    private bool AuthInvalid(Secret key)
    {
        var row = _store.Tmdb("__auth__");
        return row is { State: "auth" } && _now() < row.NextAttempt && row.Doc == AuthFingerprint(key);
    }

    /// <summary>
    /// Fetches/refreshes the cached credits for <paramref name="tmdbKey"/> when needed.
    /// All failures are contained: this method never aborts the surrounding media job.
    /// </summary>
    public async Task EnsureAsync(string? tmdbKey, CancellationToken ct)
    {
        try
        {
            await EnsureCoreAsync(tmdbKey, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogWarning("Smart X-Ray TMDB request failed ({Type})", ex.GetType().Name);
        }
    }

    private async Task EnsureCoreAsync(string? tmdbKey, CancellationToken ct)
    {
        CleanupIfDue();
        if (tmdbKey == null || !TmdbKeys.TryParse(tmdbKey, out var target)) return;
        var key = ResolveKey();
        if (key == null) return;
        TrackKey(key);
        if (AuthInvalid(key)) return;

        var now = _now();
        var row = _store.Tmdb(tmdbKey);
        if (row is { State: "ok", Doc: not null } && now - row.Fetched <= Store.TmdbFreshSeconds) return;
        if (row != null && now < row.NextAttempt) return;

        var attempts = row?.Attempts ?? 0;
        try
        {
            await FetchAndSaveAsync(tmdbKey, target, key, attempts, now, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or InvalidDataException
            or OperationCanceledException)
        {
            _store.SaveTmdbFailure(tmdbKey, "error", now, now + Backoff(attempts), attempts + 1);
            _log.LogWarning("Smart X-Ray TMDB request failed ({Type})", ex.GetType().Name);
        }
    }

    private async Task FetchAndSaveAsync(string tmdbKey, TmdbTarget target, Secret secret, int attempts, long now, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        using var request = new HttpRequestMessage(HttpMethod.Get, CreditsUri(target, secret));
        request.Headers.Accept.ParseAdd("application/json");
        if (secret.Bearer) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret.Value);
        using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            _store.SaveTmdbAuth(AuthFingerprint(secret), now, now + AuthBackoffSeconds);
            _log.LogWarning("Smart X-Ray TMDB authentication rejected");
            return;
        }
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            _store.SaveTmdbFailure(tmdbKey, "notfound", now, now + Store.TmdbNegativeSeconds, attempts + 1);
            return;
        }
        if ((int)response.StatusCode == 429 || response.StatusCode == HttpStatusCode.ServiceUnavailable)
        {
            _store.SaveTmdbFailure(tmdbKey, "error", now, now + RetryAfter(response, now), attempts + 1);
            return;
        }
        if (!response.IsSuccessStatusCode)
        {
            _store.SaveTmdbFailure(tmdbKey, "error", now, now + Backoff(attempts), attempts + 1);
            return;
        }

        var body = await ReadBoundedAsync(response.Content, MaxJsonBytes, timeout.Token).ConfigureAwait(false);
        var people = ParseCredits(body);
        if (people.Length == 0)
        {
            _store.SaveTmdbFailure(tmdbKey, "notfound", now, now + Store.TmdbNegativeSeconds, attempts + 1);
            return;
        }
        _store.SaveTmdbOk(tmdbKey, TmdbJson.Encode(people), now);
        _store.ClearTmdbAuth();
    }

    private static Uri CreditsUri(TmdbTarget target, Secret secret)
    {
        var path = target.Episode
            ? $"tv/{target.SeriesId.ToString(CultureInfo.InvariantCulture)}/season/{target.Season.ToString(CultureInfo.InvariantCulture)}/episode/{target.EpisodeNumber.ToString(CultureInfo.InvariantCulture)}/credits"
            : $"movie/{target.MovieId.ToString(CultureInfo.InvariantCulture)}/credits";
        var uri = new Uri(new Uri(ApiBase), path);
        if (secret.Bearer) return uri;
        return new UriBuilder(uri) { Query = "api_key=" + Uri.EscapeDataString(secret.Value) }.Uri;
    }

    private sealed record CreditsDto(
        CastDto[]? Cast,
        [property: JsonPropertyName("guest_stars")] CastDto[]? GuestStars);

    private sealed record CastDto(
        int? Id,
        string? Name,
        string? Character,
        [property: JsonPropertyName("profile_path")] string? ProfilePath,
        int? Order);

    private static TmdbCredit[] ParseCredits(byte[] body)
    {
        var dto = JsonSerializer.Deserialize<CreditsDto>(body, Importer.Json) ?? throw new JsonException();
        var people = new List<TmdbCredit>(TmdbJson.MaxPeople);
        var seen = new HashSet<int>();
        void Add(IEnumerable<CastDto>? rows)
        {
            foreach (var row in rows ?? [])
            {
                if (people.Count == TmdbJson.MaxPeople) return;
                if (row is not { Id: int id } || id <= 0 || !seen.Add(id)) continue;
                var name = row.Name?.Trim() ?? "";
                if (!Importer.Text(name)) continue;
                var role = string.IsNullOrWhiteSpace(row.Character) ? null : row.Character.Trim();
                if (role != null && !Importer.Text(role, 300)) continue;
                if (row.Order is < 0 or > 100000) continue;
                people.Add(new(id, name, role, TmdbJson.Profile(row.ProfilePath) ? row.ProfilePath : null, row.Order ?? people.Count));
            }
        }
        Add(dto.Cast);
        Add(dto.GuestStars);
        return people.ToArray();
    }

    private async Task<TmdbImage?> PortraitCoreAsync(int personId, string? profilePath, CancellationToken ct)
    {
        if (personId <= 0 || !TmdbJson.Profile(profilePath)) return null;
        var id = personId.ToString(CultureInfo.InvariantCulture);
        var key = "person:" + id;
        var path = Path.Combine(_portraits, id + ".jpg");
        var now = _now();
        var row = _store.Tmdb(key);
        var cached = ReadCachedImage(path, row, now);

        if (cached != null && (now - row!.Fetched <= Store.TmdbFreshSeconds || now < row.NextAttempt)) return cached;
        if (cached == null && row != null && now < row.NextAttempt &&
            (row.State != "ok" || now - row.Fetched > Store.TmdbMaxAgeSeconds)) return null;

        var secret = ResolveKey();
        if (secret == null) return cached;
        TrackKey(secret);
        if (AuthInvalid(secret)) return cached;

        var attempts = row?.Attempts ?? 0;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var request = new HttpRequestMessage(HttpMethod.Get, ImageUri(profilePath!));
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                _store.SaveTmdbAuth(AuthFingerprint(secret), now, now + AuthBackoffSeconds);
                _log.LogWarning("Smart X-Ray TMDB authentication rejected");
                return cached;
            }
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                _store.SaveTmdbFailure(key, "notfound", now, now + Store.TmdbNegativeSeconds, attempts + 1);
                return cached;
            }
            if ((int)response.StatusCode == 429 || response.StatusCode == HttpStatusCode.ServiceUnavailable)
            {
                _store.SaveTmdbFailure(key, "error", now, now + RetryAfter(response, now), attempts + 1);
                return cached;
            }
            if (!response.IsSuccessStatusCode)
            {
                _store.SaveTmdbFailure(key, "error", now, now + Backoff(attempts), attempts + 1);
                return cached;
            }

            var bytes = await ReadBoundedAsync(response.Content, MaxImageBytes, timeout.Token).ConfigureAwait(false);
            var contentType = TmdbJson.ImageContentType(bytes);
            if (bytes.Length < 4 || contentType == null)
            {
                _store.SaveTmdbFailure(key, "error", now, now + Backoff(attempts), attempts + 1);
                return cached;
            }
            WriteAtomic(path, bytes);
            _store.SaveTmdbOk(key, TmdbJson.ImageDoc(contentType), now);
            _store.ClearTmdbAuth();
            return new(bytes, contentType);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or OperationCanceledException)
        {
            _store.SaveTmdbFailure(key, "error", now, now + Backoff(attempts), attempts + 1);
            _log.LogWarning("Smart X-Ray TMDB image request failed ({Type})", ex.GetType().Name);
            return cached;
        }
    }

    /// <summary>
    /// Lazily returns a validated portrait for a TMDB extra credit, downloading it once.
    /// The HTTP route calls this; a failure returns null so the caller can answer 404.
    /// </summary>
    public async Task<TmdbImage?> EnsurePortraitAsync(int personId, string? profilePath, CancellationToken ct)
    {
        try
        {
            return await PortraitCoreAsync(personId, profilePath, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogWarning("Smart X-Ray TMDB image request failed ({Type})", ex.GetType().Name);
            return null;
        }
    }

    private static Uri ImageUri(string profilePath)
    {
        var uri = new Uri(new Uri(ImageBase), profilePath.TrimStart('/'));
        if (uri.Scheme != Uri.UriSchemeHttps || !string.Equals(uri.Host, ImageHost, StringComparison.OrdinalIgnoreCase) ||
            !uri.AbsolutePath.StartsWith("/t/p/w185/", StringComparison.Ordinal) || uri.UserInfo != "" ||
            uri.Query != "" || uri.Fragment != "")
            throw new InvalidDataException("Invalid TMDB image path.");
        return uri;
    }

    private static TmdbImage? ReadCachedImage(string path, TmdbRow? row, long now)
    {
        if (row is not { State: "ok" } || now - row.Fetched > Store.TmdbMaxAgeSeconds) return null;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.LinkTarget != null || info.Length is < 4 or > MaxImageBytes) return null;
            var bytes = File.ReadAllBytes(info.FullName);
            var contentType = TmdbJson.ImageContentType(bytes);
            return contentType == null ? null : new(bytes, contentType);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void WriteAtomic(string path, byte[] bytes)
    {
        var directory = new DirectoryInfo(_portraits);
        if (directory.Exists && directory.LinkTarget != null) throw new InvalidDataException("Portrait directory is a link.");
        Directory.CreateDirectory(_portraits);
        var temp = Path.Combine(_portraits, "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                try { File.Delete(temp); } catch (IOException) { }
            }
        }
    }

    private static async Task<byte[]> ReadBoundedAsync(HttpContent content, int max, CancellationToken ct)
    {
        if (content.Headers.ContentLength > max) throw new InvalidDataException("TMDB response too large.");
        await using var stream = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > max) throw new InvalidDataException("TMDB response too large.");
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    private static long Backoff(int attempts) =>
        Math.Min(3600L, 30L << Math.Min(attempts, 7));

    private static long RetryAfter(HttpResponseMessage response, long now)
    {
        var retry = response.Headers.RetryAfter;
        if (retry?.Delta is { } delta) return Math.Clamp((long)Math.Ceiling(delta.TotalSeconds), 30, 3600);
        if (retry?.Date is { } date) return Math.Clamp(date.ToUnixTimeSeconds() - now, 30, 3600);
        return 60;
    }

    /// <summary>Cheap throttled maintenance hook for the background worker loop.</summary>
    public void Maintenance() => CleanupIfDue();

    private void CleanupIfDue()
    {
        var now = _now();
        if (now - _lastCleanup < CleanupIntervalSeconds) return;
        _lastCleanup = now;
        Cleanup();
    }

    /// <summary>Removes cache rows and portrait files older than the 180-day hard limit.</summary>
    public void Cleanup()
    {
        try
        {
            var now = _now();
            var removed = _store.PurgeTmdb(now);
            foreach (var id in removed) DeletePortrait(id);
            if (!Directory.Exists(_portraits)) return;
            var cutoff = DateTimeOffset.FromUnixTimeSeconds(now - Store.TmdbMaxAgeSeconds).UtcDateTime;
            foreach (var file in Directory.EnumerateFiles(_portraits, "*.jpg"))
            {
                try
                {
                    var info = new FileInfo(file);
                    if (info.LinkTarget == null && info.LastWriteTimeUtc < cutoff) info.Delete();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException) { }
    }

    private void DeletePortrait(string id)
    {
        if (id.Length is 0 or > 20 || !id.All(char.IsAsciiDigit)) return;
        try
        {
            var info = new FileInfo(Path.Combine(_portraits, id + ".jpg"));
            if (info.Exists && info.LinkTarget == null) info.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public void Dispose() => _client.Dispose();
}
