**English** · [Deutsch](Änderungsbericht-0.5.0.0.md) · [Back to README](../README.md)

# Smart X-Ray 0.5.0.0 change report

**Version:** 0.5.0.0 (base 0.4.1.0) · **Date:** 2026-12-28 · **Status:** released

This report describes the extension for the in-scene tab, character and voice data, masked assignments, multiple roles and twins. It is a technical and organisational classification, **not legal advice**. Rights to images, voices, and metadata and the data-protection assessment remain the operator’s responsibility.

> **Release status.** 0.5.0.0 is published on `main` and tagged `v0.5.0.0`. Package `SmartXRay-0.5.0.0.zip`, `manifest.json`, and `SHA256SUMS` are available in the repository directory. The concrete MD5/SHA-256 values are in `repository/manifest.json` and `repository/SHA256SUMS`, not in this document. **0.4.1.0, 0.4.0.0, 0.3.0.0, and 0.2.0.0 remain as history.**

## Summary

0.5.0.0 extends the X-Ray list with a scene-centric player view and an explicit character model:

- **In-scene tab in the player.** An HTML5 player sheet for Jellyfin Web 12.4 adds the capsule tabs **In dieser Szene** (horizontal performer cards) and **X-Ray** (the previous list). The existing hover/pin panel remains. Jellyfin Web 12.4 has no built-in Info/Chapters/Queue tab bar; a generic host adapter can use an existing `role="tablist"`.
- **Characters instead of bare role labels.** Optional `characters` and credited-role fields carry character ID, canonical name, aliases, masking, twin group, and image. The role key remains the scene ID; older `smart-xray/1` documents remain valid.
- **Multiple roles and multiple castings.** One performer can play several distinct characters (same `actorId`, different `characterId`/keys); one character can be played by several performers (same `characterId`, different `actorId`/keys). Twins remain separate characters and performers.
- **Masks and estimates.** A masked or fully costumed assignment without explicit confirmation is delivered as `assignmentCertainty: "estimated"`. A costume never proves a performer. Face recognition does not derive a character assignment from a costume.
- **Safer face evidence.** A performer credited as several distinct characters is not mapped to one role by face hits; the general cast remains. For two performers in the same documented twin group, a stricter margin of 0.15 applies instead of 0.10. This is a safety rule, not an accuracy guarantee.
- **Multilingual voices.** Multiple original and dub voices per role and language are displayed as documented. The active audio track selects the dub slot; original voices remain visible. Missing speakers remain empty. There is no automatic external voice database and no derivation from TMDB, role names, or faces.
- **Manual assignments.** The admin UI gains **Charaktere und Zuordnungen**; the API provides `GET/POST/DELETE /SmartXRay/Items/{itemId}/Cast`. Overrides are additive, are removed when the role identity or file version changes, and never change the scene timeline.
- **Database migration.** Additive to `PRAGMA user_version=6` with the new table `cast_edits`. Existing tables and data remain.

## Starting point

0.4.1.0 displayed cast, roles, and documented voices in a single hover/pin list. The new requirements needed:

1. an additional player area with horizontal performer cards and automatic position updates;
2. a character model with role IDs, alternate names, and unambiguous handling of multiple performers or roles;
3. a visible difference between documented and estimated assignments, especially for masks and costumes;
4. twin handling that neither merges similar faces nor forces one role;
5. multiple original/dub voices per role and language without guessing missing speakers.

## Changes in detail

### 1. Player extension

`src/Web/player.js` adds an OSD button **Szene** (accessible name **In dieser Szene**) beside X-Ray. It opens a player sheet with the tabs **In dieser Szene** and **X-Ray**. The scene view is a horizontal scroll-snap card row with portrait (character image, Jellyfin person image, or initials), performer name, role name, aliases, voices, language badges, and mask/twin/estimate hints. Every server entry becomes its own card; multiple roles or castings are not merged.

Updates use the same position- and language-dependent loader as the existing panel, including six-second refresh, race guard, seek/track changes, and visibility-dependent loading. Keyboard support includes focusable cards, Enter/Space for details, arrow/Home/End navigation in the tab bar, and Escape returning focus. Touch targets are at least 44 px; `prefers-reduced-motion` is respected.

The integration is explicitly an HTML5 extension. A host-tablist adapter is generic; Jellyfin Web 12.4 uses its own sheet. **Swiftfin** already has Info/Chapters/Queue tabs but is not integrated: an “In scene” tab would be an app change (PR/fork), not a server-plugin injection. Jellyfin Android, Streamyfin, Wholphin, and Jellyfin Desktop are likewise not integrated.

### 2. Data model and compatibility

`characters[]` (at most 2,000) contains `id`, `name`, optional `aliases` (up to 20), `masked`, `twinGroup`, and `image`. Each `people` entry may carry `characterId`, `actorId`, `assignment`, `characterAliases`, `masked`, and `twinGroup`. Missing IDs are not guessed into a shared identity: a legacy entry gets its key as character ID and a performer ID derived from the normalised name. For identical names and unambiguous twins, `actorId` should be set explicitly.

The API response additionally contains `characterId`, `characterName`, `characterAliases`, `masked`, `twinGroup`, `actorId`, `assignmentCertainty`, `originalVoices[]`, and `dubVoices[]`. The old fields `role`, `originalVoice`, `dubVoice`, `originalSource`, and `dubSource` remain; the scalar fields carry the first voice. Existing `smart-xray/1` documents without the new fields remain valid.

