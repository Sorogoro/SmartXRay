using System.Text.Json;
using MediaBrowser.Common.Api;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartXRay.Faces;

namespace SmartXRay;

[ApiController, Authorize, Route("SmartXRay"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SmartXRayController(Catalog catalog, Store store, ILibraryManager library,
    IApplicationPaths paths, Central central, FaceRecognition faces, Tmdb tmdb) : ControllerBase
{
    private static JsonResult Reply(object data) => new(data, Importer.Json);

    [HttpGet("Items/{itemId:guid}")]
    public IActionResult Item(Guid itemId, [FromQuery] long? positionMs = null, [FromQuery] string? language = null)
    {
        if (catalog.ForUser(User,itemId,positionMs != null) is not { } target) return NotFound();
        if (positionMs < 0 || positionMs > target.Media.DurationMs || language?.Length > 35) return BadRequest();
        return Reply(store.Read(target.Media).Lookup(target.Media,target.Ambiguous ? null : positionMs,
            Languages.Normalize(language) != "" ? language : target.Language,Plugin.Options.MinConfidence,
            Plugin.Options.FaceRecognition ? Plugin.Options.FaceThreshold : null));
    }

    [HttpPost("Items/{itemId:guid}/Faces"), Authorize(Policy = Policies.RequiresElevation)]
    public IActionResult ScanFaces(Guid itemId,[FromQuery] long positionMs = 0)
    {
        if (catalog.ForUser(User,itemId,false) is not { } target) return NotFound();
        if (positionMs < 0 || positionMs >= target.Media.DurationMs) return BadRequest();
        return faces.Request(target,positionMs,true) switch
        {
            FaceRequest.Queued => Accepted(),
            FaceRequest.Cached => NoContent(),
            _ => Conflict("Gesichtserkennung nicht verfügbar oder eine Zeitachse ist bereits vorhanden.")
        };
    }

    [HttpGet("Items/{itemId:guid}/Characters/{key}/Image")]
    public async Task<IActionResult> Character(Guid itemId,string key, CancellationToken token)
    {
        if (!Importer.KeyPattern().IsMatch(key) || catalog.ForUser(User,itemId,false) is not { } target)
            return NotFound();
        var view = store.Read(target.Media);
        var entry = view.Lookup(target.Media,null,null,1).Entries.FirstOrDefault(e => e.Key == key);
        if (entry == null) return NotFound();
        if (entry.CharacterImageId == "local")
        {
            var image = new FileInfo(Path.Combine(paths.DataPath,"smart-xray","characters",target.Media.Id,key + ".jpg"));
            if (!image.Exists || image.LinkTarget != null || image.Length is < 4 or > 2097152) return NotFound();
            var bytes = System.IO.File.ReadAllBytes(image.FullName);
            if (bytes[0] != 255 || bytes[1] != 216) return NotFound();
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(bytes,"image/jpeg");
        }
        if (entry.CharacterImageId == "tmdb" && view.TmdbExtra(key) is { } extra && extra.Profile != null)
        {
            // Only keys marked as TMDB extras by the current view can reach this path; imported
            // timeline keys are never marked here. The image is fetched server-side and cached.
            var image = await tmdb.EnsurePortraitAsync(extra.PersonId, extra.Profile, token);
            if (image == null) return NotFound();
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(image.Bytes, image.ContentType);
        }
        return NotFound();
    }

    [HttpPost("Items/{itemId:guid}/Import"), Authorize(Policy = Policies.RequiresElevation), RequestSizeLimit(Importer.Limit)]
    public async Task<IActionResult> Import(Guid itemId, CancellationToken token)
    {
        if (catalog.ForUser(User,itemId,false) is not { } target) return NotFound();
        try
        {
            var bytes = await Payload.ReadAsync(Request.Body,token);
            var doc = Importer.Parse(bytes,target.Media);
            if (doc.RequireSync)
            {
                if (!Plugin.Options.LocalAnalysis) return Conflict("Lokale Synchronisierung ist deaktiviert.");
                store.Plan(target.Media,doc,"admin");
                return Accepted();
            }
            return store.Save(target.Media,doc,"admin") ? NoContent() : Conflict();
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException)
        {
            return BadRequest("Zeitachse, Medienkennung oder Dateiversion ungültig.");
        }
    }

    [HttpPost("Items/{itemId:guid}/Voice"), Authorize(Policy = Policies.RequiresElevation)]
    public IActionResult Voice(Guid itemId, [FromBody] ChangeVoice change)
    {
        if (catalog.ForUser(User,itemId,false) is not { } target) return NotFound();
        try { store.Change(target.Media,change); }
        catch (InvalidDataException) { return BadRequest(); }
        return NoContent();
    }

    [HttpGet("Admin"), Authorize(Policy = Policies.RequiresElevation)]
    public IActionResult Dashboard() => Reply(new
    {
        settings = Plugin.Options,
        libraries = library.GetVirtualFolders(false).Select(f => new { id = f.ItemId, f.Name }).ToArray(),
        stats = store.Stats(catalog.Active().Length,central.Ready,faces.Ready),
        tmdb = new { ready = tmdb.Ready, keySource = tmdb.KeySource }
    });

    [HttpPost("Admin"), Authorize(Policy = Policies.RequiresElevation)]
    public IActionResult Configure([FromBody] Settings settings)
    {
        if (!settings.Valid()) return BadRequest();
        Plugin.Instance.UpdateConfiguration(settings);
        if (!settings.FaceRecognition) store.CancelPendingFaces();
        // Re-read a possibly changed TMDb key, clear an earlier 401/403 backoff and refresh
        // views so enabling/disabling the display enrichment takes effect immediately.
        tmdb.ResetAuth();
        store.ClearViews();
        return NoContent();
    }
}
