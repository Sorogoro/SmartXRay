**English** · [Deutsch](Änderungsbericht-0.5.3.0.md) · [Back to README](../README.md)

# Smart X-Ray 0.5.3.0 change report

**Version:** 0.5.3.0 (base 0.5.2.0) · **Date:** 2026-12-28 · **Status:** released

This report describes the bug fix for mouse-wheel scrolling in the X-Ray lists. It is a technical assessment, **not legal advice**.

> **Release status.** 0.5.3.0 is published on `main` and tagged `v0.5.3.0`. Package `SmartXRay-0.5.3.0.zip`, `manifest.json`, and `SHA256SUMS` are available in the repository directory. The concrete MD5/SHA-256 values are in `repository/manifest.json` and `repository/SHA256SUMS`, not in this document. **0.5.2.0, 0.5.1.0, 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0, and 0.2.0.0 remain as history.**

## Summary

0.5.3.0 fixes a defect in the player extension: scrolling the X-Ray list with the mouse wheel also changed the video volume. Scene, face, and TMDB logic, the API, the database, the layout, and the package structure are unchanged.

- **Cause.** Jellyfin Web 12.4 registers a document-level wheel listener in its video player (`document.addEventListener('wheel', onWheel)`); `onWheel` calls `volumeUp` or `volumeDown`. The Smart X-Ray list scrolled but did not stop the event from propagating to `document`. Every wheel movement over the list therefore did two things at once: scroll the list and change the volume.
- **Fix.** A passive wheel listener on `#sxr-panel`, `#sxr-sheet`, and `.sxr-host-panel` calls `stopPropagation()`. A wheel event from our surfaces no longer reaches the document-level volume handler. The list elements still scroll natively; the horizontal card row keeps its own wheel handler (prevents the default and scrolls horizontally).
- **No side effects on controls.** Clicks, focus, tabs, Escape, hover/pin, keyboard, and touch are unchanged. The lists scroll only the list; the volume changes only through the dedicated player controls.
- **No content or rights changes.** TMDB attribution, scene data, face recognition, and all API contracts remain unchanged.

## Starting point

During operation with Jellyfin Web 12.4, scrolling the X-Ray list in the open panel or sheet with the mouse wheel up or down also changed the volume of the current playback. The Jellyfin player binds its wheel listener to `document` and does not check whether the event came from its own overlay. Smart X-Ray did not stop propagation before 0.5.2.0.

The cause is documented in two places:

- The Jellyfin Web 12.4 player source registers `document.addEventListener('wheel', onWheel)`; `onWheel` only checks whether `deltaY` is positive or negative and calls `playbackManager.volumeUp()` or `volumeDown()`.
- The existing DOM test only checked horizontal scrolling of the card row; no test examined propagation to a document-level wheel handler for the vertical X-Ray lists.

## Details

### 1. Wheel containment in `src/Web/player.js`

- New `containWheel(event)` function: `event.stopPropagation()`. It is registered as a passive listener (`{ passive: true }`).
- Registration on `panel` (`#sxr-panel`), `sheet` (`#sxr-sheet`), and `hostPanel` (`.sxr-host-panel`). An event from the list, the header, the tab bar, or the card row therefore no longer reaches `document`.
- The listeners do not prevent the default action. The X-Ray list therefore still scrolls natively via `overflow:auto`; the card row continues to be moved horizontally by its existing `onCardsWheel` handler.
- The other existing guards (propagation of `pointerdown`/`click`/`dblclick` and `keydown`) remain unchanged.

### 2. Tests

- New DOM test: a document-level wheel listener counts events like Jellyfin's `onWheel`. Mouse-wheel input is then simulated over an entry of the X-Ray list in the hover panel, over the X-Ray list in the sheet, over the sheet header, and over the card row.
- Expected: the document-level handler counts **0** events; the native list scroll paths are not blocked (`defaultPrevented === false`).
- The existing host-panel test additionally checks that a wheel event over the host panel also does not reach `document`.
- The test count rises from 45 to **46**; the existing tests remain green.

## Tests and evidence

| Check | Result |
|---|---|
| Web tests (jsdom) | **46/46 passed** |
| .NET full suite | **123/123 passed** (with optional fixtures) |
| Python face worker | **14/14 offline/protocol tests passed** (unchanged; optional model inference tests not run separately) |
| Installer checks without a real Jellyfin | **8/8 passed** (5× `bash -n`, 160 helper checks, 473 sandbox checks; real Jellyfin test not run in this pass) |
| Release solution build | **0 errors**, DLL version **0.5.3.0** |
| Wheel reproduction | Reproduced by DOM tests with a document-level wheel listener like the Jellyfin Web player. No new playback was started in the real Jellyfin player for 0.5.3.0; the fix was stored in the JS Injector. |

**Not tested / open:**

- no new playback in the real Jellyfin player for 0.5.3.0; the cause is documented in the Jellyfin Web source and the DOM test, but the interaction with real playback was not observed again for this release;
- no calibrated accuracy for face recognition, masks, or twins;
- no automatic mapping of masked characters from video frames;
- no change to Swiftfin, Jellyfin Android, Streamyfin, Wholphin, or Jellyfin Desktop;
- no change to TMDB attribution; legal review remains the operator's responsibility.

## Publication and history

Released with tag `v0.5.3.0`; package, manifest, and checksums are in [`repository/`](../repository/README.en.md). The previous states 0.5.2.0, 0.5.1.0, 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0, and 0.2.0.0 remain in the manifest as history.
