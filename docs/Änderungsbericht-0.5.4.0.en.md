**English** · [Deutsch](Änderungsbericht-0.5.4.0.md) · [Back to README](../README.md)

# Smart X-Ray 0.5.4.0 change report

**Version:** 0.5.4.0 (base 0.5.3.0) · **Date:** 2026-12-28 · **Status:** released

This report describes the higher position of the scene sheet above the control bar. It is a technical assessment, **not legal advice**.

> **Release status.** 0.5.4.0 is published on `main` and tagged `v0.5.4.0`. Package `SmartXRay-0.5.4.0.zip`, `manifest.json`, and `SHA256SUMS` are available in the repository directory. The concrete MD5/SHA-256 values are in `repository/manifest.json` and `repository/SHA256SUMS`, not in this document. **0.5.3.0, 0.5.2.0, 0.5.1.0, 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0, and 0.2.0.0 remain as history.**

## Summary

0.5.4.0 is a positioning-only change to the scene sheet. The sheet stays on the left but sits further up above the control bar so it no longer reaches into the lower picture area or the controls.

- **More distance from the bottom.** The sheet's distance from the bottom edge increases from `4.75rem` to `8rem` (`env(safe-area-inset-bottom)` is still respected). This leaves clearly more room between the sheet and the control bar.
- **Height limit adjusted.** The sheet is still at most `40vh` high; the safety limit on short displays is now `calc(100dvh - 9.25rem)` (previously `calc(100dvh - 5.75rem)`), so the larger offset does not clip it at the top.
- **Everything else stays.** Width 30 rem, cards 4.9–5.9 rem, translucent glass look, TMDB mark, the scroll fix from 0.5.3.0, tabs, focus, and controls are unchanged. On narrow displays the sheet remains a full-width bottom sheet.

## Starting point

After 0.5.2.0/0.5.3.0, the left translucent sheet sat above the control bar but came too close to the lower picture area or the controls on some displays. The request was to keep the left position and move the sheet further up without shifting it into the middle of the player.

## Details

### 1. Position in `src/Web/player.js`

`#sxr-sheet` now uses:

- `left:max(.75rem,env(safe-area-inset-left))` (unchanged),
- `right:auto` (unchanged),
- `bottom:max(8rem,env(safe-area-inset-bottom))` (previously `max(4.75rem,env(safe-area-inset-bottom))`),
- `max-height:min(40vh,calc(100dvh - 9.25rem))` (previously `min(40vh,calc(100dvh - 5.75rem))`).

The mobile variant up to 34 rem wide remains a bottom sheet with `bottom:0` and at most 70 vh height; the short-display variant up to 30 rem high remains. No other CSS rules were changed.

### 2. Tests

The DOM tests check the new bottom offset of `8rem` and the adjusted height limit `min(40vh,calc(100dvh - 9.25rem))`. The number of tests remains **46**; all existing tests, including the wheel test from 0.5.3.0, stay green.

## Tests and evidence

| Check | Result |
|---|---|
| Web tests (jsdom) | **46/46 passed** |
| .NET full suite | **123/123 passed** (with optional fixtures) |
| Python face worker | **14/14 offline/protocol tests passed** (unchanged; optional model inference tests not run separately) |
| Installer checks without a real Jellyfin | **8/8 passed** (5× `bash -n`, 160 helper checks, 473 sandbox checks; real Jellyfin test not run in this pass) |
| Release solution build | **0 errors**, DLL version **0.5.4.0** |
| Live rollout | The updated player was stored in the JS Injector; no new playback was started in the real Jellyfin player for 0.5.4.0. |

**Not tested / open:**

- no new playback in the real Jellyfin player for 0.5.4.0; the position was checked via DOM tests and the offset value, not observed again with running video;
- no calibrated accuracy for face recognition, masks, or twins;
- no automatic mapping of masked characters from video frames;
- no change to Swiftfin, Jellyfin Android, Streamyfin, Wholphin, or Jellyfin Desktop;
- no change to TMDB attribution; legal review remains the operator's responsibility.

## Publication and history

Released with tag `v0.5.4.0`; package, manifest, and checksums are in [`repository/`](../repository/README.en.md). The previous states 0.5.3.0, 0.5.2.0, 0.5.1.0, 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0, and 0.2.0.0 remain in the manifest as history.
