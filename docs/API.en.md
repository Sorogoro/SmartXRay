**English** · [Deutsch](API.md) · [Back to README](../README.md)

> The Smart X-Ray interface is currently in German. UI labels are quoted in German with English glosses in parentheses.

# Smart X-Ray API 1

All plugin routes are located under the configured Jellyfin base URL. The examples use relative paths. Authentication uses the existing Jellyfin device session with `Authorization: MediaBrowser Client="…", Device="…", DeviceId="…", Version="…", Token="…"`. Browsers use the existing `ApiClient`. Never put the central API token or user credentials into a URL.

The media endpoints require a real user ID. A server API key without user context is not sufficient for these routes. Administrator functions additionally use Jellyfin's `RequiresElevation` policy. Unauthenticated requests result in 401, missing administrator rights in 403. If media is not released, the ID is unknown, or the library is disabled, the response is 404. Responses to media queries are marked `no-store`. Times are integer milliseconds. All intervals are inclusive of the start and exclusive of the end.

## Display

`GET /SmartXRay/Items/{itemId}?positionMs=5000&language=deu` returns JSON for the requested Jellyfin ID. The ID is a GUID with or without hyphens. The position must not exceed the runtime. Without a position, the route returns the general cast including the keys for the editor. With an active player, pass the main ID. The server matches user, device, and reported playback and checks the actual version. As long as the assignment is unclear with multiple versions, the response is the general cast. Clients without a session report can request a known standalone version.

An explicit `language` from the selected audio track takes precedence. Without this field, the server uses the reported `AudioStreamIndex` of the matching device. An unknown or unreported language results in no dub voice. The value denotes the audio language, independent of interface language and subtitles.

Example with [Film.smartxray.json](../examples/Film.smartxray.json)

```json
{
  "itemId": "0123456789abcdef0123456789abcdef",
  "inScene": true,
  "startMs": 2000,
  "endMs": 9000,
  "language": "de",
  "edition": "Demo, 40 Sekunden",
  "entries": [{
    "key": "mira", "name": "Mira", "role": "Navigatorin",
    "originalVoice": "Ena Hoshi", "dubVoice": "Lea Winter",
    "imageId": null, "characterImageId": null,
    "source": "Fiktiver Testdatensatz", "confidence": 1.0,
    "originalSource": "Demo-Originalabspann", "dubSource": "Demo-Abspann DE"
  }],
  "tmdb": false,
  "estimated": false
}
```

