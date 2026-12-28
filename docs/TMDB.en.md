**English** · [Deutsch](TMDB.md) · [Back to README](../README.md)

> The Smart X-Ray interface is currently in German. UI labels are quoted in German with English glosses in parentheses.

# TMDB cast and portraits (display and optional face references)

Since 0.3.0.0, Smart X-Ray can optionally supplement missing cast information and portraits for movies and series episodes from TMDB. The feature is **off by default**, requires a TMDB key provided by the operator, and is intended for display: it supplies no scene times.

Since 0.4.0.0, there is additionally a **separate option, off by default**, to use TMDB person images as references for local face recognition. The TMDB API terms prohibit in §1.C the use of TMDB content in connection with ML/AI and provide no standard permission for it. The source is therefore permitted only under an **express written special agreement with TMDB outside the standard API terms**. The software does not verify such an agreement; the server environment variable `SMARTXRAY_TMDB_FACE_REFERENCES=1` is only the operator's **self-attestation**. Without the self-attestation set, the TMDB reference source has no technical effect; the TMDB display remains independent of it.

The supplementation is a display aid, not a verified scene mapping. Whether and how TMDB data is used is decided by the operator after their own review of the [TMDB API Terms of Use](https://www.themoviedb.org/api-terms-of-use). This documentation is not legal advice.

## Purpose and limits of the display

- **Supplements cast.** For movies, the movie credits are queried; for episodes, the credits of the specific season and episode (each `cast` and `guest_stars`). Series-wide aggregates and search or find endpoints are not used.
- **Only missing persons.** Additional entries are created only if the normalized name does not already occur in the local Jellyfin cast or in an imported timeline. An existing entry is not supplemented with a TMDB image. If the normalized name and the role are the same, or if there is a key conflict, the TMDB entry is omitted.
- **One entry per person, at most 100.** Duplicate TMDB person IDs are merged. A single response contains at most 100 additional entries. Invalid names, roles, profiles, or order values are discarded.
- **Only in the view layer.** TMDB display data is added only when the display view is built. `Media.Cast` remains the local Jellyfin cast; `media.credits` in SQLite is not changed. The additional entries have the key `tm-<tmdbPersonId>-<roleHash>`, `imageId: null`, and `characterImageId: "tmdb"`.
- **No scene times.** TMDB supplies only cast, roles, and relative profile paths. Scenes come from imported timelines; appearance times may also come from local face recognition. Voices and language roles come exclusively from imported timelines or manual corrections. TMDB does not improve scene accuracy.
- **Display portraits never as references.** The TMDB display portraits (`w185` under `<DataPath>/smart-xray/tmdb/portraits/`) and the credits in `tmdb_cache` are **not** used as face references, as a basis for embeddings, or as a replacement for local portraits. Face references have their own store, populated only on explicit admin request (see below).
- **TMDB supplies no face references to the display.** The optional TMDB reference source (below) is not part of the display and changes neither `Media.Cast` nor display portraits. TMDB additional persons can appear as estimated face matches; this is separate from display enrichment.
- **No full scan.** There is no TMDB-specific queue and no library scan. Existing worker jobs call TMDB for opened or played titles; see [When TMDB is queried](#when-tmdb-is-queried).

## Separation of display and face references

The two TMDB paths are separate both technically and in terms of data protection law:

| Feature | TMDB display (since 0.3.0.0) | TMDB face references (0.4.0.0) |
|---|---|---|
| Purpose | Display cast, roles, and portraits | Reference images for local face matching |
| Switch | `Tmdb` (default off) + key | `FaceTmdbReferences` (default off) + `SMARTXRAY_TMDB_FACE_REFERENCES=1` + key + express written special agreement outside the standard terms (software does not verify it; environment variable = self-attestation) |
| Query | Credits of the movie/episode; portrait `w185` on demand | Person images of the person (`/person/{id}/images`), images in `h632` |
| Trigger | on demand via existing background jobs when opening/playing/importing | exclusively an explicit admin request in the dashboard; no automatic retrieval during analysis |
| Storage | Table `tmdb_cache`; portraits under `<DataPath>/smart-xray/tmdb/portraits/` | Table `face_references`; images under `<DataPath>/smart-xray/references/` |
| Retention | Fresh for 30 days, stale for up to 180 days, then cleaned up | 150 days, after which no longer used and cleaned up |
| Scope | up to 100 additional persons; max. 2 MiB per portrait | max. 6 images per person; max. 16 persons per call; 30 s per person, 60 s total budget per call; max. 8 references per identity; fetch state with rotation, 24 h/1 h cooldown, and top-up |
| Access to the other path | never reads or writes `face_references` or `references/` | The reference retrieval reads and writes no display credits and no display portrait status; from `tmdb_cache` it uses only the shared `__auth__` lock row. Display portraits are never copied. Candidate resolution reads cached display credits only while the TMDB display is active and the face gate is fully open (no HTTP; see below) |
| Rights | TMDB terms, attribution; commercial use only with an agreement | additionally an express written special agreement outside the standard API terms for biometric matching; software does not verify it; proof held by the operator |

**Shared** are only the TMDB key resolution and the 24-hour lock after a 401/403 response: if TMDB rejects the key, the lock applies to further TMDB retrievals on both paths. The display and reference data themselves remain separate.

**Candidate formation only with an active display and a fully open face gate:** Face recognition reads the already cached display credits (names, roles, TMDB person IDs) to include TMDB additional persons as candidates only when **both** conditions hold: the TMDB display is active (`Tmdb=true`), and the TMDB reference source is fully open (setting `FaceTmdbReferences=true`, environment self-attestation `SMARTXRAY_TMDB_FACE_REFERENCES=1`, and an available key). If either is missing, TMDB extras remain display-only and do not enter the face recognition path; local Jellyfin actors with a TMDB ID remain normal local candidates and can still receive references even when the display is off. Display portraits are never copied into face recognition, and candidate formation does not trigger a TMDB retrieval. The special agreement should explicitly include the use of TMDB credits as candidates. Switching the display off discards completed windows containing `tm-` extras; at startup the same happens if the display or gate is not fully open. When the TMDB display is active, the route `GET /SmartXRay/Items/{itemId}/References` first updates the display credits so that TMDB additional persons appear in the dashboard.

## Legal limits and attribution

The [TMDB API Terms of Use](https://www.themoviedb.org/api-terms-of-use) (last updated October 20, 2023) prohibit in §1.C using the TMDB APIs or TMDB content “in connection with, including for training, a machine learning (ML) or artificial intelligence (AI) based Application”; they provide **no standard permission** for this. §1.A makes clear that TMDB reserves use for ML/AI. The clause is not limited to training: even the use of TMDB images as a reference for an ML face model falls under it according to the wording. Smart X-Ray therefore uses TMDB data for the display; the separate reference source is off by default. It is permitted only under an express written special agreement with TMDB outside the standard API terms and is neither approved nor verified by the software. No TMDB data is used to train or validate models.

**Special agreement outside the standard terms.** The terms explicitly mention a written agreement only for commercial use (§2.A); there is no standard permission or publicly documented procedure for ML/AI. The operator must obtain and retain an express written special agreement with TMDB for biometric matching. The environment variable `SMARTXRAY_TMDB_FACE_REFERENCES=1` is only a self-attestation; the plugin cannot verify the agreement. Without a special agreement, the reference source is not permitted; technically it has no effect as long as the self-attestation is missing. Public forum answers from TMDB about deterministic recommendations or text embeddings for search are not a permission for face recognition; no general exception for face recognition with TMDB portraits has been published.

**Derivatives and embeddings.** According to its wording, §1.C also prohibits derivatives and derived works of TMDB content. Whether embeddings, face crops, or similar derived uses would be permissible is unclear; this documentation makes no statement on it. Smart X-Ray stores no embedding vectors and no face crops in the database; that does not resolve the uncertainty about a possible derived use. A special agreement would have to clarify this point expressly.

**Attribution and branding.** The API terms (§3) require the use of the TMDB logo and the following mandatory text:

> This program uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.

The [Developer FAQ](https://developer.themoviedb.org/docs/faq) additionally requires attribution in an “About” or “Credits” section and gives a shorter, different wording (“This product uses the TMDB API but is not endorsed or certified by TMDB.”). Smart X-Ray uses the wording of the API terms.

Smart X-Ray shows the TMDB logo and the mandatory text in the dashboard under **Quellen und Lizenzen** (Sources and licenses); for TMDB content in the player, a compact TMDB logo with an info control appears. That control expands the mandatory English text and the German notice “Besetzung und Bilder teilweise von TMDB. Nicht von TMDB unterstützt oder zertifiziert.” (Cast and images partly from TMDB. Not endorsed or certified by TMDB.) The logo is taken unchanged from the official [TMDB Logos & Attribution](https://www.themoviedb.org/about/logos-attribution), is less prominent than the Smart X-Ray branding, and links to <https://www.themoviedb.org>. It must not be recolored, distorted, mirrored, or rotated. Attribution is mandatory regardless of whether only the display or additionally the face references are used.

**Permanent visibility and API clients.** Attribution must be permanently visible. In Smart X-Ray, the complete mandatory text is permanently visible **in the admin area**; for TMDB content, the player additionally shows the TMDB logo and an info control that expands the mandatory text. Third-party clients do not receive it automatically. That remains a risk. API clients that display TMDB data must include the TMDB logo and mandatory text themselves in a permanently visible place and comply with the terms. The operator must not remove or obscure the attribution and must verify compliance for every client used. The compact presentation is not a legal approval.

**Image rights.** Attribution is not a statement about the rights to individual portraits or content. TMDB states that it claims no ownership of images or data and removes contested content under the DMCA process; the rights of photographers, agencies, and depicted persons must be checked separately.

Further obligations of the operator:

- **No commercial use without a separate agreement.** The API terms permit commercial use only with a separate written agreement with TMDB (§2.A). The operator must determine whether a use is commercial.
- **No ML/AI use and no derivatives.** §1.C prohibits use in connection with ML/AI, including training, and provides no standard permission for it; derivatives and derived works are also prohibited. For embeddings, excerpts, and similar derived uses, the legal situation is unclear. The operator may use TMDB data only under an express written special agreement for biometric matching; the software does not verify it.
- **Cache limit.** TMDB content may be stored for at most six months (§1.C). Smart X-Ray sets 180 days for the display cache and 150 days for TMDB face references.
- **Deletion after termination.** Under §1.D, upon termination/revocation of the license, the operator must immediately delete all TMDB content including caches. On revocation or **unclear provenance**, all references including files and backups must be deleted, not only rows with `source='tmdb'`; admin uploads, Jellyfin images, and legacy cache copies can also contain TMDB content. The plugin does not detect a termination automatically; see [Deletion and rollback](#deletion-and-rollback).
- **Privacy and personality rights.** §1.C prohibits use that violates the rights of persons. The processing of face images for matching can concern special categories of personal data (Art. 9 GDPR); see [the face recognition guide](Gesichter.en.md#load-privacy-and-security).
- **Other terms.** The complete terms, amendments, and TMDB’s privacy policy apply in addition. TMDB may change the terms at any time (§10.H).

**Candidate formation.** TMDB additional persons from the cached display credits are treated as face candidates only while the TMDB display is active and the face gate is fully open (setting + environment self-attestation + key). Without either, they remain display-only. The special agreement should explicitly include this scope – use of TMDB credits as face candidates. **Indirect origin:** TMDB portraits can also reach local matching via Jellyfin person images, the legacy cache, or admin uploads. The TMDB gates do not cover this path; that is not a circumvention but a remaining rights and contractual risk that the operator must review. This documentation is not legal advice. An overview of the requirements and open points is under [Compliance – quick overview](#compliance--quick-overview).

## Key sources and status

The key is resolved exclusively on the server side. The order is fixed:

1. `SMARTXRAY_TMDB_TOKEN`: TMDB v4 bearer token (length 20–2048, only ASCII letters, digits, `.`, `_`, `-`). Sent as `Authorization: Bearer …`.
2. `SMARTXRAY_TMDB_KEY`: TMDB v3 API key (exactly 32 hex characters). Appended as `api_key` to the TMDB request URL. That URL is sent to `api.themoviedb.org` and is not returned to the client; the plugin does not log it. Host or proxy logs may record URLs.
3. `<IApplicationPaths.PluginConfigurationsPath>/Jellyfin.Plugin.Tmdb.xml`, field `TmdbApiKey` (32 hex characters). The file is read only if it is a regular file, not a link, and at most 128 KiB in size; no DTDs or external entities are allowed. The key is not changed.
4. A hard-coded fallback key of the Jellyfin TMDB plugin is **deliberately not used**.

Only a formally valid key is accepted. If an environment variable is present but formally invalid, it is skipped and the next source is tried. The key does not appear in the plugin settings, in API responses, in logs, or in the SQLite database. Only the status, source name (`environment`, `jellyfin-plugin`), and timestamps are stored; the key value itself is not persisted. Since 0.4.1.0, the shared `__auth__` lock row stores a SHA-256 hash of source label and key, not plaintext; the hash is treated as server-internal metadata. Environment variables are re-read when the service restarts.

`GET /SmartXRay/Admin` additionally returns `tmdb: {"ready": bool, "keySource": …}`. `keySource` is `missing`, `environment`, `jellyfin-plugin`, or `invalid`. The administration page shows:

| Display | Meaning |
|---|---|
| **Aus** (Off) | `settings.tmdb` is off; no TMDB display data is added and no TMDB requests are triggered for the display. |
| **Bereit** (Ready) | A key is available and is not currently marked as rejected. This is not a live test: the key can still be rejected on the first request. |
| **Schlüssel fehlt** (Key missing) | The feature is enabled, but none of the three sources supplies a formally valid key. |
| **ungültig** (invalid) | TMDB rejected the key with 401/403; the source is locked for 24 hours. |

`ready` and `keySource` in the API object can report a key status even when the feature is off; for retrieval, `settings.tmdb` together with the key status is authoritative. A 401/403 lock applies for 24 hours **jointly** to the display and reference retrieval and is bound to the hash of source and key. A new key, a change of source, a successful retrieval, or **Einstellungen speichern** (Save settings) resets the lock. A corrected key is tried immediately after a restart instead of waiting out the old lock.

## Activating the TMDB display

1. Apply for your own TMDB key from the provider and review the API terms. The installer sets **no** TMDB key; at most, it checks read-only whether the Jellyfin TMDB configuration already contains an entry.
2. Set the key on the server side as described in [Key sources and status](#key-sources-and-status). The TMDb configuration page in Jellyfin 12.4.0 offers no key field; therefore, set the key via the service environment and restart Jellyfin (see the section “Setting the key on a native Ubuntu/systemd server” below). The XML source remains available as an alternative for manually maintained configurations.
3. In the dashboard under **Plugins → Smart X-Ray → Bibliotheken und Datenquellen** (Plugins → Smart X-Ray → Libraries and data sources), enable the desired library and check **TMDB-Besetzung und -Porträts ergänzen (nur Anzeige)** (Add TMDB cast and portraits [display only]). **Einstellungen speichern.**
4. **Statistik aktualisieren** (Refresh statistics) and check the **TMDB** row. The first access to a title or a playback triggers the on-demand request; the first retrieval can take until the next background run.
5. In the player, the supplementation appears with the compact TMDB logo and the info control for the attribution notice. For a pure TMDB display, neither face recognition nor a local FFmpeg program is required.

Saving the settings resets an existing 401/403 lock and invalidates prepared views. Switching the feature off stops new retrievals, hides stored TMDB additional entries, and discards completed windows containing `tm-` extras; the cache remains until cleanup or manual deletion. Local Jellyfin actors with a TMDB ID remain candidates and can receive references.

The TMDB **face reference source** is activated separately; the prerequisites are under [TMDB face references (0.4.0.0)](#tmdb-face-references-0400). In short: obtain and retain an express written special agreement with TMDB outside the standard API terms, enable `faceTmdbReferences`, set `SMARTXRAY_TMDB_FACE_REFERENCES=1` as self-attestation in the service environment, restart Jellyfin, and choose **TMDB-Referenzen laden** (Load TMDB references) in the **Gesichtsreferenzen** (Face references) area. The software does not verify the agreement; without the self-attestation set, the source has no effect.

### Setting the key on a native Ubuntu/systemd server

In Jellyfin 12.4.0 with the TMDb plugin 12.4.0.0, the TMDb configuration page contains no field for the API key. The built-in Jellyfin fallback is deliberately not used by Smart X-Ray. Therefore, set the key in the service environment. The following example creates an EnvironmentFile readable only by root and includes it via a separate systemd drop-in; the key does not appear in the shell history, in process arguments, or in the drop-in itself. The service name is `jellyfin`.

1. In the SSH session on the server, run this line by itself and enter the key without echo:

   ```bash
   read -rsp 'TMDB-v3-API-Key: ' K; echo
   ```

2. Then, in the same session, run the following block:

   ```bash
   sudo install -d -m 700 /etc/smart-xray
   printf 'SMARTXRAY_TMDB_KEY=%s\n' "$K" | sudo sh -c 'umask 077; cat > /etc/smart-xray/tmdb.env'
   unset K
   sudo install -d /etc/systemd/system/jellyfin.service.d
   printf '%s\n' '[Service]' 'EnvironmentFile=/etc/smart-xray/tmdb.env' | sudo tee /etc/systemd/system/jellyfin.service.d/smart-xray-tmdb.conf >/dev/null
   sudo systemctl daemon-reload
   sudo systemctl restart jellyfin
   ```

3. After the restart, use **Statistik aktualisieren** in the dashboard; **TMDB** should show **Bereit**. A key that does not consist of exactly 32 hex characters is not accepted as a v3 key. For a v4 bearer token, the variable is named `SMARTXRAY_TMDB_TOKEN`.

For TMDB face references, the permission self-attestation is added. Example of a separate drop-in readable only by root (the value `1` is not a secret, but the file should still not be readable by everyone):

```bash
sudo install -d -m 700 /etc/smart-xray
printf '%s\n' 'SMARTXRAY_TMDB_FACE_REFERENCES=1' | sudo sh -c 'umask 077; cat > /etc/smart-xray/tmdb-face-refs.env'
printf '%s\n' '[Service]' 'EnvironmentFile=/etc/smart-xray/tmdb-face-refs.env' | sudo tee /etc/systemd/system/jellyfin.service.d/smart-xray-tmdb-face-refs.conf >/dev/null
sudo systemctl daemon-reload
sudo systemctl restart jellyfin
```

Set this variable only if the express written special agreement with TMDB outside the standard API terms for biometric matching exists. It is a self-attestation, not proof; the standard terms provide no permission for ML/AI. To revoke it, remove the file or drop-in and restart Jellyfin. On startup, the service discards completed windows containing `tm-` extras and removes completed windows with matches that demonstrably used TMDB references; legacy rows without provenance are removed conservatively. Cleanup works at window level; local matches without a TMDB origin in other windows remain. In addition, **Gesichtsergebnisse verwerfen** (Discard face results) can be executed. On revocation or unclear provenance, all references including files and backups must be deleted; see [Deletion and rollback](#deletion-and-rollback).

## When TMDB is queried

TMDB uses the existing normal background jobs; there is no separate job or queue table.

- If `tmdb` is active and a key is available, a normal job is scheduled when a title is resolved for the following actions: playback start, playback progress, opening/retrieving the display route, scene import, or a face window request. As before, the job is also used for sidecar files, image matching, and the scene catalog.
- At the start of job processing, [Worker](../src/Worker.cs) calls `Tmdb.EnsureAsync` for the resolved movie or episode. TMDB errors are caught and do not abort the rest of the job.
- Merely opening the X-Ray display can therefore trigger a normal background job and, with the TMDB feature active, a retrieval. This does not trigger **face recognition**; [the face recognition guide](Gesichter.en.md) and [the API guide](API.en.md#local-face-recognition) continue to apply for that.
- There is no run over the entire library. Titles without a valid TMDB identifier, without movie/episode character, or with the feature switched off are not queried.
- The **TMDB reference retrieval** is separate from this: it runs only on explicit admin request (`POST /SmartXRay/Items/{itemId}/References/Tmdb`). Candidate formation from cached display credits does not trigger a TMDB retrieval. With the TMDB display active, `GET /SmartXRay/Items/{itemId}/References` and the reference retrieval can first update the display credits (`Tmdb.EnsureAsync`).

Movie request: `https://api.themoviedb.org/3/movie/{movieId}/credits`. Episode request: `https://api.themoviedb.org/3/tv/{seriesId}/season/{season}/episode/{episode}/credits`. The episode identifier is formed from the series’ TMDB ID and the season/episode number, never from an episode TMDB ID as the series ID. The TMDB identifier must come from the local Jellyfin provider IDs.

## Display merge and image endpoint

The display receives the additional entries only if the version has a valid TMDB identifier, the feature is active, and the cache contains valid credits.

- **General cast:** If no scene entry is active at the current position, local Jellyfin credits, timeline credits, and the still-missing TMDB persons are shown together. The TMDB additional entries carry `key` in the format `tm-<tmdbPersonId>-<roleHash>`, `role` from TMDB, `imageId: null`, and `characterImageId: "tmdb"`. They have no voices and no appearance times.
- **Scene active:** If at least one scene entry is active, the API, as before, returns only the members of that scene. TMDB additional persons then do not appear in this response.
- **`tmdb` flag:** `Result.tmdb` is `true` if the currently returned entry list contains at least one TMDB additional entry; otherwise `false`. The player shows the compact attribution mark only when `true`; the mandatory text is reachable through its info control and permanently in the admin area. An estimated face match for a TMDB additional person also sets `tmdb=true` and shows the mark.
- **Image route:** For TMDB additional entries, `characterImageId: "tmdb"` applies. The player loads the image via the same protected route as local character images: `GET /SmartXRay/Items/{itemId}/Characters/{key}/Image`. The route checks authentication, user access to the version, and whether the key is actually marked as a TMDB addition in the current view. Imported or already existing entries cannot misuse this path for TMDB.
- **Lazy download:** If the image is missing locally, the server downloads it on demand from `https://image.tmdb.org/t/p/w185/<profilePath>`, checks HTTPS, host, path, size (at most 2 MiB), and magic bytes (JPEG, PNG, or WebP), writes it atomically to `<DataPath>/smart-xray/tmdb/portraits/<personId>.jpg`, and serves it with the detected content type. After freshness expires, it is updated on the next demand. The TMDB image URL and the relative profile path are never sent to the client; the client receives only the plugin image route. On errors, the route responds with 404 unless a valid stored image exists; the other entries remain usable.
- **Local priority:** Local Jellyfin credits and timeline credits take precedence. TMDB changes neither their keys nor their images, roles, or voices.
- **Estimated matches:** TMDB additional persons appear only with a face match in the scene, not automatically as present. Such matches presuppose that the TMDB display was active and the face gate was fully open and that a usable reference was available (for TMDB additional persons, typically a TMDB reference). They are displayed as estimated matches with a TMDB notice. The API marks local face matches with `estimated: true`.

The complete response structure is in [the API guide](API.en.md#display).

## Cache, retention periods, and cleanup

The TMDB display enrichment extends SQLite additively with `tmdb_cache` (schema 3; overall schema since 0.4.1.0: 5, since 0.4.0.0: 4). The table has the keys `key` and stores `state`, `doc`, `fetched`, `nextAttempt`, and `attempts`. No scenes, appearance times, language roles, images, or key values are stored in the table. Display portraits are stored separately under `<DataPath>/smart-xray/tmdb/portraits/`. Overall schema 5 additionally comprises `face_reference_fetches` as well as `face_windows.ref_sources` and `face_windows.diag`; the 0.5.0.0 character extension raises the schema to 6 with the additive table `cast_edits` (see [Architecture](Architektur.en.md#sqlite-schema-6)).

- **Freshness 30 days.** Successfully retrieved credits are used for 30 days without a new retrieval. Afterwards, they are updated on the next demand.
- **Stale display up to 180 days.** If an update fails, a valid older state remains usable up to the hard limit of 180 days and continues to be displayed. For new views, it is no longer used from 180 days onward; the next cleanup removes it and invalidates the views.
- **Hard 180-day limit.** The `fetched` timestamp restarts with every successful retrieval. Older rows are removed during cleanup; the view ignores them even before that. The limit complies with the TMDB requirement of at most six months of cache duration.
- **Negative retention period 24 hours.** Responses with 404 or empty credits are stored negatively for 24 hours.
- **Cleanup.** At most every ten minutes, the background service checks whether rows and portrait files are older than 180 days and removes them. Cleanup runs independently of any currently active playback. It does not take place while the service is not running.
- **Views.** Successful retrievals, error statuses, and settings changes invalidate the affected views. The other caches (metadata, scene views) remain untouched.

A TMDB response is limited to 1 MiB; images to 2 MiB. For invalid or oversized responses, no content is stored. **TMDB face references** have their own storage and their own retention periods (150 days, see below); they are not covered by this cleanup but are cleaned up independently at startup and in the background service.

## Errors, retries, and status

- **Network, JSON, or format errors and general 5xx responses:** store an error status and lock the next attempt with increasing backoff (30 seconds, then doubling up to at most one hour). A still-valid cache remains usable.
- **HTTP 429 or 503:** honor `Retry-After`, limited to 30–3600 seconds. Without a usable header, one minute applies.
- **HTTP 404 or empty credits:** negative retention period of 24 hours.
- **HTTP 401 or 403:** mark the key source as invalid for 24 hours; during this time, no further TMDB retrievals with the same source are attempted. The lock is bound to the hash of source and key, so a corrected key is tried immediately after a restart. A new key, a change of source, a successful retrieval, or **Einstellungen speichern** resets the lock. The admin view then shows **ungültig**. The lock applies jointly to the display and reference retrieval.
- **Timeout:** Every request has a time limit of 10 seconds. Only the fixed HTTPS hosts `api.themoviedb.org` and `image.tmdb.org` are used; redirects and cookies are disabled.
- **Error isolation:** TMDB errors do not abort any scene, import, or face job. Logs state only the error type and no URL, key, or image paths.
- **Status:** **Bereit** is not a live test. Despite the status “Bereit”, a title can remain without supplementation because of a 404, an empty response, a network error, or a rejected key. Stored additional entries can continue to appear up to the hard limit even if a later update attempt fails.
- **Reference retrieval:** Each person has a budget of 30 seconds, each call an overall budget of 60 seconds, and each image 10 seconds. Empty or 404 galleries wait 24 hours; incomplete downloads are topped up after 1 hour and are not treated as finished until then. Transport, rate-limit, and auth errors abort the run; a 401/403 sets the shared 24-hour lock but no additional per-person cooldown. Errors per person or image are caught; stored images are retained. The response reports `saved`, `skipped`, `contacted`, `waiting`, and `retryAfterSeconds`; the administration shows “kontaktiert” (contacted) and “warten” (waiting). See [TMDB face references](#tmdb-face-references-0400).

## TMDB face references (0.4.0.0)

### Prerequisites

A TMDB retrieval for face references takes place only if **all** conditions are met:

1. **Express written special agreement.** The operator holds an express written special agreement with TMDB **outside the standard API terms** for biometric matching with TMDB person images and retains it. The standard terms prohibit ML/AI use and provide no standard permission for it; §1.C also prohibits derivatives, and the treatment of embeddings/excerpts is unclear. The software does not verify the agreement.
2. **Setting.** In the administration under **Lokale Gesichtserkennung** (Local face recognition), **TMDB-Porträts zusätzlich als Referenzen verwenden (Standard: aus)** (Use TMDB portraits additionally as references (default: off)) is enabled (`FaceTmdbReferences=true`).
3. **Environment self-attestation.** The server environment variable `SMARTXRAY_TMDB_FACE_REFERENCES` is set to `1` (only the exact value `1` counts; whitespace is ignored). This is the operator’s self-attestation.
4. **TMDB key.** A formally valid key is available as described in [Key sources and status](#key-sources-and-status) and is not locked as rejected.
5. **Face recognition and title.** Face recognition is enabled, the library is enabled, and the title is resolved.

If one condition is missing, the **TMDB-Referenzen laden** button is disabled and the administration states the reason. A `FaceTmdbReferences=true` without self-attestation has no effect. Conversely, the environment variable alone has no effect. The TMDB **display** is independent of all of this and requires neither the environment variable nor an open face gate; additional TMDB candidates additionally require the display to be active.

### Process and limits

- **Only on explicit admin request.** The retrieval takes place exclusively through **TMDB-Referenzen laden** in the dashboard (`POST /SmartXRay/Items/{itemId}/References/Tmdb`, with elevation). The worker and the analysis do not trigger a TMDB retrieval. If a prerequisite is missing, the route responds with 409 and sends no HTTP to TMDB. If all prerequisites are met, the route can first trigger the normal TMDB display enrichment (credits), provided the display is enabled; this is not a face reference retrieval. Candidates with a TMDB ID are local actors with a TMDB ID and – only while the display is active and the gate is fully open – TMDB additional persons from the display cache.
- **Endpoint and images.** `https://api.themoviedb.org/3/person/{personId}/images` is read; the images are loaded from `https://image.tmdb.org/t/p/h632/<Profilpfad>` (the profile path). The fixed hosts, HTTPS, checked profile paths, and the existing size and time limits apply (list at most 256 KiB, image at most 8 MiB, 10 s per image, 30 s per person, 60 s per call). Only JPEG, PNG, and WebP with matching magic bytes are stored. Profile metadata (width, height, rating, portrait orientation) is evaluated: images below 100 px (where metadata is available) are discarded; better-rated and portrait-oriented profiles come first. Up to **6** images in `h632` are selected.
- **Quantities and rotation.** Per person, at most **6** images are stored. Per call, at most **16** candidates with a TMDB ID are contacted that have fewer than 6 valid TMDB references and fewer than 8 references in total; first candidates without a usable reference, then those without an earlier attempt before already attempted ones, local cast before TMDB additional persons, and the older attempt last. Candidates not contacted because of a cooldown are counted in `waiting` and considered again on the next call. Fetch state is kept in `face_reference_fetches` (attempts, last attempt, retry time, number of valid profiles, last stored images; no keys, images, or paths). Empty or 404 galleries wait **24 hours**; incomplete image downloads are topped up **1 hour** later and are not treated as finished until then. Transport, rate-limit, and authentication errors abort the run instead of contacting up to 16 candidates with the same error. The response reports `saved`, `skipped`, `contacted`, `waiting`, and `retryAfterSeconds`; the administration shows “kontaktiert” (contacted) and “warten” (waiting). `skipped` counts the candidates considered in the call (contacted or beyond the limit of 16) for which no new image was stored; candidates in a cooldown are counted in `waiting`, and candidates without a TMDB ID or with a complete gallery are not part of the count.
- **Validity and cleanup.** TMDB references are valid for **150 days** from storage. Expired references are no longer used. Since 0.4.1.0, the service removes them together with their files from `face_references` and `references/` at startup and thereafter in the background service (throttled, about every ten minutes); if references were removed, all completed face windows are discarded. In addition, the next resolution cleans up. A renewed request can reload them while the special agreement remains valid; a partial fetch is topped up after the cooldown.
- **Storage and rights.** The images are stored with random names under `<DataPath>/smart-xray/references/`; the metadata in `face_references` with `source='tmdb'`, `rights='tmdb-written-permission-attested'`, and `expires`. The rights label is shown in the UI as “schriftliche TMDB-Freigabe – Selbstauskunft, ungeprüft” (written TMDB permission – self-attestation, unverified). The references count toward the limit of 8 references per identity and can be deleted individually in the dashboard; deleting a TMDB reference resets the fetch state of that identity.
- **No display effect.** TMDB reference images do not appear as display portraits. TMDB references are never written to `tmdb_cache` (except for the shared `__auth__` lock row) or `tmdb/portraits/`. An existing display portrait of the same person is not copied as a face reference.
- **Shared auth lock.** If TMDB rejects the key with 401/403, the key source is locked for 24 hours as with the display; the lock applies to both TMDB paths. For this purpose, the `__auth__` row in `tmdb_cache` stores a hash of source label and key, not plaintext; a corrected key is tried immediately after a restart. A 401/403 does not add a per-person cooldown. Display credits and display portrait status are not read or written by the reference retrieval. Other errors are caught; only the error type is logged (no URL, no key, no path).
- **After loading.** If new TMDB references are stored, **all** face windows – including scheduled and running ones – are discarded and views invalidated so that old or running estimates do not remain on a changed reference basis. Windows must be checked again.
- **Revocation of the self-attestation.** If `SMARTXRAY_TMDB_FACE_REFERENCES` is removed or the setting is switched off, the source has no effect. Switching the setting off discards all face windows. Removing the environment variable takes effect only after a restart; on startup, completed windows containing `tm-` extras are discarded and windows with matches that demonstrably used TMDB references are removed; legacy rows without provenance are removed conservatively. Cleanup works at window level; local matches without a TMDB origin in other windows remain. In addition, **Gesichtsergebnisse verwerfen** can be executed. On revocation or unclear provenance, **all** references including files and backups must be deleted, not only `source='tmdb'`; see [Deletion and rollback](#deletion-and-rollback).

### Setting and display in the administration

- **Switch:** **TMDB-Porträts zusätzlich als Referenzen verwenden (Standard: aus)**. Note: “Die TMDB-API-Bedingungen untersagen ML/KI-Nutzung und sehen dafür keine Standardfreigabe vor. Nur bei ausdrücklicher schriftlicher Sondervereinbarung mit TMDB außerhalb der Standardbedingungen und gesetzter Server-Umgebungsvariable SMARTXRAY_TMDB_FACE_REFERENCES=1. Die Software prüft die Vereinbarung nicht; die Variable ist nur die Selbstauskunft des Betreibers. Ohne beides bleibt die Quelle wirkungslos. Die TMDB-Anzeige bleibt davon unabhängig.” (The TMDB API terms prohibit ML/AI use and provide no standard permission for it. Only under an express written special agreement with TMDB outside the standard terms and with the server environment variable SMARTXRAY_TMDB_FACE_REFERENCES=1 set. The software does not verify the agreement; the variable is only the operator’s self-attestation. Without both, the source has no effect. The TMDB display remains independent of this.)
- **Overview:** The **Referenzquellen** (Reference sources) metric with “Jellyfin/Altbestand an · TMDB aus” (Jellyfin/legacy cache on · TMDB off), “… · TMDB wirkungslos (Selbstauskunft fehlt)” (… · TMDB ineffective (self-attestation missing)), or “… · TMDB wirkungslos (Schlüssel fehlt)” (… · TMDB ineffective (key missing)).
- **Per title:** In the **Gesichtsreferenzen** area, source status, **TMDB-Freigabe (Selbstauskunft)** (self-attestation: set/missing), key (Vorhanden/Fehlt – present/missing), per-actor sources, rights, expiry, and failure reasons are displayed. The rights label of a TMDB reference reads “schriftliche TMDB-Freigabe – Selbstauskunft, ungeprüft” (written TMDB permission – self-attestation, unverified). In addition, the `windows` object summarises face matching: window counters, latest finding (e.g. “Treffer bestätigt” [match confirmed], “zu wenige verwertbare Beobachtungen” [too few usable observations], “kein Referenzbild war für den Abgleich nutzbar” [no reference image was usable for matching]), usable/intended reference images, and usable/examined observations. Failure reasons: `tmdb_disabled`, `tmdb_permission`, `tmdb_key_missing`, `tmdb_not_fetched`, `tmdb_fetch_pending`, `tmdb_image_missing` (only if no usable reference is available); `tmdb_not_fetched` = no fetch attempt yet, `tmdb_fetch_pending` = fetch incomplete or deferred, `tmdb_image_missing` = last gallery had no valid profiles.
- **TMDB-only actors:** “Nur TMDB-Zusatzperson: Sie erscheint ausschließlich als geschätzter Treffer und nicht automatisch als anwesend.” (TMDB-only additional person: it appears exclusively as an estimated match and not automatically as present.)
- **Alle TMDB-Referenzen löschen** (Delete all TMDB references): The button in the **Gesichtsreferenzen** area can be used independently of the self-attestation, removes only TMDB references including their files, empties `face_reference_fetches`, and resets all face windows. Individual deletion is visible only for references listed as usable. On revocation or unclear provenance, this button is not sufficient because admin uploads, Jellyfin images, and the legacy cache can also contain TMDB content; in that case, all references including files and backups must be deleted.

### Compliance – quick overview

| Requirement | Implementation in Smart X-Ray 0.5.0.0 | Open point |
|---|---|---|
| ML/AI use prohibited by §1.C; no standard permission | TMDB reference source off by default; gate for reference retrieval and – only while the display is active – TMDB additional candidates; admin request only; separate storage; display portraits never used as reference images; no training/validation use | Written special agreement is confirmed only by self-attestation, not verified; interpretation of §1.C for inference; scope of the agreement (credits as candidates, cached copies); indirect origin via Jellyfin/legacy cache/uploads is not covered by the gates |
| Derivatives/embeddings (§1.C) | Embeddings and face crops are not persisted; no transfer of TMDB data to third parties | §1.C prohibits derivatives; whether embeddings, excerpts, or similar derived uses would be permissible is unclear; a special agreement would have to clarify this |
| Cache at most 6 months (§1.C) | 150 days for TMDB references; 180 days for display cache; expired references are not used and are cleaned up at startup and in the background (about every 10 min) | Backups can contain older copies; copies in Jellyfin images and the legacy cache are not managed by Smart X-Ray |
| Deletion after termination (§1.D) | Individual deletion; batch; automatic expiry cleanup | No automatic termination detection; complete deletion (incl. **all** references, files, display cache, backups) is the operator’s task; see below |
| Attribution (§3, FAQ) | Logo + mandatory text permanently in the dashboard under “Quellen und Lizenzen”; for TMDB content in the player, logo + info control that expands the mandatory text and German notice | FAQ and Terms wording differ; complete visible attribution in the admin area, collapsed by default in the player (risk); API clients must include logo/mandatory text themselves in a permanently visible place; operator must not remove attribution |
| No commercial use without an agreement (§2.A) | – | Operator obligation |
| Image rights | Provenance/rights are labeled | Operator obligation; the TMDB special agreement does not clarify copyright/personality rights |
| Indirect TMDB origin | Not covered by the gates; not a circumvention | Jellyfin images, the legacy cache, and admin uploads can contain TMDB content; the operator must review origin and rights |

## Privacy and backup

- **External retrieval.** With the display enabled, the title is sent to `api.themoviedb.org` as a TMDB movie or series/season/episode identifier; depending on the source, the key is transmitted to TMDB in the header or in the request URL. Portraits are loaded from `image.tmdb.org`. With the reference source enabled, the TMDB person ID is additionally sent to `api.themoviedb.org` and person photos are loaded from `image.tmdb.org`. User ID, playback time, Jellyfin session, media files, and face recognition results are not sent to TMDB in the process; the TMDB identifiers required for retrieval and the key leave the server. As with any external retrieval, TMDB sees the server IP and the identifiers requested.
- **No upload of TMDB data to the scene catalog.** TMDB retrievals and the optional scene catalog are separate. The scene catalog receives no TMDB credits or images.
- **Protection of the key.** Store the key only in the service environment or the Jellyfin TMDB plugin XML, not in command lines, browser settings, tickets, or logs. The plugin settings contain no key; the API returns only status and source name.
- **Cache and backup.** The display cache is in `<DataPath>/smart-xray/cache.db` (table `tmdb_cache`) and `<DataPath>/smart-xray/tmdb/portraits/`. TMDB face references are in `face_references` and `<DataPath>/smart-xray/references/`. Fetch state (`face_reference_fetches`) and provenance/finding (`face_windows.ref_sources`, `face_windows.diag`) are metadata without images, embeddings, paths, or keys; the `__auth__` row contains only a hash of source and key. All of them belong to the `smart-xray` data folder and therefore to a consistent backup with the server stopped. The TMDB display portraits are not identical to the face recognition reference store under `references/` or the legacy cache under `portraits/`.
- **Switching off.** Switch the feature off in the dashboard and save: no new TMDB retrievals, stored additional entries are no longer displayed, and completed windows containing `tm-` extras are discarded. The cache is retained for later reactivation until the retention period expires.

## Deletion and rollback

TMDB data exists in Smart X-Ray in at least three places; metadata is added:

1. **Display credits:** Table `tmdb_cache` in `<DataPath>/smart-xray/cache.db`.
2. **Display portraits:** `<DataPath>/smart-xray/tmdb/portraits/`.
3. **Face references (optional):** Rows with `source='tmdb'` in `face_references` and the associated files under `<DataPath>/smart-xray/references/` (identifiable by the metadata; the file names are random).
4. **Metadata:** `face_reference_fetches` (fetch state), `face_windows.ref_sources`/`diag` (provenance and finding), and the `__auth__` row in `tmdb_cache` (hash of source and key). They contain no images or key values.

**Deleting individual TMDB references:** Choose **Löschen** (Delete) for the person in the dashboard. The server removes the record and the managed file, resets the fetch state of the identity, and discards all face windows. The button is visible only as long as the TMDB reference is listed as usable. After the self-attestation is revoked, stored TMDB references no longer appear in the list; then **Alle TMDB-Referenzen löschen** is the way.

**Deleting all TMDB references (batch):** The dashboard button **Alle TMDB-Referenzen löschen** in the **Gesichtsreferenzen** area can be used independently of the TMDB self-attestation (only a title selection is required). After confirmation, it sends `POST /SmartXRay/References/Tmdb/Delete` (administrator rights), shows the number of removed references (`{"deleted": n}`), and reloads the list and statistics. The route removes all rows with `source='tmdb'` in `face_references` including their managed files, empties `face_reference_fetches`, and discards all face windows – including scheduled and running ones. Operator, Jellyfin, and legacy cache references remain untouched. It is suitable for cleanup after the self-attestation is revoked, **but not for a complete revocation or unclear provenance**: admin uploads, Jellyfin images, and legacy cache copies can also contain TMDB content. Alternatively, with the service stopped, run `DELETE FROM face_references WHERE source='tmdb'` and remove the associated files under `references/`.

**Discarding all references:** **Gesichtsergebnisse verwerfen** discards all face windows (including scheduled and running ones) and **no** references. For a complete deletion of all references (including operator, Jellyfin, and legacy cache copies), stop Jellyfin, remove `<DataPath>/smart-xray/references/`, and empty the `face_references` table; additionally empty `face_reference_fetches`. As long as the Jellyfin/legacy cache source is active, these sources are re-imported on the next demand. Switching face recognition off discards all face windows; references remain.

**Removing the display cache:** Switch the feature off, stop Jellyfin, remove `<DataPath>/smart-xray/tmdb/portraits/`, and delete the rows of the `tmdb_cache` table in `cache.db`. Deleting the entire `cache.db` also removes timelines, voice corrections, and face results and should only be done deliberately. The automatic 180-day run removes cache content even without manual intervention.

**Switching off an individual feature:** Switch the TMDB display off in the dashboard and save; no new display retrievals, stored additional entries are no longer displayed, and completed windows containing `tm-` extras are discarded. Remove the cache if needed as described above. For the reference source, switch `FaceTmdbReferences` off (discards all face windows) and remove `SMARTXRAY_TMDB_FACE_REFERENCES=1` from the service configuration; restart Jellyfin.

**Complete deletion after TMDB termination, revocation, or unclear provenance:** If TMDB terminates the license, the special agreement is revoked, or the origin of references is unclear, §1.D requires immediate deletion of all TMDB content including caches. Deleting only `source='tmdb'` is **not enough**: admin uploads, Jellyfin person images, and the legacy cache can also contain TMDB content. Then:

1. Switch face recognition and the TMDB display off in the dashboard; remove `SMARTXRAY_TMDB_FACE_REFERENCES=1` from the service configuration; restart Jellyfin.
2. Stop Jellyfin and back it up if necessary.
3. Remove **all** references: `DELETE FROM face_references;` and `DELETE FROM face_reference_fetches;` and all files under `<DataPath>/smart-xray/references/`. In addition, review and delete anything that can contain TMDB content: admin uploads, Jellyfin person images (Jellyfin image store), and the legacy cache `<DataPath>/smart-xray/portraits/` (originals; Smart X-Ray does not manage these stores). The source label in `face_references` does not prove origin.
4. Remove the display cache (`tmdb_cache`) and the display portraits (`tmdb/portraits/`). If the entire `cache.db` should not be deleted, run `DELETE FROM tmdb_cache;` specifically; this also removes the `__auth__` row and all display credits. Deleting the whole `cache.db` additionally removes timelines, voice corrections, and face results and should only be done deliberately.
5. Remove the TMDB key from the service environment or the TMDb plugin configuration and revoke it with the provider.
6. **Clean up backups:** Older backups of the data folder (including `cache.db`, `references/`, `portraits/`, and `tmdb/portraits/`) can contain TMDB content beyond the retention period. Adjust retention periods and the deletion policy for backups and remove all references there as well.
7. Check whether TMDB images originate in Jellyfin person images or in the legacy cache `smart-xray/portraits/` and must be deleted there. Smart X-Ray does not manage these stores; the copies under `references/` are removed as well.

The plugin does not automatically detect a termination or revocation. The 150-/180-day cleanup is not a response to a termination. Complete deletion is the operator’s task; these steps are technical instructions, not legal advice.
