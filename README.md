<p align="right"><strong>English</strong> · <a href="README.de.md">Deutsch</a></p>

<p align="center"><img src="logo.png" alt="Smart X-Ray logo" width="330"></p>

# Smart X-Ray

Smart X-Ray is an independent, early-stage Jellyfin plugin for on-demand cast, roles and documented voices. It works without a library-wide scan.

## Features

- **On-demand scene detection.** Imports, sidecars or an optional catalog supply unverified scene data; otherwise local face matching checks one requested 60-second window.
- **Local and lean.** Trickplay previews are preferred; FFmpeg sampling is opt-in.
- **X-Ray panel.** Hover or click for cast, roles and voices for the active audio track. Sampled faces are processed; only cast candidates are named. Original/dub credits come from scene data or manual corrections, not voice recognition.
- **Optional metadata.** TMDB adds missing cast, roles and portraits for display only; no scene times or voices.

<p align="center"><img src="docs/player.png" alt="X-Ray panel with synthetic demo data" width="800"></p>

## Compatibility and installation

Current version 0.4.0.0 requires Jellyfin Server 12.4.0 (.NET 10) and Jellyfin Web 12.4, not 10.11.

1. Add the [plugin repository](https://raw.githubusercontent.com/Sorogoro/SmartXRay/main/repository/manifest.json) under **Plugins → Repositories**.
2. Install Smart X-Ray and restart Jellyfin.
3. Review libraries (all included by default) and enable features under **Plugins → Smart X-Ray**; external retrieval, local analysis, face matching and TMDB start off.
4. Load `src/Web/player.js` in Jellyfin Web or via JavaScript Injector. Face recognition needs a Python worker and models.

Manual: [INSTALL.md](INSTALL.md). Ubuntu/Debian: [deploy/README.md](deploy/README.md); review and `--dry-run` first.

## Privacy, limitations and rights

Face-match scores are similarities, not probabilities; commercial-media accuracy is unverified. Reference images are personal data, possibly biometric special-category data. Jellyfin/legacy portraits are enabled references by default with unverified provenance; uploads require rights confirmation. Reference images, checked windows and matches are stored; face windows are not auto-deleted. TMDB display is off by default and needs a server-side key; its [terms](https://www.themoviedb.org/api-terms-of-use) prohibit ML/AI use. TMDB face references are opt-in and require self-attested written permission and `SMARTXRAY_TMDB_FACE_REFERENCES=1`. Jellyfin may fetch remote person images.

## Documentation

Guides: [installation](INSTALL.md), [face recognition](docs/Gesichter.md), [TMDB](docs/TMDB.md), [web player](docs/Web.md), [API](docs/API.md), [plugin repository](repository/README.md) (German).

## License and credits

Code and original graphics are GPL-3.0-only; see [LICENSE](LICENSE). Face models: YuNet (MIT), SFace (Apache-2.0) from OpenCV Zoo. Third-party images keep their rights. Independent implementation inspired by [jobinlawrance/jellyfin-xray](https://github.com/jobinlawrance/jellyfin-xray/tree/10faf6c87192189620ccaa2fff72ac4cd1fecdea)'s reference-portrait approach. Not affiliated with or endorsed by Jellyfin, Amazon or TMDB.

> This program uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.
