**English** · [Deutsch](Änderungsbericht-0.4.0.0.md) · [Back to README](../README.md)

# Smart X-Ray 0.4.0.0 Change Report

**Version:** 0.4.0.0 (base 0.3.0.0) · **As of:** December 28, 2026

This report describes why 0.4.0.0 came to be, what changes compared with 0.3.0.0, which rights and provenance limits apply, and where the limits of the delivery lie. It is a technical and organizational classification, **not legal advice**. The legal assessment of reference images, TMDB use, and biometric processing remains the responsibility of the operator and, where applicable, qualified advisers.

## Summary

In twelve tested 60-second windows, 0.3.0.0 did not recognize any actors. The causes were not the threshold or the evidence rules but overly weak reference acquisition: Jellyfin person images were read only locally, actors with multiple credits for the same person were discarded, the worker used only one reference image per person, and additional portraits were not used as references.

0.4.0.0 therefore expands the reference side:

- Jellyfin person images are localized on demand with Jellyfin's `ConvertImageToLocal`; the existing legacy cache under `<DataPath>/smart-xray/portraits/` is adopted as a managed copy on first need. The originals remain untouched.
- Up to 8 reference images per actor can be stored and used in matching; per analysis, up to 64 reference images from up to 64 actors are permitted. Distribution is fair via round-robin.
- The worker takes the maximum of an actor's reference scores and computes the top-1 margin of 0.10 between actors. The threshold (default 0.55) and the evidence rules (two confirming observations 0.5–12 s apart, minimum distance 0.10) remain unchanged.
- In addition, administrators can upload and manage reference images with explicit rights confirmation.
- TMDB portraits can be used as an additional reference source – **off by default** and only if the server environment variable `SMARTXRAY_TMDB_FACE_REFERENCES=1` is additionally set and the operator confirms explicit written TMDB permission for biometric matching. Without both, there is no TMDB fetch for faces; TMDB additional persons remain display-only.
- For TMDB use, the TMDB logo and the required text are displayed in the dashboard under **Quellen und Lizenzen** (Sources and licenses) and in the player for TMDB content.

Deliberately **not** adopted were the original's automatic TMDB doubt query, GPU/cluster processing, the adoption of third-party data or models, and the use of the TMDB display cache as a reference. The project remains GPL-3.0-only. Original X-Ray served as a technical source of inspiration; no verbatim code adoption was found in the sample.

## Baseline and causes

The 0.3.0.0 reference acquisition had four weaknesses:

1. **Local portraits only.** Jellyfin often stores person images initially only as a remote link. The old code read only `PrimaryImagePath`; without a local file, there was no reference.
2. **Discarded actors with multiple credits.** Candidate creation discarded actors listed with more than one credit for the same person ID.
3. **Only one reference image per key.** Additional portraits of a person were not used, although multiple views can increase the match rate.
4. **Invisible rights and provenance.** TMDB additional persons were not face candidates; provenance, rights, and missing references were not visible in the administration.

The threshold and evidence rules were not the cause and were not lowered. The twelve windows from 0.3.0.0 are the documented baseline; a new accuracy measurement on real movies with 0.4.0.0 is not available.

## Changes in detail

### 1. Reference sources and rights

| Source | Default | Permission/requirement | Rights label | Expiry | Storage |
|---|---|---|---|---|---|
| `operator` (admin upload) | possible | `rightsConfirmed=true` on every upload; no upload without confirmation | `operator-confirmed` | no expiry | `<DataPath>/smart-xray/references/` (random name) + table `face_references` |
| `tmdb` | **off** | Setting `FaceTmdbReferences=true` **and** environment `SMARTXRAY_TMDB_FACE_REFERENCES=1` **and** TMDB key; additionally written TMDB permission of the operator (self-attestation) | `tmdb-written-permission-attested` | 150 days, after which no longer used and cleaned up | the same reference store, separate from the display cache |
| `jellyfin` (Jellyfin person image) | **on** | localized on demand with `ConvertImageToLocal`; can be disabled via `FaceJellyfinReferences` | `library-origin-unverified` | no expiry | on first need as a managed copy under `references/`; original in Jellyfin remains untouched |
| `jellyfin-cache` (legacy cache) | **on** | `<DataPath>/smart-xray/portraits/<personGuidN>.jpg`, read-only | `library-origin-unverified` | no expiry | on first need as a managed copy under `references/`; original remains untouched |

