**English** · [Deutsch](Änderungsbericht-0.5.1.0.md) · [Back to README](../README.md)

# Smart X-Ray 0.5.1.0 change report

**Version:** 0.5.1.0 (base 0.5.0.0) · **Date:** 2026-12-28 · **Status:** released

This report describes the compact player presentation and the compact TMDB attribution. It is a technical classification, **not legal advice**. Image, voice, and metadata rights and the data-protection assessment remain the operator's responsibility.

> **Release status.** 0.5.1.0 is published on `main` and tagged `v0.5.1.0`. Package `SmartXRay-0.5.1.0.zip`, `manifest.json`, and `SHA256SUMS` are available in the repository directory. The concrete MD5/SHA-256 values are in `repository/manifest.json` and `repository/SHA256SUMS`, not in this document. **0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0, and 0.2.0.0 remain as history.**

## Summary

0.5.1.0 is a follow-up to the user interface. Scene and face-recognition logic is unchanged.

- **More compact player sheet.** The **In dieser Szene** sheet is at most 48 rem wide and 62 vh high (previously 66 rem and 78 vh). Cards are 6.75–8.5 rem wide (previously up to 12.5 rem), with reduced portraits, spacing, type, and card bodies. Capsule tabs and the close button retain at least 44 px height.
- **More compact X-Ray panel.** The hover/pin panel is 19 rem wide (previously 21.75 rem); list rows, portraits, and text spacing are smaller. The X-Ray list in the sheet is also more compact.
- **Compact TMDB text.** When `tmdb: true`, the player now shows only the unmodified TMDB logo plus an info control. The mandatory English text and the German notice expand through that control. The complete mandatory text remains permanently visible in the admin section **Quellen und Lizenzen** (Sources and licenses). Attribution is not removed; the compact presentation is not a legal approval.
- **No new network or analysis paths.** No additional data is requested, stored, or transmitted. Database, scenes, face recognition, references, and API contracts are unchanged.

## Background

The 0.5.0.0 player extension rendered the sheet very wide and with large cards; with a longer TMDB notice, the text took several lines in the panel and X-Ray list. In the live Jellyfin setup with an imported scene timeline, the sheet/panel also showed no scene-specific assignment at masked footage. The cause is not the visual size:

- **Spider-Man: Brand New Day** has an imported scene timeline. It includes Tom Holland with character ID `x0` and the role “Peter Parker / Spider-Man”.
- At the examined masked positions (10:55, 11:36, and 12:33), the timeline assigned no person; at other positions it shows scenes, for example Jon Bernthal from 11:43 to 11:45.
- An existing timeline takes priority. Local face recognition is therefore not run for this title. Even without the timeline, face recognition cannot derive a performer from a costume or a full mask; it is a face- and presence estimate. The 0.5.0.0 character extension can display masked assignments when they are documented in the scene data. It does not create them from a video frame.
- Temporarily lowering the minimum confidence to 50% during the test likewise produced no assignment at the masked position and was reset to the original 85%.

An automatic, reliable “mask → performer” mapping is therefore not part of 0.5.1.0. It requires either a scene timeline that explicitly lists the masked character or a manual assignment. This is a domain limit, not a rendering defect.

## Changes in detail

### 1. Player sheet and panel

`src/Web/player.js` received changed CSS rules for `#sxr-sheet`, `.sxr-cards`, `.sxr-card*`, `#sxr-panel`, and the lists. The functional logic (loading, tabs, focus, hover, keyboard, race protection) is unchanged. Cards remain scroll-snap capable, the touch targets of tabs and the close button remain at least 44 px high, and the Jellyfin theme variables with their previous fallbacks remain in place.

### 2. TMDB attribution

The player mark is now a compact `div.sxr-note.sxr-tmdb-note` with a logo link and an info control (`aria-expanded`, `aria-controls`). The detail texts are `hidden` by default and expand/collapse on click. The admin section **Quellen und Lizenzen** is unchanged and permanently shows the complete mandatory text. [TMDB.en.md](TMDB.en.md) and [Web.en.md](Web.en.md) describe this presentation and explicitly note the remaining attribution risk for the player and third-party clients.

The browser check after installation revealed a CSS specificity collision: the general rule `#sxr-panel img` stretched the new small TMDB logo across the entire panel. A more specific rule for `.sxr-tmdb-logo` in the panel, sheet, and host panel fixes this; an additional DOM test assertion checks the rule.

### 3. Tests

The DOM tests check the compact sheet size, smaller card width, and compact panel. The TMDB tests check that the long notice is invisible by default, that the info control expands it, that the mandatory text with `lang="en"` remains available, and that the mark still appears only when `tmdb: true`. The number of DOM tests remains 45.

## Tests and evidence

| Check | Result |
|---|---|
| Web tests (jsdom) | **45/45 passed** |
| .NET full suite | **123/123 passed** (with optional fixtures) |
| Python face worker | **14/14 offline/protocol tests passed** (unchanged; optional model inference tests not run separately) |
| Installer checks without a real Jellyfin | **8/8 passed** (5× `bash -n`, 160 helper checks, 473 sandbox checks; real Jellyfin test not run in this pass) |
| Release solution build | **0 errors** |
| Real browser | After installation, the compact sheet and compact panel were checked in Jellyfin Web 12.4 with real video; the TMDB mark is visible without the long text. The expand/collapse behaviour is covered by DOM tests. |

**Not tested / open:**

- no calibrated accuracy for face recognition, masks, or twins;
- no automatic mapping of masked characters from video frames; the existing timeline for Spider-Man: Brand New Day does not list Tom Holland at the examined masked positions;
- no change to Swiftfin, Jellyfin Android, Streamyfin, Wholphin, or Jellyfin Desktop;
- no legal review of the compact TMDB attribution; the operator must verify compliance with the TMDB terms for every client used.

## Publication and history

Released with tag `v0.5.1.0`; package, manifest, and checksums are in [`repository/`](../repository/README.en.md). The previous states 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0, and 0.2.0.0 remain in the manifest as history.
