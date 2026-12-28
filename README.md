<p align="right"><strong>English</strong> · <a href="README.de.md">Deutsch</a></p>

<p align="center"><img src="logo.png" alt="Smart X-Ray logo" width="330"></p>

# Smart X-Ray

Smart X-Ray is an independent, early-stage Jellyfin plugin that shows cast, roles and documented voices for the current scene. It works on demand, without a library-wide scan.

> **Release status.** **0.5.4.0** is released on `main`, tagged `v0.5.4.0`, and available through the plugin repository. The package includes the in-scene player tab, extended character/voice model, and masked-character and twin handling. Version 0.5.2.0 anchors the scene sheet at the lower left and gives the sheet, cards, and X-Ray panel a translucent glass look; 0.5.3.0 fixes wheel scrolling in the X-Ray lists changing the video volume; 0.5.4.0 raises the sheet further above the control bar (8 rem instead of 4.75 rem). See the [0.5.4.0 change report](docs/Änderungsbericht-0.5.4.0.en.md) and the [in-scene, character and voice guide](docs/Szenen.en.md).

## Features

- **On-demand scene data.** Imported timelines, sidecars, or an optional catalog are used first; otherwise local face matching checks one 60-second window.
- **Local and lean.** Trickplay images are preferred; FFmpeg sampling is opt-in.
- **X-Ray panel.** Cast, roles, and documented voices for the active audio track; no voice recognition.
- **In-scene tab (0.5.0.0).** A native-player-styled sheet adds an **In dieser Szene** (English: *In scene*) tab with horizontal performer cards and an X-Ray list alongside it. The existing hover and pin panel remains available. Only the HTML5 player in Jellyfin Web 12.4 is integrated and tested.
- **Compact, translucent display (0.5.2.0).** The scene sheet sits at the lower left above the controls, is 30 rem wide, and is at most 40 vh high; its cards are down to 4.9–5.9 rem. Sheet, cards, and X-Ray panel use a transparent glass look with blur instead of solid dark surfaces; the mandatory text stays expandable and is permanently visible in the administration.
- **Scroll without volume changes (0.5.3.0).** Mouse-wheel events over the X-Ray list, the scene sheet, the hover panel, and the host panel stay within the overlay. The lists keep scrolling natively; the video volume no longer changes.
- **More clearance above the control bar (0.5.4.0).** The scene sheet stays on the left but sits 8 rem above the bottom edge (previously 4.75 rem), so it no longer reaches into the control bar or the lower picture area. Width, cards, glass look, and TMDB mark are unchanged.
- **Character-aware cast (0.5.0.0).** Character IDs, aliases, multiple roles per performer, multiple performers per role and explicit twin groups. Masked/costumed assignments are marked as estimates unless explicitly confirmed.
- **More voice data (0.5.0.0).** Several original and dub voices per role and language are displayed, following the active audio track. Missing speakers remain empty; no voice is guessed or fetched automatically.
- **Optional metadata.** TMDB adds missing cast, roles, and portraits for display only.

<p align="center"><img src="docs/player.png" alt="X-Ray panel with synthetic demo data" width="800"></p>

## Supported apps

The plugin provides a server API and a Jellyfin Web player script (`src/Web/player.js`); it ships no native client code.

| App | Status | Notes |
| --- | --- | --- |
| Jellyfin Web 12.4 | Supported, tested | Needs `player.js`; hover opens the panel, click pins it. Version 0.5.0.0 adds the OSD button and player sheet with capsule tabs; 0.5.1.0 compacts the sheet and panel; 0.5.2.0 anchors the sheet at the lower left and makes the sheet and panel translucent; 0.5.3.0 contains wheel events so list scrolling does not change the volume; 0.5.4.0 raises the sheet further above the control bar. The stock 12.4 player has no Info/Chapters/Queue tab bar. |
| Jellyfin Android | Untested; not integrated | Native ExoPlayer is the default; “Web player” mode with the HTML5 player is only an option. Native and external players get no X-Ray overlay and would need app code. |
| Swiftfin | Not integrated | Its SwiftUI player already has **Info / Chapters / Queue** supplement tabs. An additional “In scene” tab would be a Swiftfin app change (PR/fork), not a server-plugin injection. Untested. |
| Streamyfin | Not integrated | Its React Native player uses separate overlays/sheets, not that tab bar. Needs its own app implementation. |
| Wholphin | Not integrated | Android TV app with separate Chapters and Queue overlays; no integration or test in this repository. |
| Jellyfin Desktop (formerly Jellyfin Media Player) | Untested; not integrated | Qt WebEngine plus libmpv. The MPV path exposes no HTML5 `<video>`, so the current web script does not apply there. |
| Other TV, desktop, cast, and third-party clients | Not integrated; no guaranteed support | Custom UIs can use the authenticated API with media ID, position, and audio track. |