The `jellyfin`/`jellyfin-cache` sources are **not rights-cleared**: Jellyfin person images and the legacy cache may come from third-party sources, for example from a metadata plugin or from TMDB. Provenance is shown as "unverified"; the operator checks the rights before use and can disable the source. The default "on" preserves the previous behavior of 0.3.0.0 and is not a certification of harmlessness.

### 2. Localizing Jellyfin portraits and adopting the legacy cache

- If the Jellyfin person image is not yet local, it is fetched into the local Jellyfin image store via `ILibraryManager.ConvertImageToLocal` and adopted as a reference. This is the same mechanism that the original also uses.
- The legacy cache `<DataPath>/smart-xray/portraits/<personGuidN>.jpg` (person ID as 32 hex characters) is read but not refilled and not deleted by Smart X-Ray. Smart X-Ray creates a managed copy of it under `<DataPath>/smart-xray/references/` (source `jellyfin-cache`, not deletable via the dashboard). It is labeled with unverified provenance.
- **One-time adoption:** Jellyfin and legacy cache images are adopted only as long as no managed reference of the same source exists. Later changes to the source or legacy cache are not detected automatically in 0.4.0.0. An update requires removing the row and the copy with the service stopped; no dashboard button exists for this.
- Regular, non-linked files up to 8 MiB are accepted; JPEG, PNG, and WebP are detected by file content.

### 3. Multiple references per actor

- New additive table `face_references` with `id`, `identity`, `name`, `source`, `file_name`, `sha256`, `bytes`, `added`, `expires`, `rights`, `note`; schema `PRAGMA user_version=4`.
- At most **8 references per identity** – across sources; Jellyfin/legacy cache copies count toward this. At most 8 MiB per image, at most **64 actors** and **64 reference images** per analysis. Distribution across actors is fair (round-robin, up to 8 rounds) so that one actor with many images does not displace all others. Further stored references remain available for later analyses.
- Stored references are located under `<DataPath>/smart-xray/references/` with random file names; writes are atomic. Responses and logs contain no paths, no image bytes, and no keys.
- Identities: `tmdb:<personId>` (preferred when the Jellyfin person has a valid TMDB ID), otherwise `jf:<32hex>` (Jellyfin person), otherwise `name:<32hex>` (stable name hash). TMDB additional persons have `tmdb:<personId>`.
- **Deleting** removes the record and the file managed by the plugin. `jellyfin` and `jellyfin-cache` references are read-only and are not deleted via reference management.
- The suitability of an image (exactly one face at a detector score of 0.90 or higher) is checked only by the worker. A stored group portrait is not marked as unusable in the dashboard but is skipped during matching.

### 4. Candidates and worker

- The local cast is grouped by actor and no longer discarded because of multiple credits. The first credit (episode credit before series credit) provides the canonical key; all credits remain for display.
- Additional TMDB extras are adopted from the existing display cache provided they are not present locally – **only with complete TMDB reference permission** (setting + environment permission + key) and only if the display credits are already in the cache. Without permission, TMDB extras remain display-only and do not enter the face recognition path; local Jellyfin actors with a TMDB ID remain normal local candidates. The extras receive the key `tm-<personId>-<roleHash>` and appear in the scene only with a face match, not automatically as present.
- The worker accepts up to 64 reference images from up to 64 actors, multiple images per key. For each actor, the maximum of its reference scores is taken; the top-1 margin of 0.10 is computed between actors, not between images of the same actor.
- Unchanged: threshold (default 0.55), two confirming observations 0.5–12 s apart, Trickplay first, FFmpeg only as fallback, max. 16 frames, 45 s time budget, memory/thread limits, no persistence of images or embedding vectors by the worker, no network calls in the worker code.

### 5. Display

- `Store.FaceEstimates` resolves local keys to imported keys as before and additionally accepts TMDB extra keys, provided a TMDB credit exists.
- TMDB extras are marked as estimated matches with image and attribution note (`CharacterImageId="tmdb"`); imported metadata remains unmarked. General cast, estimated face matches, and confirmed imported scenes remain separate.
- No match without two confirming observations; contradictory or missing references produce no name. When extras are set, `tmdb=true` remains; the UI shows the TMDB notice (logo, German notice, English required text).
- References alone do not prove presence. A window without a usable reference or with only unsuitable reference images completes without a match and counts as checked.

