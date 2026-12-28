using System.Net;
using System.Net.Http.Headers;

namespace SmartXRay;

public static class Payload
{
    public static async Task<byte[]> ReadAsync(Stream stream, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int n;
        while ((n = await stream.ReadAsync(chunk,ct)) > 0)
        {
            Importer.Check(buffer.Length + n <= Importer.Limit);
            buffer.Write(chunk,0,n);
        }
        return buffer.ToArray();
    }
}

public sealed record Fetch(Timeline? Data, int DelaySeconds = 0);

/// <summary>Single consumer. Only a public work identifier ever goes across the wire.</summary>
public sealed class Central : IDisposable
{
    private readonly Uri? _root;
    private readonly HttpClient _client;
    private DateTimeOffset _next;
    public bool Ready => _root != null;

    public static Central FromEnvironment() => new(Environment.GetEnvironmentVariable("SMARTXRAY_URL"),
        Environment.GetEnvironmentVariable("SMARTXRAY_TOKEN"));

    public Central(string? url, string? token, HttpMessageHandler? handler = null)
    {
        _client = new HttpClient(handler ?? new SocketsHttpHandler {
            AllowAutoRedirect = false, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        }) { Timeout = TimeSpan.FromSeconds(12) };
        if (Uri.TryCreate(url,UriKind.Absolute,out var root) && root.Scheme == "https"
            && root.UserInfo == "" && root.Query == "" && root.Fragment == "" && root.AbsolutePath.EndsWith('/')
            && token is { Length: >= 24 and <= 256 } && token.All(c => char.IsAsciiLetterOrDigit(c) || "-._~".Contains(c)))
        {
            _root = root;
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",token);
        }
    }

    public async Task<Fetch> GetAsync(Media m, int rpm, CancellationToken ct)
    {
        if (_root == null || m.Identities.Length == 0) return new(null);
        var now = DateTimeOffset.UtcNow;
        if (now < _next) return new(null, (int)Math.Ceiling((_next - now).TotalSeconds));
        _next = now.AddSeconds(60d/Math.Clamp(rpm,1,60));
        var url = new Uri(_root, "v1/timelines/" + string.Join('/',m.Identities[0].Split(':').Select(Uri.EscapeDataString)));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        using var response = await _client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
        if (response.StatusCode == HttpStatusCode.NotFound) return new(null);
        if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
        {
            var retry = response.Headers.RetryAfter;
            var seconds = (int)Math.Clamp((retry?.Delta ?? retry?.Date - now ?? TimeSpan.FromMinutes(1)).TotalSeconds,1,86400);
            _next = now.AddSeconds(Math.Max(seconds,60d/Math.Clamp(rpm,1,60)));
            return new(null, seconds);
        }
        response.EnsureSuccessStatusCode();
        Importer.Check(response.Content.Headers.ContentLength is null or <= Importer.Limit);
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        return new(Importer.Parse(await Payload.ReadAsync(stream,timeout.Token),m,true));
    }

    public void Dispose() => _client.Dispose();
}
