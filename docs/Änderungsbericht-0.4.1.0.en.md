**English** · [Deutsch](Änderungsbericht-0.4.1.0.md) · [Back to README](../README.md)

# Smart X-Ray 0.4.1.0 Change Report

**Version:** 0.4.1.0 (base 0.4.0.0) · **As of:** December 28, 2026 · **Status:** release candidate, not yet published

This report describes the follow-up to 0.4.0.0: why it was needed, what changes, which legal and provenance limits apply, and what evidence exists. It is a technical and organizational classification, **not legal advice**. The legal assessment of reference images, TMDB use, and biometric processing remains the responsibility of the operator and, where applicable, qualified advisers.

> **Publication status.** 0.4.1.0 is a release candidate. Package, manifest, and checksums were built locally; a `v0.4.1.0` tag, a push, and a publication have not taken place as of this writing. The concrete MD5/SHA-256 values are in `repository/manifest.json` and `repository/SHA256SUMS`, not in this documentation. The 0.4.0.0 history and the [0.4.0.0 change report](Änderungsbericht-0.4.0.0.en.md) are retained unchanged.

## Summary

0.4.1.0 fixes weaknesses that the 0.4.0.0 state left open in fetch control, gates, provenance, and cleanup:

- **TMDB fetching becomes repeatable and fair:** A persistent fetch state (`face_reference_fetches`) rotates empty galleries out of the batch of 16, tops up partial fetches after a cooldown, and prevents the same candidates from being contacted on every click. New are a 60 s total budget per call, a 24 h cooldown for empty/404 galleries, and 1 h for incomplete image downloads.
- **No TMDB extra without display:** Cached display credits produce additional TMDB candidates only while the TMDB display is active **and** the face gate is fully open. Switching the display off or starting the service discards completed windows containing `tm-` extras.
- **Provenance trail:** `face_windows` stores the source labels used per actor key. At startup, completed windows with matches that depended on a disabled source are removed; legacy rows without provenance are then removed conservatively.
- **Trickplay corrected:** Tile intervals above 12 s cannot satisfy the confirmation rule of 0.5–12 s and are not used as usable evidence. The optional FFmpeg fallback can run; without FFmpeg the window may end without a match. 10 s remains usable; 12 s is the limit.
- **Background cleanup:** Expired TMDB references (150 days) are removed together with their files at startup and in the background worker (throttled, about every ten minutes); if references were removed, all completed face windows are discarded. No full scan.
- **Clearer API/UI:** `Result.estimated` flags local face matches. The reference view contains `windows` with window counters, finding, usable reference images, and observations. New gap codes `tmdb_not_fetched` and `tmdb_fetch_pending`; labels and warnings use “Selbstauskunft” (self-attestation) instead of “Freigabe erteilt” (permission granted); the upload confirmation warns that uploads do not circumvent TMDB terms.
- **Better TMDB image selection:** Profile metadata (image dimensions, rating, portrait orientation) is evaluated; images below 100 px are discarded, better-rated and portrait-oriented profiles come first, up to 6 images in `h632`.
- **Legally more precise:** The TMDB API terms prohibit ML/AI use and provide no standard permission for it. Wording such as “permitted only with permission” was replaced by “permitted only under an express written special agreement outside the standard API terms; the software does not verify it; the environment variable is self-attestation”. Added are derivatives/embeddings, indirect origin, complete deletion including backups, and the attribution gap for players/third-party clients.

The 0.4.0.0 features (reference management, rights confirmation, limit of 8, 64/64 matching, 150-day deadline, gates) are retained. **Not** introduced were an automatic TMDB doubt query, embedding persistence, or face clustering.

## Starting point and causes

The 0.4.0.0 state introduced reference management but left several gaps that emerged in operation and review:

1. **Repeated failed attempts blocked progress.** A call contacted the first 16 candidates. If these had no TMDB portraits, they were contacted again on the next click; later candidates were never reached. An incomplete gallery download with, say, 2 of 6 images was also treated as “finished” and not topped up.
2. **Key correction did not help immediately.** The 24-hour auth lock depended only on the source label. A corrected key could remain blocked after a restart. The lock row contained no key, but did not bind the lock to the concrete credential.
3. **Display off was not a gate for TMDB extras.** With the face gate fully open, cached display credits could produce `tm-` candidates even when the TMDB display was switched off.
4. **Provenance was missing.** Stored matches contained only the image source (Trickplay/FFmpeg), but not the reference sources they came from. After a source was revoked, what depended on it could not be removed selectively.
5. **Expiry cleanup depended on resolution.** The 150-day deadline was enforced only when references were resolved. If no title was opened for a long time, expired TMDB images stayed on disk.
6. **Trickplay evidence was too generous.** Tiles with intervals up to 30 s were accepted although two observations for a match must be 0.5–12 s apart. A 15 s grid could never confirm.
7. **Findings were invisible.** A window without matches did not show whether reference images were unsuitable, no Trickplay images existed, or the evidence was insufficient for two confirming observations.
8. **Legal wording was too optimistic.** “Permitted only with permission” could suggest TMDB offered a standard route for this. In fact §1.C prohibits ML/AI use and provides no standard permission; the plugin verifies nothing. Statements on derivatives, indirect origin, complete deletion, and the attribution gap outside the admin area were also missing.

## Changes in detail

### 1. Persistent fetch state and fair rotation

- **Schema 5.** The additive table `face_reference_fetches` stores per identity `attempted`, `lastAttempt`, `retryAfter`, `profiles` (number of valid TMDB profiles, `-1` if unknown), and `lastSaved`. It contains no keys, images, paths, or biometric values. `PRAGMA user_version` is set to 5.
- **Selection.** Per call, at most 16 candidates with a TMDB ID are contacted that have fewer than 6 valid TMDB references and fewer than 8 references in total. Candidates without a usable reference come first; after that, missing attempts precede already attempted ones, local cast precedes additional TMDB persons, and older attempts come last.
- **Cooldowns and top-up.** Empty or 404 galleries wait 24 hours. Incomplete image downloads (fewer stored images than the gallery advertises) wait 1 hour and are topped up afterward; until then they do not count as finished. Transport, rate-limit, and auth errors abort the run; a 401/403 sets no additional per-person cooldown, only the shared 24-hour lock. A call has a 60 s total budget, 30 s per person, 10 s per image.
- **Auth lock.** The `__auth__` row stores a SHA-256 hash of source label and key (`source:hash`), no plaintext and no longer only the source. A corrected key is tried immediately after a restart; a successful fetch clears the lock. The hash is treated as server-internal metadata.
- **Response and UI.** The route additionally returns `contacted`, `waiting`, and `retryAfterSeconds`; the administration shows “kontaktiert” (contacted) and “warten” (waiting) with the earliest retry. Deleting individual TMDB references resets the fetch state of the identity; the batch button empties the fetch table.
- **Deliberate limit.** Complete galleries are not automatically reloaded periodically. Only deleting or expiring a reference makes the identity fetchable again. Rotation is best-effort and not a guaranteed full sweep of all candidates in one run.

### 2. Gate correction: TMDB extras only with display and open face gate

Cached display credits produce `tm-` candidates only while the TMDB display is active (`Tmdb=true`) **and** the face gate is fully open (`FaceTmdbReferences=true`, `SMARTXRAY_TMDB_FACE_REFERENCES=1`, key). Local Jellyfin actors with a TMDB ID remain candidates and can receive references even when the display is off. Switching the display off discards completed windows containing `tm-` extras; at startup the same happens if the display or gate is not fully open. The 409 condition for face requests and candidate formation use the same gate.

### 3. Provenance and conservative removal