`startMs` and `endMs` delimit the current combination of persons. On a jump out of the interval, reload immediately; on a track change, also within the interval. With `inScene=false`, never show “In dieser Szene” (In this scene). An empty cast is possible. The first request can trigger a background task for sidecar files, the scene catalog, or – with TMDB display enabled – TMDB; local face recognition is not started by this. `estimated` is `true` when the currently delivered scene entries come from local face estimates (including estimated additional TMDB persons); for the general cast and imported timelines it is `false`. `imageId` is a Jellyfin person ID from the allowed cast. `characterImageId="local"` refers to `GET /SmartXRay/Items/{itemId}/Characters/{key}/Image`. The route returns a local JPEG of up to 2 MiB or 404. `characterImageId="tmdb"` marks optional additional TMDB portraits that the same route loads server-side; see [TMDB display](#tmdb-display-optional). Use the ID from the response. [Image storage](Web.en.md#administration)

With local face recognition enabled, estimated appearances can additionally appear for versions without a timeline. Their `source` carries the prefix `Lokaler Gesichtsabgleich · ` and names the image source, such as `Trickplay` or `FFmpeg`. In this case, `confidence` is the cosine similarity of the best portrait comparison and not a probability. For this, the display uses `faceThreshold`, not `minConfidence`. Without enabled face recognition, stored estimates are not delivered. A timeline with at least one appearance takes precedence. A timeline with an empty `scenes` list can be merged with estimates; the estimates remain stored outside `timelines`. A `GET` on this route does not trigger face recognition.

## In-scene, characters and voices (unreleased)

The unreleased extension adds optional character metadata and manual cast corrections. Existing fields and `smart-xray/1` documents remain valid. The full feature, rights and acceptance description is in the [in-scene, character and voice guide](Szenen.en.md).

Each entry of `GET /SmartXRay/Items/{itemId}` additionally contains:

| Field | Meaning |
|---|---|
| `characterId` | Effective character ID. For legacy documents without character data it equals the role key. Several entries with the same value are castings/appearances of one role. |
| `characterName` | Effective canonical character/role name. `role` carries the same value for display compatibility. |
| `characterAliases` | Alternates from character data and/or the credit, deduplicated; possibly empty. |
| `masked` | `true` for a masked or fully costumed character. This never proves a performer. |
| `twinGroup` | Documented twin group or `null`. Characters with the same group remain separate. |
| `actorId` | Effective performer identity. Multiple roles of one performer share it. It is derived from the normalised name when no explicit ID exists. |
| `assignmentCertainty` | `confirmed` or `estimated`. A masked assignment without an explicit value is `estimated`. This describes the role/performer mapping. `estimated` on the result independently marks face-derived scene presence. |
| `originalVoices[]` | All documented original voices. Each item has `language`, `name`, `original`, `source`. |
| `dubVoices[]` | All documented dub voices for the active language. Empty without a reported language or a matching claim. |

`originalVoice`, `dubVoice`, `originalSource` and `dubSource` still contain the first voice and its source for older clients. A second dub voice of the same language is only present in `dubVoices[]`. Voices are never derived from names, roles, audio metadata or TMDB. Exact duplicate claims are rejected on import.

Manual cast corrections are managed separately from the scene timeline:

- `GET /SmartXRay/Items/{itemId}/Cast` (`RequiresElevation`) returns `{ "itemId", "entries", "edits" }`: the general-cast entries with the fields above and the stored manual overrides.
- `POST /SmartXRay/Items/{itemId}/Cast` (`RequiresElevation`) stores a complete override for one existing credited role. Body example:

```json
{
  "key": "hero-a",
  "characterId": "hero",
  "characterName": "Hero",
  "aliases": ["Hero / Person X"],
  "actorId": "demo-a",
  "actorName": null,
  "masked": true,
  "twinGroup": null,
  "assignment": "estimated",
  "characterImage": true
}
```

`null` does not force a value; `aliases: []` clears the manual aliases. `assignment` is `confirmed` or `estimated`. Without it, a masked assignment defaults to estimated. Unknown role keys, invalid IDs, more than 20 aliases, names over the allowed length or invalid assignment values return 400. The body is limited by the normal request limits.
- `DELETE /SmartXRay/Items/{itemId}/Cast/{key}` (`RequiresElevation`) removes the override; 204 when removed, 404 for an unknown role/override. Overrides are also removed when a replacement import gives the role a different identity or the file version changes.

An actor credited as several distinct characters is treated as ambiguous for face-derived scene display: stored face hits for that actor are not mapped to one of those roles, so the general cast remains. Twins played by different actors are matched with a higher worker margin of 0.15 when both top candidates share a documented `twinGroup`; otherwise the hit is discarded. This changes no reference rights, source gates or retention. See [architecture](Architektur.en.md#characters-voices-and-twins-unreleased).

## Local face recognition

`POST /SmartXRay/Items/{itemId}/Faces?positionMs=87000` requests the check of the 60-second window that contains this position. `positionMs` is optional and defaults to 0; the value must be less than the runtime. The route requires administrator rights (`RequiresElevation`) and does not evaluate a request body. It returns neither images nor face crops or embedding vectors.

| Status | Result |
|---|---|
| 202 | The window is queued for local checking. |
| 204 | A valid result already exists for the window; no new check is currently queued. |
| 400 | Position negative or at least as large as the runtime. |
| 401 | Not signed in. |
| 403 | No administrator rights. |
| 404 | Version unknown, not available to the user or the enabled library, plugin disabled, or settings invalid. |
| 409 | Only after successful catalog resolution: face recognition not enabled or setup missing; neither local cast nor – with TMDB display active, the TMDB reference gate fully open, and existing display credits – additional TMDB persons available as candidates; a shortcut or no local file; or a timeline with appearances already exists for the version. |

The window begins at `floor(positionMs / 60000) * 60000` and ends at `min(start + 60000, runtime)`. Only background work is queued; the HTTP response waits for neither image decoding nor model inference. Per file, the queue holds at most one automatically queued window. A position jump does not queue intervening minutes. A manual request takes over an already queued automatic window of the same minute; conversely, a manual window remains. When queueing, the normal source check is triggered first. A timeline with appearances prevents the check and takes precedence.

Since 0.4.0.0, a manual request is no longer rejected solely because no local portrait can be found. The service resolves the references only when the window is executed (see [face references](#face-references-since-0400)). If usable references are missing or all reference images are unsuitable for the worker, the window runs without matches and counts as checked; the display remains with the general cast. For matching, up to **64 reference images** from up to **64 actors** are used (up to 8 stored references per identity in total, Jellyfin/legacy cache copies count; distributed fairly via round-robin). The margin of 0.10 applies between actors, not between images of the same actor. Threshold and evidence rules remain unchanged.

In addition, actual playback can queue a window when the feature is enabled: at playback start and on progress reports of a session that is not paused and not automated. The display does not need to be open for this. Additional active streams, ongoing throttling, or an already working worker can delay execution. A request to the display route is not among the triggers.

A completed window with at least one match is not automatically queued again for 30 days, one without matches for 24 hours. A renewed manual request can queue a window without matches again regardless of this period. With unchanged settings and a still valid result without a pending check, the route responds with 204. Changes to `faceThreshold`, `faceFfmpeg`, `faceRecognition`, or the reference sources discard all face windows; requesting again queues them anew. The actual execution is described in [Architecture](Architektur.en.md#local-face-recognition); setup and operation in the [face recognition guide](Gesichter.en.md).

## Face references (since 0.4.0.0)

Reference images are the templates for local face matching. The following routes manage them, require administrator rights (`RequiresElevation`), and return only metadata – no server paths, no image bytes, and no keys. Setup, rights, limitations, and operation in the dashboard are described in the [face recognition guide](Gesichter.en.md); the legal classification in the [TMDB guide](TMDB.en.md).

**Identities.** `tmdb:<personId>` (preferred when the Jellyfin person has a valid TMDB ID; additional TMDB persons also have this form), otherwise `jf:<32hex>` (Jellyfin person ID without hyphens) or `name:<32hex>` (stable hash of the normalized name). Hex characters are normalized to lowercase; `tmdb:` accepts only a positive integer with at most ten digits. Invalid identities result in 400.

### GET /SmartXRay/Items/{itemId}/References

Returns `FaceReferenceView` for the resolved version. 404 if the title cannot be resolved for the user.

```json
{
  "itemId": "0123456789abcdef0123456789abcdef",
  "jellyfinEnabled": true,
  "tmdbEnabled": false,
  "tmdbPermitted": false,
  "tmdbConfigured": false,
  "maxReferencesPerActor": 8,
  "windows": {
    "pending": 1, "completed": 2, "withMatches": 1,
    "lastStartMs": 60000, "lastMatches": 1,
    "lastSource": "Lokaler Gesichtsabgleich · Trickplay",
    "lastOutcome": "matched", "lastReferenceCount": 4, "lastReferenceTotal": 6,
    "lastUsableFrames": 9, "lastFrameTotal": 12
  },
  "actors": [{
    "identity": "tmdb:12345",
    "name": "Beispiel Person",
    "role": "Beispielrolle",
    "key": "jf-…",
    "jellyfinId": "0123456789abcdef0123456789abcdef",
    "tmdbId": 12345,
    "inJellyfin": true,
    "inTmdb": true,
    "sources": ["jellyfin"],
    "references": [{
      "id": null,
      "source": "jellyfin",
      "rights": "library-origin-unverified",
      "bytes": 123456,
      "expires": null,
      "note": null
    }],
    "gaps": []
  }]
}
```

| Field | Meaning |
|---|---|
| `jellyfinEnabled` / `tmdbEnabled` | Stored settings `faceJellyfinReferences` and `faceTmdbReferences`, respectively. |
| `tmdbPermitted` | Only the environment self-attestation: `SMARTXRAY_TMDB_FACE_REFERENCES=1` is set. This is **not** proof of a written special agreement. |
| `tmdbConfigured` | A formally valid TMDB key is present (no live test). The complete TMDB reference gate exists only when `tmdbEnabled`, `tmdbPermitted`, and `tmdbConfigured` are all true. |
| `maxReferencesPerActor` | Fixed upper limit of 8 stored references per identity. |
| `windows` | Summary of the local 60-second windows of the version: `pending` (queued or running), `completed` (finished), `withMatches` (finished with at least one match). `lastStartMs` and `lastMatches` describe the most recently completed window (window start in ms, number of matches); `lastSource` names the image source if matches exist. For a completed window without matches, `lastSource` can therefore be `null` while `lastOutcome` and the reference counters are set. If `lastStartMs` is absent, no completed window exists yet. `lastOutcome` is a stable finding code of the last completed window, `lastReferenceCount`/`lastReferenceTotal` are the usable and intended reference images for matching, and `lastUsableFrames`/`lastFrameTotal` are the usable and examined observations reported by the run. In abort and special cases (e.g. `no_usable_references`, `cancelled`, `no_frames`), these counters are diagnostic values and may contain 0 or the total. All fields are metadata; no images, vectors, paths, or free text are delivered. |
| `actors[]` | Candidates of the version: local Jellyfin cast grouped by actor; additional TMDB persons from the display cache only while the TMDB display is active and the TMDB reference gate is fully open. `key` is the canonical key of the first credit, `jellyfinId` the person ID as 32 hex characters (or `null`), `tmdbId` the TMDB person ID (or `null`). `inJellyfin`/`inTmdb` indicate the origin. |
| `sources[]` | Usable sources of the actor, sorted by `operator`, `tmdb`, `jellyfin`, `jellyfin-cache`. |
| `references[]` | Only currently usable references (not expired, source active). `id` is the deletable reference ID for `operator` and `tmdb`; for `jellyfin` and `jellyfin-cache`, `id` is `null`. `rights` is `operator-confirmed`, `tmdb-written-permission-attested`, or `library-origin-unverified`; `expires` is a Unix timestamp in seconds or `null` (no expiration). Neither file names nor paths or bytes are output. |
| `gaps[]` | Only when **no** usable reference exists. `no_references` is always included. In addition, only the sources that could actually supply the actor are included: for local Jellyfin actors, a Jellyfin reason (`jellyfin_disabled`, `jellyfin_image_missing`); for actors with a TMDB ID, a TMDB reason (`tmdb_disabled`, `tmdb_permission`, `tmdb_key_missing`, `tmdb_not_fetched`, `tmdb_fetch_pending`, `tmdb_image_missing`). `tmdb_not_fetched` means no fetch attempt is recorded for this person. `tmdb_fetch_pending` means an attempt is recorded but the gallery is not yet fully usable (e.g. partial fetch, active cooldown, or no image stored). `tmdb_image_missing` means the last gallery listing returned no valid profiles (empty or 404 gallery). A pure additional TMDB person never reports a Jellyfin reason; a local actor without a TMDB ID reports no TMDB reason. |

The route is not free of side effects: when the `faceJellyfinReferences` source is enabled, missing Jellyfin/legacy cache images are localized as needed and stored as managed references (see below). If new references are adopted or an expired or damaged reference is removed, completed face windows are discarded (queued and running ones remain). If the TMDB **display** is also active and a key is present, the route first updates the display cache of the credits for the title (`Tmdb.EnsureAsync`); this may perform a display request to `api.themoviedb.org`. TMDB **reference images** are never loaded by this route.

**Finding codes in `windows.lastOutcome`.** `matched` (at least one confirmed match), `no_confirmation` (usable observations exist, but no two confirming ones within 0.5–12 s), `few_observations` (fewer than two usable observations), `no_usable_references` (no reference image was usable for the worker, e.g. group photo or face too small), `no_references` (no usable reference), `no_frames` (no usable Trickplay images and FFmpeg inactive or without an image), `cancelled` (run aborted by a configuration change). The findings are diagnostic hints, not a statement about presence; `matched` remains an estimate. A small diagnostic JSON with these counters is stored per window; images, embeddings, paths, and free text are not stored.

### POST /SmartXRay/References/{identity}

Uploads an operator reference. The request body is `FaceUpload` (JSON, request limit 12 MiB so that Base64 and framing fit):

```json
{"name": "Beispiel Person", "note": "eigenes Porträt, Rechte geprüft", "image": "<Base64>", "rightsConfirmed": true}
```

- `rightsConfirmed` must be `true`; without confirmation, nothing is stored.
- `name` is a required text, `note` optional (at most 300 characters). `image` is Base64 of a JPEG, PNG, or WebP up to **8 MiB**; the format is detected from the file content.
- At most **8** valid references are stored per identity. An already stored reference counts; expired references are cleaned up beforehand. The same image content from the same source is not stored twice; the route then responds with 204 and the existing entry.
- The file is stored atomically under `<DataPath>/smart-xray/references/` with a random name. After storing a new image, **all** face windows – including queued and running ones – are discarded and views are invalidated so that a running window does not finish with references that have just been revoked. With a duplicate without a new row, this does not happen.

| Status | Result |
|---|---|
| 204 | Stored (or identical content from the same source already exists). |
| 400 | Identity, name, note, or image invalid, or `rightsConfirmed` missing. |
| 401 / 403 | Not signed in or no administrator rights, respectively. |
| 404 | `jf:` identity does not refer to an existing Jellyfin person. |
| 409 | Limit of 8 references reached. |
| 413 | Image larger than 8 MiB. |

### DELETE /SmartXRay/References/{identity}/{id}

Deletes a stored reference from the `operator` or `tmdb` sources together with the managed file and responds with 204. Afterward, **all** face windows – including queued and running ones – are discarded and views are invalidated. When a TMDB reference is deleted, the stored fetch state of that identity is also cleared so that it is considered again on the next fetch. `jellyfin` and `jellyfin-cache` references are read-only; for them and for unknown IDs, the route responds with 404. References of other identities cannot be reached. In the dashboard, **Löschen** (Delete) is visible only for references listed as usable; after the TMDB self-attestation is revoked, stored TMDB references disappear from `references[]` and the **Alle TMDB-Referenzen löschen** (Delete all TMDB references) button or the batch route below takes over the cleanup.

### POST /SmartXRay/Items/{itemId}/References/Tmdb

Loads missing or incomplete TMDB reference images for candidates of the version. The route is effective only when `faceTmdbReferences` is enabled, `SMARTXRAY_TMDB_FACE_REFERENCES=1` is set, and a formally valid TMDB key is present. If a prerequisite is missing, it responds with **409** and sends **no HTTP** to TMDB. 404 if the version cannot be resolved.

- If the TMDB **display** is additionally active and configured, the display cache of the credits is updated beforehand so that additional TMDB persons are known as candidates. This is a display request, not a reference image request. Additional TMDB persons become candidates only while the display **and** the face gate are fully open; local Jellyfin actors with a TMDB ID remain candidates regardless of the display.
- Per call, at most **16** candidates with a TMDB ID are contacted that have fewer than 8 references and fewer than 6 valid TMDB references. Candidates without a usable reference come first; after that, missing fetch attempts precede already attempted ones, local cast precedes additional TMDB persons, and older attempts come last. Candidates skipped because of a cooldown are not permanently dropped but are counted in `waiting`.
- Per person, the profile paths are read via `GET https://api.themoviedb.org/3/person/{personId}/images` and up to **6** images are loaded from `https://image.tmdb.org/t/p/h632/…`. Each person has a budget of 30 seconds, each call an overall budget of 60 seconds, and each image 10 seconds; the listing response is limited to 256 KiB, each image to 8 MiB. Only valid JPEG/PNG/WebP are stored; profile paths are restricted to the fixed pattern and the fixed host.
- **Image selection.** The profile metadata from the listing response is evaluated: images below 100 px (where width/height are given) are discarded; higher-rated and portrait-oriented images come first. Up to 6 images are selected; the stored image format is `h632`. If metadata is missing, the listing order remains authoritative.
- **Fetch state and retries.** The table `face_reference_fetches` stores per identity the attempts, last attempt, retry time, number of valid TMDB profiles, and last stored images – no keys, images, or paths. Empty or 404 galleries wait **24 hours**; incomplete image downloads are topped up **1 hour** later and are not treated as finished until then. Transport, rate-limit, or authentication errors abort the run instead of contacting the remaining candidates with the same error. A partial fetch remains known through `profiles` and is completed after the cooldown.
- The stored references have the source `tmdb`, the rights `tmdb-written-permission-attested` (self-attestation, unverified), and expire **150 days** after storage. They are kept in the same reference store as operator uploads but separate from the TMDB display cache; display portraits are never read as references, and TMDB references are never used as display portraits.
- **Response 200:** `{"saved": 3, "skipped": 12, "contacted": 4, "waiting": 2, "retryAfterSeconds": 901}`. `saved` counts newly stored reference images. `skipped` counts the candidates considered in the call (contacted or beyond the limit of 16) for which no new image was stored; candidates in a cooldown are not included, they are counted in `waiting`. `contacted` counts the persons actually contacted in this call (including those without a new image). `waiting` counts candidates not contacted because of a cooldown or for which this call set such a cooldown. `retryAfterSeconds` names the earliest retry in seconds (0 if no lock exists).
- **Key and auth lock.** 401/403 from TMDB lock the key source for 24 hours; display and reference retrieval share this lock. For this purpose, the `__auth__` row stores a hash of the source label and key, not plaintext and not just the source. A corrected key is tried immediately after a restart instead of waiting out the old lock; a successful fetch clears the lock. A 401/403 does not add a per-person cooldown. Other errors are caught; only the error type is logged (no URL, no key, no path). If at least one image was stored, **all** face windows – including queued and running ones – are discarded and views are invalidated.

### POST /SmartXRay/References/Reset

Discards **all** face windows – including queued and running ones – (204). References and settings are preserved. The views are invalidated. A running window can no longer complete its result. Corresponds to the dashboard button **Gesichtsergebnisse verwerfen** (Discard face results).

### POST /SmartXRay/References/Tmdb/Delete

Deletes **all** stored TMDB references (rows with `source='tmdb'` in `face_references`) together with their managed files, empties the `face_reference_fetches` table, and responds with 200 `{"deleted": n}`. Afterward, all face windows – including queued and running ones – are discarded and views are invalidated. Operator, Jellyfin, and legacy cache references remain untouched. In the dashboard, this corresponds to the **Alle TMDB-Referenzen löschen** button in the **Gesichtsreferenzen** (Face references) section. It can be used independently of the TMDB self-attestation (only a title selection is required), asks for confirmation, and then reloads the list and statistics. After a revocation of `SMARTXRAY_TMDB_FACE_REFERENCES`, TMDB references are no longer usable and no longer appear in `references[]`; individual deletion in the dashboard is then not possible, but the batch button, this route, or SQL with the service stopped is. **This route is not sufficient for a revocation or unclear provenance:** it removes only rows with `source='tmdb'`; TMDB content can also be present in admin uploads, Jellyfin images, and legacy cache copies. In that case, all references including files and backups must be deleted; see the [TMDB guide](TMDB.en.md#deletion-and-rollback).

## TMDB display (optional)

If `tmdb` is enabled and a valid key is present server-side, the display can be supplemented with cast information and portraits from TMDB. The display feature is off by default and serves exclusively for display; it provides no scene times or voice roles. TMDB display data is not written to `media.credits` or `Media.Cast`. The optional TMDB **face reference source** is separate from this and additionally requires `faceTmdbReferences`, the environment self-attestation `SMARTXRAY_TMDB_FACE_REFERENCES=1`, and an express written special agreement with TMDB outside the standard API terms (the software does not verify it); see [face references](#face-references-since-0400) and the [TMDB guide](TMDB.en.md). Display portraits and the display cache are never used as a face reference. Additional TMDB persons from the display cache become face candidates only while the TMDB display is active **and** the TMDB reference gate is fully open; without either, they remain display-only. Details and the obligations from the TMDB API terms are in the [TMDB guide](TMDB.en.md).

Additional entries appear in the general cast when no scene entry is active at the requested position. They have a key `tm-<tmdbPersonId>-<roleHash>`, `imageId: null`, `characterImageId: "tmdb"`, no voices, and no appearance times. There is at most one entry per TMDB person, at most 100 in total. Local Jellyfin credits and timeline credits take precedence; an already existing name is not supplemented with a TMDB portrait. With active scene entries, the response as before contains only the scene members.

`tmdb` is `true` when the currently delivered entry list contains at least one additional TMDB entry; otherwise `false`. The player display uses this field for the attribution notice. An additional entry receives its image via `GET /SmartXRay/Items/{itemId}/Characters/{key}/Image`. The route checks sign-in and access to the version and downloads a missing TMDB portrait server-side only when needed. The client receives no TMDB image URL. If the image is missing or an error occurs, the route responds with 404. For local entries, the previous behavior remains.

TMDB uses the existing background jobs and has no queue of its own and no library scan. A retrieval is triggered for movies and episodes when a normal job runs for an open or played title. The keys are never output via settings, API responses, or logs. Enabling or saving the settings resets an existing 401/403 lock and invalidates the views. Cached TMDB display data is no longer used after 180 days and is removed at the next cleanup. Display and the optional reference retrieval share a 401/403 lock of the key source (24 hours). From `tmdb_cache`, the reference retrieval uses only the shared `__auth__` lock row; display credits and display portrait status are neither read nor modified by it. [Cache and error handling](TMDB.en.md#cache-retention-periods-and-cleanup)

## Import and corrections

`POST /SmartXRay/Items/{itemId}/Import` accepts a JSON body of at most 4 MiB, without multipart. By importing, administrators confirm that the data is released for this version and correctly assigned. A successful replacement is atomic. A later change to a sidecar file does not take precedence over a direct administrator import.

| Status | Result |
|---|---|
| 204 | Imported directly |
| 202 | Image matching queued. Only confirmed intervals become visible after completion. |
| 400 | Invalid structure, ID, timing, or missing anchors |
| 409 | Required local analysis off or file changed during the request |
| 413 | Request too large; can also come back as 400 with a limited stream |

**Custom format** `smart-xray/1`

| Field | Content |
|---|---|
| `format`, `edition`, `durationMs`, `source` | Fixed format identifier, unique designation of the reference version, duration greater than zero up to 48 hours, provenance |
| `mediaId` | Optional locally, required externally. Examples are `movie:tmdb:123`, `episode:imdb:tt789`, and `episode:tvdb:456`. Must match the IDs of the file. Do not use a series ID as an episode ID. |
| `people` | 1 to 1,000 entries with `key`, `name`, optional `role`, `voices`, `characterImage`, and the additive fields `characterId`, `actorId`, `assignment`, `characterAliases`, `masked`, and `twinGroup`. Keys must be unique per document and consist of 1 to 80 ASCII letters, digits, hyphens, or underscores. The `jf-` prefix is reserved. No freely selectable image URL. |
| `characters` | Optional, up to 2,000 character records with `id`, `name`, optional `aliases` (up to 20), `masked`, `twinGroup`, and `image`. IDs follow the role-key rules. |
| `voices` | Up to 80 entries per role with `language`, `name`, `original` as an explicit Boolean, and `source`. Multiple original voices and multiple dub voices per normalized language are allowed when they are distinct claims. |
| `scenes` | Up to 50,000 attested appearances, including overlapping ones. `startMs`, `endMs`, `key` of a person, `confidence` from 0 to 1, optionally a custom `source`. Empty ranges remain unknown. At most 256 simultaneously active entries, at most 500,000 accumulated active entries across all interval boundaries. |
| `requireSync`, `anchors` | Set to `true` for deviating or uncertain versions. For a deviation over 250 ms or a central import, matching is mandatory. Then at least three ascending anchors, at most 20,000 with `atMs` and a 16-character hexadecimal `hash`. [Algorithm and CLI](Analyse.en.md) |
| `license` | Required for central provenance. The information documents the permitted use. The rights review lies with the operator. |

Version 1 of the existing Jellyfin X-Ray result document is recognized via `clusters`. Required are, among others, `version=1`, `duration` in seconds, and `media.size` as well as `media.modifiedUtc` in UTC with an exact match. Known persons and appearance intervals including confidence are adopted. The smoothed REST response of the other plugin and its binary progress files are not import formats. Without a matching file version, legacy data is rejected.

`POST /SmartXRay/Items/{itemId}/Voice` stores a correction and returns 204. Unknown role or invalid input results in 400. Example

```json
{"key":"mira","language":"it","name":"Lia Neve","original":false}
```

An empty name removes the corresponding manual entry. The correction replaces the “original” slot or the “dub voice for this language” slot with one manual voice; further imported voices in that slot are hidden for display and reappear after removal. Language codes such as `de-DE`, `deu`, and `ger` are mapped to `de`. Regional variants and multiple dubbing studios for the same language remain undistinguished. Multiple original and dub voices are imported through `people[].voices`, not through this single correction.

## Administration

`GET /SmartXRay/Admin` returns `settings`, `libraries` as a list of `id` and `name`, `stats`, `tmdb` as an object with `ready` and `keySource`, and, since 0.4.0.0, `faceReferences`. `hits` and `misses` count accesses to already prepared views since server start. `titles`, `withScenes`, `missing`, and `pending` count captured versions, versions with stored appearances or stored face results, the difference, and open work. `pending` is the sum of open normal jobs and queued face windows. `bytes` includes SQLite plus journal files. `workingSetMb` and `cpuSeconds` relate to the entire Jellyfin process without FFmpeg and worker child processes. `activeStreams` counts active, unpaused sessions. `remoteReady` checks only the presence of a syntactically valid URL and a token.

For face recognition, `faceReady` reports whether the worker script, Python interpreter, and both model files are present. This is not a statement about successful model initialization or inference. `faceWindows` counts completed 60-second windows, `faceMatches` the appearance intervals stored in them. A checked window without matches counts toward `faceWindows`, not `faceMatches`.

For TMDB, `tmdb.ready` reports whether a formally valid key is present and currently not marked as rejected; this is not a live test. `tmdb.keySource` is `missing`, `environment`, `jellyfin-plugin`, or `invalid`. The status values are independent of `settings.tmdb`; only activation permits retrievals and display. The key is not output. [Key sources and status](TMDB.en.md#key-sources-and-status)

`faceReferences` has three fields: `tmdbPermitted` (only the environment self-attestation `SMARTXRAY_TMDB_FACE_REFERENCES=1`), `tmdbConfigured` (formally valid TMDB key present), and `maxPerActor` (8). `tmdbPermitted` is not proof of a written special TMDB agreement. The full reference gate exists only when `settings.faceTmdbReferences` is also true, and additional TMDB candidates additionally require the TMDB display to be active. The title-specific reference view (`GET /SmartXRay/Items/{itemId}/References`) additionally contains `windows` with the latest finding; see [face references](#face-references-since-0400).

`POST /SmartXRay/Admin` replaces the settings with the complete `settings` object, without an outer wrapper. 204 on success, 400 on invalid values. Default values

```json
{
  "enabled": true, "libraryIds": [], "sidecars": true, "remote": false,
  "tmdb": false, "localAnalysis": false, "faceRecognition": false, "faceFfmpeg": false,
  "faceJellyfinReferences": true, "faceTmdbReferences": false,
  "faceThreshold": 0.55, "faceRamMb": 512,
  "cpuThreads": 1, "ramMb": 256, "hardware": false,
  "gpuIndex": 0, "dutyPercent": 60, "throttle": true,
  "minConfidence": 0.85, "requestsPerMinute": 6
}
```

An empty list enables all libraries. Otherwise, send only GUIDs of the selected libraries. Limits are 1–8 threads, 64–2,048 MiB, GPU index 0–7, 10–100% active FFmpeg time, reliability 0.50–1.00, 1–60 central requests per minute, a face threshold of 0.50–0.85, and 256–2,048 MiB for the face worker. `faceRamMb` limits the Python worker and the decoded Trickplay sheet, not the entire Jellyfin process. `faceThreshold` is a cosine threshold and not a percentage of recognition confidence.

Local face recognition is off by default. `faceRecognition=false` removes **all** face windows (including completed ones) and no longer delivers stored estimates; after re-enabling, windows must be checked again. References are preserved. `faceFfmpeg` is effective only when face recognition is active. `tmdb=false` stops new TMDB display retrievals, hides stored additional TMDB entries, and discards completed windows containing `tm-` extras; the data remains in the cache until cleanup. Local Jellyfin actors with a TMDB ID remain usable as candidates and for references.

`faceJellyfinReferences` (default `true`) and `faceTmdbReferences` (default `false`) control the reference sources for face matching. `faceJellyfinReferences=false` makes Jellyfin and legacy cache references ineffective for matching; copies already stored remain on disk. `faceTmdbReferences=true` remains ineffective without `SMARTXRAY_TMDB_FACE_REFERENCES=1` and without a key; without the complete gate, no TMDB reference images are loaded and no additional TMDB persons become face candidates. Changes to `faceRecognition`, `faceFfmpeg`, `faceThreshold`, `faceJellyfinReferences`, or `faceTmdbReferences` discard **all** face windows – including queued and running ones – and invalidate views so that revoked or changed references do not leave old positive estimates standing. At startup, the service additionally removes completed windows with matches that depended on a disabled source; legacy rows without provenance are then removed conservatively if at least one source is disabled. Cleanup works at window level: other matches in the same window are discarded as well. Revoking the environment self-attestation takes effect only after a restart. Every save of the settings resets a TMDB 401/403 lock and invalidates the prepared views. Switching off a source stops new retrievals. Locally stored assignments (timelines, voice corrections) remain usable.

The separate [catalog API](Dienst.en.md) has its own individual tokens and no access to Jellyfin. A catalog token cannot authenticate any of these plugin endpoints.