Only Jellyfin Web 12.4 is tested. The Info/Chapters/Queue triad is verified only in Swiftfin; none of the examined upstream clients ships an “In scene” tab. See [web player and clients](docs/Web.en.md) and [in-scene integration](docs/Szenen.en.md).

## Installation

Jellyfin Server **12.4.0** with .NET 10 and Jellyfin Web **12.4** are required; Jellyfin 10.11 is not supported. Current published package: **0.5.4.0**; see the [0.5.4.0 change report](docs/Änderungsbericht-0.5.4.0.en.md). **0.5.3.0, 0.5.2.0, 0.5.1.0, 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0, and 0.2.0.0 remain available as history.**

1. In the Jellyfin dashboard, open **Plugins → Repositories**, add this URL, and save:

   ```text
   https://raw.githubusercontent.com/Sorogoro/SmartXRay/main/repository/manifest.json
   ```

2. Open the plugin catalog, install **Smart X-Ray 0.5.4.0** (or the newest version offered by the repository), and restart Jellyfin. Restart after adding the repository if it does not appear.
3. Open **Plugins → Smart X-Ray**, review the libraries (all included by default), enable features, and save. External retrieval, local image analysis, face matching, and TMDB start off.
4. Add the panel to Jellyfin Web: copy `src/Web/player.js` from the installed plugin directory to the Jellyfin Web directory as `smart-xray.js` and include `<script defer src="smart-xray.js"></script>` before `</body>`, or load it through the separate JavaScript Injector. The plugin does not modify Jellyfin Web files.
5. Optional face recognition needs a separately installed Python environment and models; the package contains the worker scripts, but no Python environment or models. See [face recognition](docs/Gesichter.en.md).

The plugin interface is currently in German. The guides quote those labels in German with English glosses.

Manual installation and upgrades: [INSTALL.en.md](INSTALL.en.md). Optional native Ubuntu/Debian installer: [deploy/README.en.md](deploy/README.en.md); download and review it, use `--dry-run` first, and never pipe it into a shell. It rejects Docker, sets up the face worker, and enables no face recognition or TMDB features.

## How it works

1. **Scene data first.** Existing timelines from imports, `.smartxray.json` sidecars, or an optional catalog are used first; imported content is not verified.
2. **Local analysis on demand.** Without scene data, face matching checks one requested 60-second window, triggered by playback events or **Minute prüfen** (Check minute) in the administration. Titles with scene data are skipped; no library scan runs.
3. **Trickplay first.** Existing Trickplay images are used; no new previews are generated. A hit needs two observations 0.5–12 s apart, so galleries with tile intervals above 12 s are skipped. FFmpeg sampling is opt-in when previews are missing or insufficient.
4. **Estimates.** Face matches are marked **Geschätzt** (Estimated) and are flagged `estimated: true` in the API; scores are cosine similarities, not probabilities, and commercial-media accuracy is unverified. Only cast candidates are named; sampled faces are processed.
5. **Optional TMDB.** TMDB adds missing cast, roles, and portraits for display only; it supplies no scene times or voices. TMDB face references are separate and opt-in.
6. **Voices follow the audio track.** Original and dub voices appear for the active audio track when documented in imported scene data or entered manually. Several speakers per role and language are preserved. Smart X-Ray does not recognize speakers or infer voices from faces, roles, or TMDB, and it does not fetch a voice database automatically; without a reported language, no dub voice is shown.
7. **Characters, masks and twins (0.5.0.0).** Imported `characters` and credited-role fields distinguish characters, performers and twins without merging similar faces. A costume or mask never proves a performer; an unconfirmed masked assignment is delivered as `assignmentCertainty: "estimated"`. A face match cannot choose one role when a performer is credited as several distinct characters.