### 3. Voices

`voices[]` may contain several original voices and several dub voices per normalised language when the claims differ. Exact duplicates are rejected. The active audio track selects only the dub slot; original voices remain visible. A manual single correction still replaces the “original” slot or the “dub voice for this language” slot and is replaced by the imported state again when removed.

Every voice has an authorised import or a manual statement as its source; `source` is required. The plugin does not verify factual accuracy or rights. TMDB remains display for cast/portraits and supplies no dub voices. No automatic external voice-actor query was introduced; missing speakers remain empty.

### 4. Masks, multiple roles, and twins

- `masked` marks masked or fully costumed characters. Without an explicit `assignment`, the effective mapping becomes `estimated`. `confirmed` is an explicit operator statement, not an automatic check.
- A performer with several distinct characters is excluded from role-level face delivery: stored face hits for that performer are not mapped to one of those roles; the general cast remains visible.
- Twins played by different performers are compared with the higher worker margin 0.15 when both best candidates belong to the same documented `twinGroup`. If the gap is insufficient, the hit is discarded. Twins are never merged through faces or similar names.
- Scene timelines remain the primary source for role-specific appearances. Face recognition remains a presence estimate.

### 5. Admin UI and API

The admin UI adds **Charaktere und Zuordnungen** with character ID, character name, aliases, performer ID, display name, masking, assignment certainty, twin group, and local character image. The API adds:

- `GET /SmartXRay/Items/{itemId}/Cast` (administrator): current entries and manual overrides;
- `POST /SmartXRay/Items/{itemId}/Cast` (administrator): complete override for an existing role;
- `DELETE /SmartXRay/Items/{itemId}/Cast/{key}` (administrator): remove the override.

Details and examples are in [Szenen.en.md](Szenen.en.md) and [API.en.md](API.en.md).

### 6. Character images

Character images are display files, not biometric references. A local JPEG up to 2 MiB is accepted at `<DataPath>/smart-xray/characters/<itemId>/<key>.jpg` or `<...>/<characterId>.jpg`. The route remains bound to the Jellyfin session and version access; the client cannot supply a URL. When no image exists, initials are shown.

### 7. Database

The migration is additive: new table `cast_edits` (`id`, `key`, `doc`, `updated`) with a foreign key to `media` and delete cascade; `PRAGMA user_version` is set to 6. Existing tables, timelines, voice corrections, face windows, references, and TMDB caches remain unchanged. Old databases are extended additively on open. A backup before upgrading is recommended; downgrading to an older version is not a supported path. Details in [Architektur.en.md](Architektur.en.md).

## Performance, privacy, and rights

- No new library scan, background queue, or outbound transfer.
- Display uses the existing scene, cache, trickplay, and face-window paths. Manual overrides are read only for the requested version.
- Videos, character images, face references, and embeddings do not leave the server. Character images are not automatically passed to face recognition.
- TMDB display and TMDB face references keep their separate, default-off gates, rights notices, and deadlines. There is no new TMDB voice inference.
- Character, voice, and assignment data are operator statements. The plugin does not verify image, voice, or metadata rights or any written special TMDB agreement.

## Tests and evidence

| Check | Result |
|---|---|
| Full .NET suite with optional fixtures | **123/123 passed** (`X_RAY_FFMPEG`, `SXR_FACE_PROOF_HOME`/`SXR_FACE_PROOF_SCRIPT`) |
| .NET without optional fixtures | **120 passed, 3 skipped** |
| Web tests (jsdom) | **45/45 passed** (12 new, 33 existing) |
| Python face worker | **14/14 offline/protocol tests passed**; optional model inference tests were not run separately |
| Installer (syntax, helper mock, Bash sandbox) | **8/8 checks passed**; the real Jellyfin API test was skipped |
| RealFaceProof | included in the 123 .NET tests and passed with local fixtures |
| Release solution build | 0 errors; NuGet cache warnings only |
| Example documents | `Film`, `Animation`, and `MaskedTwins` valid |

The new tests cover animation data, DE/EN/IT track selection, multiple original/dub voices, masked assignments, multiple roles, multiple castings, twins, ambiguous face hits, manual overrides, schema-6 migration, example documents, player sheet/tablist, focus/Escape, time jumps, player rebuild, host adapter, and the admin override.

**Not tested / open:**

- no real-browser run of the new player sheet with real Jellyfin Web 12.4 video; the new player tests are jsdom tests;
- no runtime tests in Swiftfin, Jellyfin Android, Streamyfin, Wholphin, or Jellyfin Desktop;
- no calibrated recognition accuracy for commercial films, masks, or twins;
- no automatic external voice source;
- no live TMDB test and no production installation of 0.5.0.0;
- no new real installer test against the 0.5.0.0 repository; the version expectation in the installer test script was updated but not run against a real Jellyfin instance.

## Release and history

Released with tag `v0.5.0.0`; package, manifest, and checksums are in [`repository/`](../repository/README.en.md). The previous states 0.4.1.0, 0.4.0.0, 0.3.0.0, and 0.2.0.0 remain in the manifest as history. The detailed usage, data-model, and client description is in [Szenen.en.md](Szenen.en.md).
