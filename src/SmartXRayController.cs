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
    IApplicationPaths paths, Central central, FaceRecognition faces, FaceReferences references, Tmdb tmdb) : ControllerBase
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

    [HttpGet("Items/{itemId:guid}/References"), Authorize(Policy = Policies.RequiresElevation)]
    public async Task<IActionResult> GetReferences(Guid itemId, CancellationToken token)
    {
        if (catalog.ForUser(User,itemId,false) is not { } target) return NotFound();
        var s = Plugin.Options;
        // The reference dashboard must list TMDB-only extras too. With display enrichment
        // enabled, refresh its cached credits first; this never fetches TMDB reference images.
        if (s.Tmdb && target.Media.TmdbKey != null && tmdb.Configured)
        {
            try { await tmdb.EnsureAsync(target.Media.TmdbKey, token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        }
        return Reply(await references.DescribeAsync(target.Media, s, token));
    }

    [HttpPost("References/{identity}"), Authorize(Policy = Policies.RequiresElevation), RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<IActionResult> UploadReference(string identity, [FromBody] FaceUpload upload, CancellationToken token)
    {
        if (upload == null) return BadRequest();
        var result = await references.SaveOperatorAsync(identity, upload, token);
        return result.Status switch
        {
            FaceUploadStatus.Saved => NoContent(),
            FaceUploadStatus.RightsRequired => BadRequest("Die Rechte an der Referenz müssen ausdrücklich bestätigt werden."),
            FaceUploadStatus.TooLarge => StatusCode(413, "Die Referenz überschreitet 8 MiB."),
            FaceUploadStatus.TooMany => Conflict("Pro Schauspieler sind höchstens acht Referenzen zulässig."),
            FaceUploadStatus.NotFound => NotFound(),
            _ => BadRequest("Identität, Name, Notiz oder Bild sind ungültig.")
        };
    }

    [HttpDelete("References/{identity}/{id:long}"), Authorize(Policy = Policies.RequiresElevation)]
    public IActionResult DeleteReference(string identity, long id) =>
        references.DeleteManaged(identity, id) ? NoContent() : NotFound();

    [HttpPost("Items/{itemId:guid}/References/Tmdb"), Authorize(Policy = Policies.RequiresElevation)]
    public async Task<IActionResult> FetchTmdbReferences(Guid itemId, CancellationToken token)
    {
        if (catalog.ForUser(User,itemId,false) is not { } target) return NotFound();
        var s = Plugin.Options;
        // No HTTP at all unless the source and the explicit environment permission are set.
        if (!s.FaceTmdbReferences || !references.TmdbPermitted)
            return Conflict("TMDB-Referenzen sind deaktiviert oder die schriftliche TMDB-Freigabe ist nicht bestätigt.");
        if (s.Tmdb && target.Media.TmdbKey != null && tmdb.Configured)
        {
            try { await tmdb.EnsureAsync(target.Media.TmdbKey, token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        }
        var result = await references.FetchTmdbDetailedAsync(target.Media, s, token);
        var retryAfter = result.RetryAfter > 0 ? Math.Max(0, result.RetryAfter - Store.Now) : 0;
        return Reply(new
        {
            saved = result.Saved, skipped = result.Skipped, contacted = result.Contacted,
            waiting = result.Waiting, retryAfterSeconds = retryAfter
        });
    }

    [HttpPost("References/Reset"), Authorize(Policy = Policies.RequiresElevation)]
    public IActionResult ResetReferences()
    {
        references.Reset();
        return NoContent();
    }

    [HttpPost("References/Tmdb/Delete"), Authorize(Policy = Policies.RequiresElevation)]
    public IActionResult DeleteTmdbReferences() =>
        Reply(new { deleted = references.DeleteAllTmdbReferences() });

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
            // A character image may be shared by several credited roles. The legacy path is
            // keyed by role key; the additive path is keyed by the validated character ID.
            var ids = new[] { key, entry.CharacterId }.Where(id => Importer.KeyPattern().IsMatch(id ?? ""))
                .Distinct(StringComparer.Ordinal);
            foreach (var id in ids)
            {
                var image = new FileInfo(Path.Combine(paths.DataPath,"smart-xray","characters",target.Media.Id,id + ".jpg"));
                if (!image.Exists || image.LinkTarget != null || image.Length is < 4 or > 2097152) continue;
                var bytes = System.IO.File.ReadAllBytes(image.FullName);
                if (bytes[0] != 255 || bytes[1] != 216) continue;
                Response.Headers["X-Content-Type-Options"] = "nosniff";
                return File(bytes,"image/jpeg");
            }
            return NotFound();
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

    /// <summary>Credited roles and manual character/performer corrections for the editor.</summary>
    [HttpGet("Items/{itemId:guid}/Cast"), Authorize(Policy = Policies.RequiresElevation)]
    public IActionResult GetCast(Guid itemId)
    {
        if (catalog.ForUser(User,itemId,false) is not { } target) return NotFound();
        var view = store.Read(target.Media);
        return Reply(new
        {
            itemId = target.Media.Id,
            entries = view.Lookup(target.Media, null, null, 1).Entries,
            edits = store.CastEdits(target.Media.Id)
        });
    }

    /// <summary>
    /// Stores one complete manual correction. A costume/mask mapping without explicit
    /// assignment="confirmed" is shown as an estimate; this route never inspects faces or video.
    /// </summary>
    [HttpPost("Items/{itemId:guid}/Cast"), Authorize(Policy = Policies.RequiresElevation)]
    public IActionResult Cast(Guid itemId, [FromBody] CastEdit edit)
    {
        if (edit == null || catalog.ForUser(User,itemId,false) is not { } target) return NotFound();
        try
        {
            if (!Importer.KeyPattern().IsMatch(edit.Key ?? "") || !store.Read(target.Media).Contains(edit.Key!))
                return BadRequest("Rolle unbekannt. Zuerst Besetzung importieren oder die Fassung prüfen.");
            store.SaveCastEdit(target.Media, edit);
        }
        catch (InvalidDataException)
        {
            return BadRequest("Rollen-ID, Charaktername, Alias, Zuordnung oder Sicherheitskennzeichen ungültig.");
        }
        return NoContent();
    }

    [HttpDelete("Items/{itemId:guid}/Cast/{key}"), Authorize(Policy = Policies.RequiresElevation)]
    public IActionResult DeleteCast(Guid itemId, string key)
    {
        if (!Importer.KeyPattern().IsMatch(key) || catalog.ForUser(User,itemId,false) is not { } target)
            return NotFound();
        return store.RemoveCastEdit(target.Media, key) ? NoContent() : NotFound();
    }

    [HttpGet("Admin"), Authorize(Policy = Policies.RequiresElevation)]
    public IActionResult Dashboard() => Reply(new
    {
        settings = Plugin.Options,
        libraries = library.GetVirtualFolders(false).Select(f => new { id = f.ItemId, f.Name }).ToArray(),
        stats = store.Stats(catalog.Active().Length,central.Ready,faces.Ready),
        tmdb = new { ready = tmdb.Ready, keySource = tmdb.KeySource },
        faceReferences = new
        {
            tmdbPermitted = FaceReferenceSources.TmdbPermitted(),
            tmdbConfigured = tmdb.Configured,
            maxPerActor = FaceReferenceSources.MaxReferencesPerActor
        }
    });

    [HttpPost("Admin"), Authorize(Policy = Policies.RequiresElevation)]
    public IActionResult Configure([FromBody] Settings settings)
    {
        if (!settings.Valid()) return BadRequest();
        var old = Plugin.Options;
        var facesChanged = old.FaceRecognition != settings.FaceRecognition ||
            old.FaceFfmpeg != settings.FaceFfmpeg ||
            old.FaceJellyfinReferences != settings.FaceJellyfinReferences ||
            old.FaceTmdbReferences != settings.FaceTmdbReferences ||
            Math.Abs(old.FaceThreshold - settings.FaceThreshold) > 1e-9;
        Plugin.Instance.UpdateConfiguration(settings);
        if (!settings.FaceRecognition) store.CancelPendingFaces();
        // TMDB-only extras in cached display credits are not face candidates or visible hits
        // once display enrichment is switched off. Local actors with TMDB ids stay unaffected.
        if (old.Tmdb && !settings.Tmdb) store.DiscardTmdbExtraFaces();
        // Revoking a reference source or changing the face rules must not leave old
        // positive estimates visible. Reset discards completed face windows and views.
        if (facesChanged) references.Reset();
        // Re-read a possibly changed TMDb key, clear an earlier 401/403 backoff and refresh
        // views so enabling/disabling the display enrichment takes effect immediately.
        tmdb.ResetAuth();
        store.ClearViews();
        return NoContent();
    }
}