## Privacy, limitations and rights

Face-match scores are similarities, not probabilities; commercial-media accuracy is unverified. Reference images are personal data and may be biometric special-category data. Jellyfin and legacy portraits are enabled reference sources by default with unverified provenance; opening a title in the administration can fetch and copy them even while face matching is off. Uploads require rights confirmation. Reference images, checked windows, and matches are stored; face windows do not expire automatically. TMDB display is off by default and needs a server-side key. Its [terms](https://www.themoviedb.org/api-terms-of-use) prohibit ML/AI use, including training, and do not provide a standard permission for it. TMDB face references are opt-in and must not be used unless an express written special agreement outside the standard API terms has been obtained; the software does not check it, and `SMARTXRAY_TMDB_FACE_REFERENCES=1` is only self-attestation. TMDB portraits can also reach local matching indirectly through Jellyfin images, the legacy cache, or admin uploads; the gates do not cover that path. TMDB references expire after 150 days and are removed at startup and in the background; when references are removed, all completed face windows are discarded. TMDB-only extra candidates require both the TMDB display and the full face gate; switching the display off discards completed windows containing `tm-` extras.

The 0.5.0.0 character and voice extension adds no library scan and no new outbound transfer. Videos, character images, face references and embeddings stay local. Character images are display images, not biometric references, and are not passed to face recognition automatically. Voice actors and alternative character names must come from authorised, documented imports or manual assignments; the plugin neither verifies those claims nor fills missing speakers by guessing. A twin margin of 0.15 is a safety rule for local estimates, not a guarantee of identifying twins correctly.

## Documentation

Every guide has a language switch at the top.

| Area | Guides |
| --- | --- |
| Setup | [Manual installation](INSTALL.en.md) · [Ubuntu/Debian installer](deploy/README.en.md) · [Plugin repository](repository/README.en.md) |
| Clients and use | [In-scene tab, characters and voices](docs/Szenen.en.md) · [Web player and clients](docs/Web.en.md) · [Face recognition](docs/Gesichter.en.md) · [TMDB](docs/TMDB.en.md) · [Alternate cuts](docs/Analyse.en.md) · [Scene catalog](docs/Dienst.en.md) |
| Reference | [API](docs/API.en.md) · [Architecture](docs/Architektur.en.md) · [Benchmarks](docs/Benchmarks.en.md) · [Comparison](docs/Vergleich.en.md) |
| Project | [Source analysis](docs/Bestand.en.md) · [0.5.4.0 change report](docs/Änderungsbericht-0.5.4.0.en.md) · [0.5.3.0 change report](docs/Änderungsbericht-0.5.3.0.en.md) · [0.5.2.0 change report](docs/Änderungsbericht-0.5.2.0.en.md) · [0.5.1.0 change report](docs/Änderungsbericht-0.5.1.0.en.md) · [0.5.0.0 change report](docs/Änderungsbericht-0.5.0.0.en.md) · [0.4.1.0 change report](docs/Änderungsbericht-0.4.1.0.en.md) · [0.4.0.0 change report](docs/Änderungsbericht-0.4.0.0.en.md) · [Installer tests](tests/installer/README.en.md) |

## License and credits

Copyright © 2026 Smart X-Ray contributors. Code and original graphics are GPL-3.0-only; see [LICENSE](LICENSE). Face models: YuNet (MIT), SFace (Apache-2.0) from OpenCV Zoo. Third-party images keep their rights. Smart X-Ray builds on ideas from [jobinlawrance/jellyfin-xray](https://github.com/jobinlawrance/jellyfin-xray/tree/10faf6c87192189620ccaa2fff72ac4cd1fecdea), especially its approach to reference portraits; see the [source analysis](docs/Bestand.en.md), the [0.4.0.0 change report](docs/Änderungsbericht-0.4.0.0.en.md), the [0.4.1.0 change report](docs/Änderungsbericht-0.4.1.0.en.md) and the [0.5.0.0 change report](docs/Änderungsbericht-0.5.0.0.en.md) for provenance. Not affiliated with or endorsed by Jellyfin, Amazon or TMDB.

> This program uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.