- **`face_windows.ref_sources`** stores, per actor key, the source labels (`operator`, `tmdb`, `jellyfin`, `jellyfin-cache`) that were resolved for matching. No images, paths, embeddings, or free text are stored.
- **At startup**, the service removes completed windows with matches that depended on a disabled source (TMDB gate closed or Jellyfin/legacy cache off). Legacy rows from 0.4.0.0 without provenance are then removed conservatively. Local matches without a TMDB origin remain. Cleanup works at window level: if a rule applies to at least one match (disabled source, missing provenance, or `tm-`), the entire completed window is discarded; other matches in it are discarded as well. `tm-` extras are additionally discarded according to the display/gate rule.
- **Limit of the statement.** Provenance is per actor and conservative: it does not distinguish which individual image carried the match. It can therefore include a source whose image did not actually fit into the 64-image budget. In doubt, this removes more, not less. The record is deliberately not a legal provenance review; see [Gesichter.en.md](Gesichter.en.md#reference-sources-and-rights) and [TMDB.en.md](TMDB.en.md#legal-limits-and-attribution).

### 4. Trickplay: 12 s as the limit

The confirmation rule requires two observations of the same window 0.5–12 s apart. Tiles with an interval above 12 s cannot deliver that and are no longer used as usable Trickplay evidence. Standard 10 s Trickplay remains usable; 12 s is the limit. The optional FFmpeg fallback (option `faceFfmpeg` enabled) can run because fewer than two usable Trickplay observations are then available. Without FFmpeg the window can end without a match. The evidence rules themselves (threshold, margin 0.10, two observations, 2.5 s extension) were not relaxed.

### 5. Periodic cleanup of 150-day references

Expired TMDB references are now removed together with their files from `face_references` and `references/` at startup and thereafter in the background worker (throttled, about every ten minutes). If references were removed, **all** completed face windows are discarded – including those without matches. The next resolution still cleans up in addition. There is **no** library or file full scan. Backups can contain older copies and remain the operator's task.

### 6. API, administration, and finding diagnostics

- **`Result.estimated`.** The display API sets `estimated: true` when the delivered scene entries come from local face estimates (including estimated additional TMDB persons); for the general cast and imported timelines it is `false`.
- **`windows` in the reference view.** The title view delivers `pending`, `completed`, `withMatches`, `lastStartMs`, `lastMatches`, `lastSource`, plus `lastOutcome`, `lastReferenceCount`, `lastReferenceTotal`, `lastUsableFrames`, and `lastFrameTotal`. The last completed window finding is stored as a small diagnostic JSON in `face_windows.diag` (schema remains 5).
- **Finding codes:** `matched`, `no_confirmation`, `few_observations`, `no_usable_references`, `no_references`, `no_frames`, `cancelled`. The dashboard shows, for example, “Befund: Treffer bestätigt” (Finding: match confirmed) and “Referenzbilder: 4 von 6 nutzbar” (Reference images: 4 of 6 usable). This distinguishes missing matches by reference quality (no usable reference image), Trickplay/FFmpeg (`no_frames`), and recognition logic/evidence (`few_observations`, `no_confirmation`). The diagnostics contain no images, vectors, paths, or free text and are not a statement about presence or accuracy.
- **Gap codes.** New are `tmdb_not_fetched` (no fetch attempt yet) and `tmdb_fetch_pending` (fetch incomplete or deferred). `tmdb_image_missing` means the last gallery had no valid profiles.
- **Rights and warning labels.** “Freigabe erteilt” was replaced by “Selbstauskunft gesetzt/fehlt” (self-attestation set/missing); the rights label of a TMDB reference reads “schriftliche TMDB-Freigabe – Selbstauskunft, ungeprüft” (written TMDB permission – self-attestation, unverified). The upload confirmation warns that TMDB content additionally requires the written special TMDB approval and that an upload does not circumvent the TMDB terms. The UI texts on Jellyfin/legacy cache explicitly state that these sources can contain TMDB content and are not covered by the gates.

### 7. TMDB image selection

Profile metadata from `/person/{id}/images` (width, height, rating) is evaluated. Images below 100 px (where metadata is available) are discarded; higher-rated and portrait-oriented profiles come first; up to 6 images are selected and loaded in `h632`. If metadata is missing, the listing order remains authoritative. The selection improves the chance of a usable single portrait but does not guarantee a match; suitability is still checked by the worker (exactly one face with sufficient detector confidence).

### 8. Legal corrections

- **§1.C.** The [TMDB API Terms of Use](https://www.themoviedb.org/api-terms-of-use) prohibit use in connection with ML/AI, including training, and provide **no standard permission** for it. The wording “permitted only with permission” was replaced in all current guides by: permitted only under an express written special agreement with TMDB outside the standard API terms; the software does not verify it; `SMARTXRAY_TMDB_FACE_REFERENCES=1` is self-attestation.
- **Derivatives and embeddings.** §1.C also prohibits derivatives and derived works. Whether embeddings, excerpts, or similar derived uses would be permissible is unclear; the documentation does not claim permissibility. Smart X-Ray persists neither embeddings nor face crops, which does not resolve that uncertainty.
- **Indirect origin.** TMDB content can reach local matching via Jellyfin person images, the legacy cache, or admin uploads. The TMDB gates do not cover this path. That is **not a circumvention** of the gates, but a remaining rights and contractual risk that the operator must review.
- **Deletion.** On revocation, termination, or unclear provenance, **all** references including files and backups must be deleted, not only rows with `source='tmdb'`. The batch button removes only TMDB references; that is not enough for this. The steps are in [TMDB.en.md](TMDB.en.md#deletion-and-rollback).
- **Attribution.** API clients that display TMDB data must include the TMDB logo and mandatory text themselves in a permanently visible place. Permanently visible attribution in Smart X-Ray is currently implemented **only in the admin area** (the player shows it only for TMDB content); that is a risk. The FAQ/Terms formula remains correctly reproduced: the Terms wording is used, and the FAQ short form differs.

## Deliberately not adopted

- **No automatic TMDB doubt query.** TMDB references continue to be loaded only at explicit admin request; no automatic enrichment when a match is doubtful.
- **No embedding persistence.** Embeddings and face crops remain only in the worker's memory; SQLite holds windows, matches, provenance/finding metadata, and reference metadata. This reduces risk but is not a legal exemption.
- **No face clustering.** Unknown persons are not clustered, no names are read from images, and no roles or voices are derived from portraits.
- **No automatic termination detection and no full scan.** Cleanup reacts to deadlines, not to a revocation. Complete deletion remains the operator's task.
- **No automatic updating of Jellyfin/legacy cache images.** One-time import remains; later source changes are not detected.

## Legal limits and open points

- **TMDB special agreement.** It is confirmed only by self-attestation and not verified. Whether §1.C applies to inference, how far an agreement reaches (credits as candidates, cached copies, backups), and whether derivatives would be permissible remain open. No publicly documented exception for face recognition with TMDB portraits is known.
- **Indirect origin.** Jellyfin images, the legacy cache, and admin uploads can contain TMDB content; the source label does not prove origin. Operators must review origin and rights and delete all references when origin is unclear.
- **Attribution.** Permanently visible attribution is currently implemented only in the admin area. For the player and third-party clients this is a risk; API clients must include the logo and mandatory text themselves.
- **Biometrics/GDPR.** Processing face images and features can involve special categories of personal data. Local processing, no embedding persistence, and no transmission to third parties reduce risk but are not an exemption. The classification is an open point; this documentation is not legal advice.
- **Cleanup and backups.** The 150-/180-day deadlines are technically enforced; backups and indirect copies remain the operator's task. The plugin does not detect a termination.

## Tests and evidence

**State of this change (final figures):**

- **.NET: 114 tests.** With `X_RAY_FFMPEG` and `SXR_FACE_PROOF_HOME`/`SXR_FACE_PROOF_SCRIPT` set, **114/114 passed**; without these variables, **111 passed and 3 skipped depending on the environment**. Compared with 0.4.0.0 (106 tests), these are 8 new tests; existing tests were adapted for schema 5, new gap codes, `estimated`, and the UI.
- **DOM: 33/33 passed**; the existing tests were extended for the window summary/finding, conservative labels, the new fetch response, and the upload warning.
- **Python: 16/16 passed** with fixtures (12 offline/protocol tests and 4 model inference tests; without fixtures, 12 passed, 4 skipped).
- **RealFaceProof: 1/1 passed** with public-domain Wikimedia portraits (David Lloyd George 1919/1922 as two different photographs of the same person; a negative portrait of Kamala Harris; a group image composed of the two David images with two faces is rejected). Measured cosine values: **0.7138** between the two David images, **0.0601** and **−0.1400** to Harris. The fixtures are under `_work/face-proof` and are **not** in the repository.

**New .NET tests (8):**

| Area | Test |
|---|---|
| Fetch rotation | `FetchTmdbAsync_EmptyFirstBatch_RotatesToLaterCandidates` – 16 empty candidates are recorded with a 24 h cooldown; the next call reaches candidates 17–20; the third contacts nobody. |
| Partial top-up | `FetchTmdbAsync_PartialGallery_IsToppedUpAfterShortRetry` – 2 of 6 images, 1 h cooldown, then top-up to 6. |
| Key change | `FetchFaceImages_CorrectedKey_IsTriedAfterRestartWithoutWaitingForOldBackoff` and `FetchTmdbAsync_UnauthorizedDoesNotAddPerActorCooldownAfterKeyCorrection` – auth row without plaintext, corrected key tried immediately after restart. |
| Display-off gate | `DisplayOff_ExcludesCachedTmdbExtrasEvenWithCompleteFaceGate` – with the display off, no `tm-` candidates arise despite an open face gate. |
| Provenance trail | `DiscardFacesUsingSources_UsesRecordedReferenceProvenanceAndRemovesLegacyRows` – TMDB-derived and legacy rows without provenance are removed; the operator match remains. |
| Maintenance | `Maintenance_PurgesExpiredTmdbReferencesWithoutResolvingATitle` – expired reference including file and completed estimate are removed without resolving a title. |
| Trickplay | `RejectsTileIntervalsTooCoarseForConfirmationButAcceptsTwelveSeconds` – 15 s rejected, 12 s accepted. |

**Further observations from the test run:** The schema migration is checked for `user_version=5` and the new columns/tables. The UI tests check the display of `windows`/`lastOutcome` (“Befund: Treffer bestätigt” [finding: match confirmed], “Referenzbilder: 4 von 6 nutzbar” [reference images: 4 of 6 usable]), the “Selbstauskunft” labels, the gap codes, and the fetch response. There is no dedicated .NET test per individual finding code; the diagnostics are a hint, not an accuracy statement.

**Not performed / not evidenced:**

- **No live TMDB test.** All TMDB tests use a fake HTTP handler. A run with a real key, a real special agreement, and real titles is not part of the tests.
- **No benchmark on real movies, no calibrated match rate.** The tests demonstrate wiring and technical function with fixtures and synthetic images. The cosine values from RealFaceProof are not a match probability.
- **No production installation** of 0.4.1.0. The state is a release candidate; package, manifest, and checksums were built locally, and tag/push/publication are pending.
- **No new real installer test run for 0.4.1.0.** The installer script is unchanged from 0.4.0.0. The version expectation in the real Jellyfin test was switched to 0.4.1.0; the documented installer figures (8/8 checks, 160 helper checks, 473 sandbox checks, 5× `bash -n`) come from the 0.4.0.0 run.
- **No verification of image rights or a TMDB agreement** by the software. No legal review of the GDPR classification. No native Ubuntu/systemd run in this delivery.

## Limits and deliberate compromises

- **Top-up and cooldowns** are time-based. A partial fetch is retried only after 1 h; an immediate repair is not possible. A 24 h cooldown for empty galleries can delay a corrected gallery; rotation prevents this from blocking other candidates.
- **Fetch state** contains only counters/times. It is not proof that TMDB has no further profiles; it reflects the last advertised gallery.
- **Provenance** is per actor and conservative, not per image. This is intentional so that revocation removes too much rather than too little.
- **Finding diagnostics** explain missing matches but replace neither an accuracy measurement nor a reference-quality check in the dashboard. An image stored as suitable can still fail in the worker. The counters are diagnostic values; in abort and special cases (e.g. `cancelled`, `no_frames`, `no_usable_references`) they may contain 0 or the total.
- **Trickplay limit** can mean that titles with very coarse Trickplay yield no matches without FFmpeg. That is the correct consequence of the evidence rule; the alternative would be a falsely confirmed match.
- **Backups** can retain deleted or expired references and TMDB content longer. Retention and deletion policy are the operator's responsibility.

## Compatibility and upgrade

- **Schema:** additive from 4 to 5. New are `face_reference_fetches` as well as `face_windows.ref_sources` and `face_windows.diag`. Scenes, voice corrections, face windows, `face_references`, `tmdb_cache`, and metadata are retained. Before upgrading, back up the data folder (`<DataPath>/smart-xray/`) and the plugin configuration.
- **Stored references and settings:** Settings remain compatible; no new mandatory setting. Reference images under `references/` are retained. Existing `face_references` rows are not migrated; the rights label is only displayed more precisely in the UI.
- **Legacy rows and startup cleanup:** Completed windows with matches from 0.4.0.0 have no provenance. If a source is detected as disabled at startup (TMDB gate closed or Jellyfin/legacy cache off), they are removed conservatively. If the source is not switched off, they are retained; completed windows with `tm-` extras are discarded when the display is off or the gate is closed.
- **Auth lock:** A lock stored by 0.4.0.0 contains only the source label. The new format binds the lock to `source:hash(source:key)`. An old row is therefore no longer recognised as a lock after the upgrade; the next fetch checks the key again. This is intentional for the key correction and should be known before upgrading.
- **Worker:** The setup (venv, models, `SMARTXRAY_FACE_HOME`) remains unchanged. `worker.py` was not changed; the Trickplay limit and diagnostics live in the server code.
- **Rollback:** A rollback to 0.4.0.0 or 0.3.0.0 after the migration has not been tested as a supported path. The database then contains columns/tables that older states ignore or do not know; back up first.
- **Package/release:** 0.4.1.0 is a release candidate. Package name `SmartXRay-0.4.1.0.zip` and the manifest entry are the target of the local release build; a `v0.4.1.0` tag, push, or publication have not taken place. The installer tag is not available until publication; the script is unchanged and the previous tag `v0.4.0.0` provides the same script version.

## Sources

- [TMDB API Terms of Use](https://www.themoviedb.org/api-terms-of-use), last updated October 20, 2023, accessed December 28, 2026 (§1.A, §1.C, §1.D, §2.A, §3).
- [TMDB Developer FAQ](https://developer.themoviedb.org/docs/faq), accessed December 28, 2026.
- [TMDB Logos & Attribution](https://www.themoviedb.org/about/logos-attribution), accessed December 28, 2026.
- [jobinlawrance/jellyfin-xray, commit 10faf6c](https://github.com/jobinlawrance/jellyfin-xray/tree/10faf6c87192189620ccaa2fff72ac4cd1fecdea), technical inspiration; see [Bestand.en.md](Bestand.en.md).
- Fixture origin and measurements: `_work/face-proof/FIXTURES.md` and `_work/face-proof/TESTREPORT.md` (local, not in the repository); test logs under `_work/*.log`.
- Source code and tests of this change: `src/Faces/FaceFetchStore.cs`, `src/Faces/FaceReferences.cs`, `src/Faces/FaceRecognition.cs`, `src/Faces/FaceStore.cs`, `src/Faces/FaceFrames.cs`, `src/Tmdb/Tmdb.cs`, `src/Tmdb/TmdbFaceReferences.cs`, `src/Worker.cs`, `src/Web/admin.html`, `tests/TmdbFaceReferenceTests.cs`, `tests/FaceReferencesTests.cs`, `tests/FaceEstimatePurgeTests.cs`, `tests/FaceFramesTests.cs`, `webtests/web.test.cjs`.

## Short version for manifest/changelog

> 0.4.1.0 (release candidate): persistent TMDB fetch state with 16-candidate rotation, 24 h/1 h cooldown and top-up, 60 s total budget, auth hash for corrected keys; TMDB extras only with active display and open face gate; provenance trail with startup cleanup; Trickplay only up to 12 s; 150-day cleanup at startup and in the background; `estimated` and window finding (`windows`/`diag`); gap codes `tmdb_not_fetched`/`tmdb_fetch_pending`; profile-metadata selection; more precise TMDB legal limits (no standard permission for ML/AI, special agreement, derivatives, indirect origin, complete deletion, attribution gap). 114/114 .NET tests with fixtures, 111/3 without; 33/33 DOM; 16/16 Python; RealFaceProof 1/1. No live TMDB test, no benchmark on real movies, no production installation; schema 5 additive.