### 6. Administration, API, and invalidation

New admin routes (all with elevation):

| Route | Purpose |
|---|---|
| `GET /SmartXRay/Items/{itemId}/References` | Reference status per actor: sources, rights, expiry, reasons for absence, permission/key status |
| `POST /SmartXRay/References/{identity}` | Upload with `rightsConfirmed=true`; success 204; 400/413/409/404 for invalid/missing rights, too large, limit, unknown |
| `DELETE /SmartXRay/References/{identity}/{id}` | Delete reference (204/404); only `operator` and `tmdb` |
| `POST /SmartXRay/Items/{itemId}/References/Tmdb` | Load missing TMDB references; without permission 409 and guaranteed without HTTP |
| `POST /SmartXRay/References/Reset` | Discard all face windows (204) |
| `POST /SmartXRay/References/Tmdb/Delete` | Delete all TMDB references including files (200 `{deleted:n}`); in the dashboard as **Alle TMDB-Referenzen löschen** (Delete all TMDB references) (usable without permission) for license revocation |

- `GET /SmartXRay/Admin` additionally returns `faceReferences: { tmdbPermitted, tmdbConfigured, maxPerActor }`; `POST /SmartXRay/Admin` stores `faceJellyfinReferences` and `faceTmdbReferences`. `tmdbPermitted` reports only the environment self-attestation, `tmdbConfigured` the key status; complete permission exists only if the setting is additionally active.
- With TMDB display active, `GET …/References` first refreshes the display credits (`Tmdb.EnsureAsync`) so that TMDB additional persons appear as candidates. With TMDB display disabled, only local Jellyfin actors remain candidates; local TMDb IDs can still receive references. TMDB reference images are never loaded in this process.
- After a successful upload, deletion (individual or TMDB batch), TMDB fetch with at least one stored image, or changed source permission, **all** face windows – including queued and running ones – are discarded and views are invalidated, so that revoked references do not leave old positive estimates in place. The initial automatic adoption of Jellyfin/legacy cache images discards only completed windows; queued and running ones remain. Disabling face recognition discards all face windows; no old estimates remain, while references and settings remain.
- The administration shows source status, rights, expiry, failure reasons, and warnings; it shows no server paths, image bytes, or keys. A `FaceTmdbReferences=true` without environment permission remains ineffective and is explained. The **Gesichtsergebnisse verwerfen** (Discard face results) button discards all windows, not references or settings. The **Alle TMDB-Referenzen löschen** button removes exclusively TMDB references including files and resets all windows; it is usable even without permission (only title selection required) and is therefore the path after a license revocation. Individual deletion in the dashboard is visible only for references listed as usable.

### 7. TMDB references only with permission

- **Triple lock:** setting `FaceTmdbReferences` (default off), server environment `SMARTXRAY_TMDB_FACE_REFERENCES=1`, and an existing TMDB key. If one requirement is missing, the source remains ineffective; no TMDB reference images are loaded and TMDB additional persons do not become candidates.
- The fetch occurs only on explicit admin request (`POST …/References/Tmdb`) for candidates with a TMDB ID; at most **16** candidates per call, max. **6 images** per person via `/person/{id}/images` and `h632`, valid for **150 days**, rights `tmdb-written-permission-attested`. A repeated call continues.
- TMDB references are stored in the same reference store as operator uploads but **separate** from the TMDB display cache (`tmdb_cache`, `<DataPath>/smart-xray/tmdb/portraits/`). The display cache is **never** read as a face reference; TMDB references are **never** used as a display portrait. For the reference fetch, only the shared `__auth__` row is used from `tmdb_cache` (401/403 lockout, 24 hours), and no display credits or display portrait status are read or written. Only the cached display credits are used for TMDB additional candidates when the gate is complete, without HTTP.
- Expired TMDB references are not used and are cleaned up at the next resolution; there is no automatic reloading. After the environment permission is revoked, this takes effect only on restart; at startup, the service removes completed windows with matches to TMDB additional persons; locally recognized matches remain. In addition, **Gesichtsergebnisse verwerfen** can be run.
- TMDB display remains independent: it is still a pure display enrichment; display portraits are not used as face references.

