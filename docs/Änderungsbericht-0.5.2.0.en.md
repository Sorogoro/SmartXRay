**English** · [Deutsch](Änderungsbericht-0.5.2.0.md) · [Back to README](../README.md)

# Smart X-Ray 0.5.2.0 change report

**Version:** 0.5.2.0 (base 0.5.1.0) · **Date:** 2026-12-28 · **Status:** released

This report describes the new position and translucent glass look of the player's scene display. It is a technical assessment, **not legal advice**.

> **Release status.** 0.5.2.0 is published on `main` and tagged `v0.5.2.0`. Package `SmartXRay-0.5.2.0.zip`, `manifest.json`, and `SHA256SUMS` are available in the repository directory. The concrete MD5/SHA-256 values are in `repository/manifest.json` and `repository/SHA256SUMS`, not in this document. **0.5.1.0, 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0, and 0.2.0.0 remain as history.**

## Summary

0.5.2.0 is a player-only visual change. Scene, face, and TMDB logic, the API, the database, and the package structure are unchanged.

- **Sheet at the lower left.** The scene sheet no longer sits centred at the bottom; it is anchored at the lower left above the control bar. It is at most 30 rem wide (previously 48 rem) and 40 vh high (previously 62 vh); on narrow displays it remains a full-width bottom sheet.
- **Smaller and denser.** Cards are 4.9–5.9 rem wide (previously 6.75–8.5 rem); base typography, padding, portrait areas, and the X-Ray list in the sheet are further condensed.
- **Translucent glass look.** The sheet and the hover/pin panel use a semi-transparent gradient with `backdrop-filter` (blur and slight saturation) instead of nearly opaque dark surfaces. Cards no longer have their own card body: portrait, name, and role sit directly on the glass surface. Hover and expanded cards get only a subtle light surface.
- **Readability is kept.** A dark base tone, blur, and light text shadows keep text readable over bright scenes. Tabs and the close button remain at least 44 px high; focus rings, keyboard operation, horizontal scrolling, and `prefers-reduced-motion` are preserved.
- **TMDB attribution remains.** The compact TMDB logo with its info control, the expandable mandatory text, and the permanent notice in the administration under **Quellen und Lizenzen** (Sources and licenses) are unchanged. The transparent look does not remove attribution.

## Starting point

The 0.5.1.0 display placed the scene sheet centred at the bottom and had already reduced card sizes. The requested look places the scene display at the **lower-left edge** – where Prime Video shows its X-Ray overlay – and makes it more compact and translucent instead of a solid dark box.

The scene display still appears only when the user chooses the OSD button **Szene** (Scene). As before, the sheet is an overlay above the video and changes no Jellyfin Web files.

## Details

### 1. Position and size

`src/Web/player.js` positions `#sxr-sheet` with `left:max(.75rem,env(safe-area-inset-left))`, `right:auto`, and `bottom:max(4.75rem,env(safe-area-inset-bottom))`. The sheet therefore sits at the lower left above the OSD control bar. It is sized to `min(30rem,calc(100vw - 1.5rem))` and capped at `min(40vh,calc(100dvh - 5.75rem))`. The card width is `clamp(4.9rem,7.4vw,5.9rem)`; the sheet's base font size is `.82rem`.

On displays up to 34 rem wide, the sheet remains a full-width bottom sheet (at most 70 vh high, cards up to 6.1 rem). On very short displays, the existing compact variant with smaller cards applies.

### 2. Translucent glass look

- `#sxr-sheet` uses `linear-gradient(140deg,rgba(10,16,24,.60),rgba(4,7,11,.38))` with `backdrop-filter:blur(16px) saturate(1.25)` (including the `-webkit-` variant).
- `#sxr-panel` was aligned to the same style with `rgba(10,16,24,.62)` to `rgba(4,7,11,.42)`.
- `.sxr-card` has `background:transparent` and no border. The portrait (`.sxr-card-media`) keeps rounded corners; name, role, and voices sit on the glass surface without a card box. Hover and `aria-expanded=true` show a faint light surface.
- `.sxr-card-detail` keeps only a thin divider; the header, card texts, and the X-Ray list receive restrained text shadows for contrast on bright imagery.

The scroll-snap cards, capsule tabs, keyboard control, and focus handling are unchanged. Tabs and the close button remain at least 44 px high.

### 3. Tests

The DOM tests additionally check the new lower-left anchoring (without centring), the distance above the control bar, the 30 rem width, the 40 vh height cap, the smaller card width, the transparent sheet and panel background, the blur, and the box-less `.sxr-card` style. The number of DOM tests remains 45.

## Tests and evidence

| Check | Result |
|---|---|
| Web tests (jsdom) | **45/45 passed** |
| .NET full suite | **123/123 passed** (with optional fixtures) |
| Python face worker | **14/14 offline/protocol tests passed** (unchanged; optional model inference tests not run separately) |
| Installer checks without a real Jellyfin | **8/8 passed** (5× `bash -n`, 160 helper checks, 473 sandbox checks; real Jellyfin test not run in this pass) |
| Release solution build | **0 errors**, DLL version **0.5.2.0** |
| Visual check | Real CSS in Firefox at 1600×900 over a bright movie background: sheet at the lower left above the control bar, translucent surfaces, readable text; the X-Ray panel uses the same glass style. The updated player was stored in the JS Injector on the production instance; a fresh catalog installation with a server restart is not documented. |

**Not tested / open:**

- no calibrated accuracy for face recognition, masks, or twins;
- no automatic mapping of masked characters from video frames; the existing timeline for Spider-Man: Brand New Day does not list Tom Holland at the examined masked positions;
- no change to Swiftfin, Jellyfin Android, Streamyfin, Wholphin, or Jellyfin Desktop;
- the translucent look can be weaker on very bright, busy scenes than on dark ones; blur, a dark base tone, and text shadows mitigate this but do not replace an individual contrast check;
- no legal review of the transparent TMDB mark; the operator must verify compliance with the TMDB terms for every client used.

## Publication and history

Released with tag `v0.5.2.0`; package, manifest, and checksums are in [`repository/`](../repository/README.en.md). The previous states 0.5.1.0, 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0, and 0.2.0.0 remain in the manifest as history.
