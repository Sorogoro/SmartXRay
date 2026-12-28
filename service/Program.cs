using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.Features;
using SmartXRay;

static string? Env(string name) => Environment.GetEnvironmentVariable("SMARTXRAY_" + name);
static int Option(string name, int fallback, int max) => Env(name) is not { } text ? fallback :
    int.TryParse(text, out var n) && n >= 1 && n <= max ? n : throw new InvalidOperationException(name);

var root = Env("CATALOG");
if (root == null || !Path.IsPathFullyQualified(root) || !Directory.Exists(root) || new DirectoryInfo(root).LinkTarget != null)
    throw new InvalidOperationException("Set SMARTXRAY_CATALOG to an absolute, dedicated directory.");
var hashes = (Env("TOKEN_HASHES") ?? "").Split(',', StringSplitOptions.TrimEntries);
if (hashes.Length > 256 || hashes.Any(x => x.Length != 64 || !x.All(char.IsAsciiHexDigit)) ||
    hashes.Distinct(StringComparer.OrdinalIgnoreCase).Count() != hashes.Length)
    throw new InvalidOperationException("Expected 1 to 256 unique SHA-256 values in SMARTXRAY_TOKEN_HASHES.");
var port = Option("PORT", 8787, 65535);
var rpm = Option("RPM", 30, 60);
var clients = hashes.Select(h => (Digest: Convert.FromHexString(h), Limit: new FixedWindowRateLimiter(new()
    { Window = TimeSpan.FromMinutes(1), PermitLimit = rpm, QueueLimit = 0 }))).ToArray();

var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
builder.Configuration.Sources.Clear();
builder.Logging.ClearProviders(); // No request logs containing catalog keys.
builder.WebHost.ConfigureKestrel(k =>
{
    k.Listen(IPAddress.Loopback, port);
    k.AddServerHeader = false;
    k.Limits.MaxRequestBodySize = 0;
    k.Limits.MaxConcurrentConnections = 32;
});
var app = builder.Build();
app.Lifetime.ApplicationStopped.Register(() => { foreach (var c in clients) c.Limit.Dispose(); });
app.MapGet("/v1/timelines/{kind}/{provider}/{id}", Serve);
await app.RunAsync();

async Task<IResult> Serve(string kind, string provider, string id, HttpContext ctx)
{
    ctx.Response.Headers.CacheControl = "private, no-store";
    string auth = ctx.Request.Headers.Authorization.ToString();
    FixedWindowRateLimiter? limiter = null;
    if (auth.Length is >= 31 and <= 263 && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) &&
        auth[7..].All(c => char.IsAsciiLetterOrDigit(c) || "-._~".Contains(c)))
    {
        byte[] digest = SHA256.HashData(Encoding.ASCII.GetBytes(auth[7..]));
        foreach (var c in clients)
            if (CryptographicOperations.FixedTimeEquals(digest, c.Digest)) limiter = c.Limit;
    }
    if (limiter == null)
    {
        ctx.Response.Headers.WWWAuthenticate = "Bearer";
        return Results.Unauthorized();
    }
    using var lease = limiter.AttemptAcquire();
    if (!lease.IsAcquired)
    {
        var seconds = lease.TryGetMetadata(MetadataName.RetryAfter, out var wait)
            ? Math.Max(1, Math.Ceiling(wait.TotalSeconds)) : 60;
        ctx.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        return Results.StatusCode(429);
    }
    if (ctx.Request.QueryString.HasValue || ctx.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
        return Results.BadRequest();

    var number = provider == "imdb" && id.StartsWith("tt", StringComparison.Ordinal) ? id[2..]
        : provider is "tmdb" or "tvdb" ? id : "";
    if (kind is not ("movie" or "episode") || id.Length > 20 || !number.All(char.IsAsciiDigit) || !number.Any(c => c != '0'))
        return Results.NotFound();
    var file = new FileInfo(Path.Combine(root, $"{kind}.{provider}.{id}.json"));
    try
    {
        if (!file.Exists || file.LinkTarget != null || file.Length is <= 0 or > Importer.Limit)
            return Results.NotFound();
        await using var stream = file.OpenRead();
        var reference = new Media("", "", 0, [$"{kind}:{provider}:{id}"], 0, default, "", []);
        var timeline = Importer.Parse(await Payload.ReadAsync(stream, ctx.RequestAborted), reference, remote: true);
        // Emit only validated fields. Never forward the original JSON or unrecognized extensions.
        byte[] output = JsonSerializer.SerializeToUtf8Bytes(timeline, Importer.Json);
        return output.Length <= Importer.Limit ? Results.Bytes(output, "application/json") : Results.NotFound();
    }
    catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
    {
        return Results.NotFound();
    }
}