### 8. Attribution and branding

The TMDB API terms (§3) require the TMDB logo and the required text:

> This program uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.

Smart X-Ray shows the logo and the required text in the dashboard under **Quellen und Lizenzen**; for TMDB content in the player, the logo, the English required text, and the German notice "Besetzung und Bilder teilweise von TMDB. Nicht von TMDB unterstützt oder zertifiziert." appear. The logo is taken unchanged from the official [TMDB Logos & Attribution](https://www.themoviedb.org/about/logos-attribution) (Primary long in the dashboard, Alt short in the player), is embedded locally as SVG, and is not recolored, distorted, mirrored, or rotated. It is less prominent than the Smart X-Ray branding and links to <https://www.themoviedb.org>. Details and the deviating FAQ wording are in [TMDB.en.md](TMDB.en.md#legal-limits-and-attribution).

Attribution is not permission from TMDB and no statement about the rights to individual portraits. The operator bears the obligations under the TMDB terms.

## Deliberately not adopted

- **No automatic TMDB doubt query.** Original X-Ray automatically queries TMDB for additional portraits during analysis when faces are in doubt. Smart X-Ray queries TMDB for faces only on explicit admin request and only when permission is confirmed. The worker code contains no network calls; operating-system isolation is not implemented.
- **No GPU/cluster processing.** Smart X-Ray does not cluster faces across the entire movie and uses no Hungarian assignment; it works window-based with individual observations and the existing evidence rules.
- **No third-party data or models.** No timelines, portrait collections, benchmark data, or models from the original were adopted. Smart X-Ray uses YuNet and SFace from the OpenCV Zoo; Original X-Ray uses SCRFD/ArcFace from the InsightFace ecosystem with its own license terms.
- **No TMDB display cache as a reference.** The TMDB display portraits (w185 under `tmdb/portraits/`) and the TMDB credits from `tmdb_cache` are not used as face references or as a basis for embeddings. For TMDB face references, a separate fetch is maintained in a separate store. Display credits serve candidate creation only when the gate is complete.
- **No verbatim code adoption.** See the next section.

## Original X-Ray as a technical reference

The subject of the analysis was [jobinlawrance/jellyfin-xray](https://github.com/jobinlawrance/jellyfin-xray) at commit [`10faf6c87192189620ccaa2fff72ac4cd1fecdea`](https://github.com/jobinlawrance/jellyfin-xray/tree/10faf6c87192189620ccaa2fff72ac4cd1fecdea) (December 27, 2026). The state is under **GPL-3.0-only** (README: "Code and logo: GPL-3.0"; `Directory.Build.props`: `PackageLicenseExpression=GPL-3.0-only`).

The following were read in particular:

- [`src/Jellyfin.Plugin.XRay/Analysis/CastFinder.cs`](https://github.com/jobinlawrance/jellyfin-xray/blob/10faf6c87192189620ccaa2fff72ac4cd1fecdea/src/Jellyfin.Plugin.XRay/Analysis/CastFinder.cs): cast from Jellyfin (series regulars plus guest stars of the episode), localize the person image via `ConvertImageToLocal`, one portrait per person.
- [`src/XRay.Core/Faces/TmdbPortraits.cs`](https://github.com/jobinlawrance/jellyfin-xray/blob/10faf6c87192189620ccaa2fff72ac4cd1fecdea/src/XRay.Core/Faces/TmdbPortraits.cs): at most 6 portraits per person, `h632`, 150 days retention, TMDB key from the plugin settings or the TMDb plugin XML (not the built-in Jellyfin key), abort of further fetches after an error in a run.
- [`src/XRay.Core/XRayPipeline.cs`](https://github.com/jobinlawrance/jellyfin-xray/blob/10faf6c87192189620ccaa2fff72ac4cd1fecdea/src/XRay.Core/XRayPipeline.cs) and [`src/XRay.Core/Labelling/CastLabeller.cs`](https://github.com/jobinlawrance/jellyfin-xray/blob/10faf6c87192189620ccaa2fff72ac4cd1fecdea/src/XRay.Core/Labelling/CastLabeller.cs): multiple embeddings per person, automatic additional portraits for doubtful clusters, similarity and likeness thresholds, margin, Hungarian assignment.

**What Smart X-Ray learned from it (own implementation):** localization of Jellyfin images with `ConvertImageToLocal`; multiple reference images per person; limiting TMDB images and retention period; the idea of handling doubtful cases with additional portraits (in Smart X-Ray exclusively manually and only with permission).

**What is explicitly different:** Smart X-Ray does not cluster across the entire movie, uses no Hungarian assignment, no GPU/cluster pipeline, and no automatic TMDB queries. The worker works with the existing 60-second windows, the threshold 0.55, and the evidence rules.

**GPL-3.0 review:** Smart X-Ray is an independent implementation under GPL-3.0-only. A sample (12-token windows, longest common token sequence, word-identical lines) found no verbatim adoptions; matches were limited to generic C# building blocks (using directives, `catch` patterns, standard properties). Details and methodology are in the legal report (`work/v040-legal/report.md`), which is not part of the repository. The benchmark under `benchmarks/Upstream/` deliberately includes original sources by path from a separate checkout; its binary program is not part of the plugin package and not part of the source archive. Anyone who redistributes this combined benchmark must observe the GPL terms (in particular §4–§6); this is already stated in [Bestand.en.md](Bestand.en.md). No original code or binaries are published in the plugin package.

**Attribution:** Original X-Ray and the named commit are mentioned here and in [Bestand.en.md](Bestand.en.md) as a source of inspiration. The concepts are implemented in our own code; there is no dependency on original code.

## Legal framework and open issues

### TMDB

- The [TMDB API Terms of Use](https://www.themoviedb.org/api-terms-of-use) (last updated October 20, 2023) prohibit in §1.C using the TMDB APIs or TMDB content "in connection with, including for training, a machine learning (ML) or artificial intelligence (AI) based Application". §1.A clarifies that TMDB reserves use for ML/AI; §2.A names training/validation of ML/AI as an example of commercial use that requires a separate written agreement.
- The clause is not limited to training; inference using TMDB images as a reference for an ML face model also falls under its wording. There is no publicly documented procedure for ML permission; the terms explicitly name a written agreement only for commercial use. Smart X-Ray therefore requires explicit written TMDB permission from the operator for TMDB face references and disables the source by default. TMDB additional persons from display credits also enter the face path only with the complete gate; the written permission should cover this scope.
- **The environment variable is a self-attestation, not proof.** Technically it only confirms that the operator claims the permission. The operator must obtain and retain the written permission; the plugin cannot verify it.
- **Attribution:** §3 requires the logo and the required text; the [FAQ](https://developer.themoviedb.org/docs/faq) requires attribution in the "About"/"Credits" area and gives a deviating short formula. Smart X-Ray uses the terms wording and shows the logo and required text in the dashboard and in the player.
- **Cache limit:** TMDB content may be stored for at most six months (§1.C). Smart X-Ray sets 150 days for TMDB references and 180 days for the display cache. After termination of the license agreement, §1.D requires prompt deletion of all TMDB content including caches; the plugin does not detect a termination automatically. The operator must then delete the references, the display cache, and the associated backups and revoke the key.
- **Commercial use:** §2.A requires a separate written agreement. The operator must assess whether a use is commercial.
- **Open issues:** interpretation of §1.C for inference; scope and form of the written permission (including TMDB credits as candidates); backups may contain content beyond the deadline; no automatic termination detection.

### Jellyfin/legacy cache and image rights

- Jellyfin person images and the legacy cache under `smart-xray/portraits/` are **not** verified. They may come from TMDB, from a metadata plugin, or from other sources; the rights concerning photographs, agencies, and depicted persons must also be examined separately.
- Therefore, even with the TMDB reference source disabled, TMDB content can enter local matching if Jellyfin images or the legacy cache originate from TMDB. TMDB display (and its portraits) is separate from face recognition, but this provenance question remains as a residual risk. The copies adopted once under `references/` are not updated automatically with the originals; that too is a limitation.
- Anyone who cannot clarify the rights should set `faceJellyfinReferences=false` and use only their own rights-cleared operator uploads. The default "on" is behavior preservation, not a legal recommendation.
- According to its own FAQ, TMDB claims no ownership of images or data; this does not replace a check of third-party rights.

### Biometrics and GDPR (open issue)

- Facial features used for unique identification are regularly special categories of personal data (Art. 9 GDPR; Art. 4 No. 14). The processing of facial images and features for face matching can fall under this. Whether an exception applies (e.g. explicit consent or the private/household exemption under Art. 2(2)(c) GDPR) depends on the individual case, in particular on whether the operation is purely private/household, shared, or commercial.
- The architecture reduces the risk: local processing, embeddings only in the worker's memory, no persistence of embeddings, no transmission of facial images or data to TMDB or the scene catalog. Reference images, by contrast, are stored as files and are personal data. This does not eliminate the classification as biometric processing.
- **Operator responsibility:** The operator is responsible for the legal basis, transparency, rights of the depicted persons, deletion, and access protection. The reference images and the database with the face results belong in the protected server area and in a controlled backup.
- This classification is **not legal advice** and must be legally reviewed before productive or public operation.

## Limitations and untested points

- Accuracy on real commercial movies and series has not been measured in a calibrated way. Tests demonstrate technical function with fixtures and synthetic images, not the match rate. The twelve windows from 0.3.0.0 demonstrate the initial finding, not the match rate of 0.4.0.0.
- The TMDB tests send no real requests to TMDB; the TMDB reference fetch is tested with a fake HTTP handler. A live run with a real key, real TMDB permission, and real titles is not part of the automated tests.
- The software does not verify written TMDB permission or rights to images. It cannot and should not relieve the operator of the obligation to check.
- **Reference quality:** Group portraits, very small faces, or unsuitable crops are detected and skipped only in the worker. The dashboard does not mark stored references as unusable; a missing match is then not a failure of face recognition.
- **One-time adoption:** Jellyfin/legacy cache images are not updated automatically; no dashboard button exists to delete or reload these sources. Updating is possible only by removing the managed row/file with the service stopped.
- **Limits of the TMDB source:** TMDB additional persons become candidates only with the complete gate and existing display credits. With TMDB display disabled, only local Jellyfin actors remain candidates. Revoking the environment permission takes effect only after a restart; the service then removes completed windows with `tm-` matches.
- A native Ubuntu/systemd run of the installer and a hardware acceleration run of the optional FFmpeg sample were not tested; further limitations are in [Gesichter.en.md](Gesichter.en.md).
- A rollback to 0.3.0.0 after the schema migration is not tested as a supported path; back up before upgrading.
- No runtime or accuracy measurements are available for the new reference and worker paths; see [Benchmarks.en.md](Benchmarks.en.md).

## Tests and evidence

- **Reference store:** additive migration to `user_version=4`, mandatory rights confirmation on upload, size and format hardening, limit of 8 per identity, expiry, deletion, invalidation.
- **Candidates:** multiple credits, Jellyfin localization, disabled source, legacy cache, TMDB ID mapping, TMDB extra candidate only with the complete gate, limits of 64 references/64 actors.
- **TMDB references:** no HTTP without environment permission or source; 409 without permission; with permission max. 6 images, 150-day expiry, separate storage, no access to the display cache, call limit and `saved`/`skipped`.
- **Worker:** multiple references per actor, aggregation by maximum, margin between actors, mixed/duplicate keys, limits; Python tests.
- **Display:** TMDB extra as an estimated match with attribution; local/imported assignment; no wrong name without a reference or with a doubtful one.
- **UI:** source and rights notices, missing references, rights confirmation, upload/deletion, TMDB gates, discarding, no paths or secrets, and the **Quellen und Lizenzen** area with logo and required text.
- **End-to-end with approved fixtures:** The real Jellyfin 12.4 integration test including web browser E2E is fully green. It covers FFmpeg and Trickplay matches, a series episode with series cast, import priority, rights checks, the reference admin API (rights, upload, deletion, gates, reset), and the hover panel in the browser. In addition, there is RealFaceProof with local fixtures (1/1) and the Python model tests with local image material. Proven are technical function and wiring with fixtures, not the match rate on commercial movies.
- **Invariants:** evidence rules, import priority, and the separation of imported scenes and estimates remain tested; TMDB extras appear only as estimated matches.

The suites comprise **106 .NET tests** – with `X_RAY_FFMPEG` and `SXR_FACE_PROOF_HOME`/`SXR_FACE_PROOF_SCRIPT` set, **106/106 passed**; without these variables, 103 passed and 3 skipped depending on the environment. New are 40 .NET tests (8 FaceEngine, 17 references, 10 TMDB references, 3 view extras, 1 purge, 1 real-model proof). In addition, there are **33 DOM tests** (11 new, 33/33 passed), **16 Python tests with fixtures** (12 offline/protocol and 4 model inference tests, 16/16; without fixtures 12 passed and 4 skipped), and the **Jellyfin integration test including web browser E2E** (fully green; FFmpeg match 0.774, Trickplay match 0.784, series episode, reference API including rights/upload/deletion/gates/reset, hover panel). The installer tests without a real Jellyfin comprise 8/8 checks, 160 helper checks, 473 sandbox checks, and 5× `bash -n`; a real installer test against the repository is not documented. The installer suite is in [tests/installer/README.en.md](../tests/installer/README.en.md). Even the new tests do not replace a real accuracy measurement.

All checks ran in a temporary Jellyfin 12.4 test instance with approved fixtures; the production Jellyfin server was not changed. Production changes – enabling face recognition, setting `SMARTXRAY_TMDB_FACE_REFERENCES=1`, loading TMDB references, or uploading your own reference images – are made only after explicit approval by the operator.

## Compatibility and upgrade

- **Settings:** `FaceJellyfinReferences` (default `true`) and `FaceTmdbReferences` (default `false`) are added; `FaceRecognition`, `FaceFfmpeg`, `FaceThreshold`, and `FaceRamMb` remain unchanged.
- **Database:** The migration is additive (`face_references`, `user_version=4`); scenes, voice corrections, face windows, the TMDB display cache, and metadata are preserved. Create a backup of the data folder before the upgrade. A rollback to 0.3.0.0 is not tested as a supported path.
- **Worker:** The setup (venv, models, `SMARTXRAY_FACE_HOME`) remains unchanged; `face-worker/worker.py` is updated with the plugin and now accepts up to 64 references from up to 64 actors with multiple images per key.
- **Legacy cache:** `<DataPath>/smart-xray/portraits/` is used read-only as `jellyfin-cache`; a managed copy lands under `<DataPath>/smart-xray/references/`. The original is not deleted and not refilled. Jellyfin images are copied accordingly as `jellyfin`. Later source changes are not adopted automatically.
- **Invariants:** Existing automatic matches, evidence rules, import priority, Trickplay priority, and the separation of imported scenes and estimates are preserved. After upload, deletion, TMDB reference fetch with new images, or changed source permissions, all face windows are discarded; this is intended.
- **Rights:** Before upgrading, operators should clarify whether Jellyfin portraits and the legacy cache may be used for matching; otherwise, switch off `FaceJellyfinReferences`. For TMDB references, obtain written permission before setting the environment variable. `faceJellyfinReferences=false` makes already adopted copies ineffective but does not delete them.

## Sources

- [TMDB API Terms of Use](https://www.themoviedb.org/api-terms-of-use), last updated October 20, 2023, retrieved December 28, 2026.
- [TMDB Developer FAQ](https://developer.themoviedb.org/docs/faq), retrieved December 28, 2026.
- [TMDB Logos & Attribution](https://www.themoviedb.org/about/logos-attribution), retrieved December 28, 2026.
- [jobinlawrance/jellyfin-xray, commit 10faf6c](https://github.com/jobinlawrance/jellyfin-xray/tree/10faf6c87192189620ccaa2fff72ac4cd1fecdea), retrieved/cloned December 27–28, 2026.
- [OpenCV Zoo](https://github.com/opencv/opencv_zoo) for the model licenses (YuNet MIT, SFace Apache-2.0).
- Internal legal report: `work/v040-legal/report.md` (not part of the repository).

## Summary for manifest/changelog

> Face references expanded: Jellyfin portraits are localized on demand, multiple references per actor, operator uploads with rights confirmation, and optional TMDB references only after explicit written TMDB permission and a set environment permission (default off, 150 days, separate storage). Threshold and evidence rules unchanged; no automatic TMDB doubt query. TMDB attribution added in the dashboard and player.
