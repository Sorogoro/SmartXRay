**English** · [Deutsch](README.md) · [Back to README](../README.md)

# Jellyfin plugin repository

This folder provides the Smart X-Ray plugin as a Jellyfin plugin repository. The actual source code development takes place in the rest of the repository; only the artifacts provided for Jellyfin 12.4 are located here.

**Current state:** **0.5.4.0 is released.** `manifest.json`, `SHA256SUMS`, and `SmartXRay-0.5.4.0.zip` are available; the manifest lists **0.5.4.0 as the current version**. Tag `v0.5.4.0` marks this state; **0.5.3.0, 0.5.2.0, 0.5.1.0, 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0, and 0.2.0.0 remain as history**. The previous tag `v0.5.3.0` marks the prior state.

## Adding in Jellyfin

1. As an administrator in the Jellyfin dashboard, open **Plugins → Repositories**.
2. Enter this as the repository URL:

   `https://raw.githubusercontent.com/Sorogoro/SmartXRay/main/repository/manifest.json`

3. Save it and search the plugin catalog for **Smart X-Ray**.
4. Install **Smart X-Ray 0.5.4.0** and restart Jellyfin if the dashboard asks you to.

The URL points to the manifest in this repository. A Git repository link or a commit link does not work in Jellyfin; Jellyfin expects the JSON manifest file.

Note: In Jellyfin 12.4, it may be necessary to restart the server once after adding or changing the repository URL before the plugin catalog loads the new source. After the plugin installation, a restart is required to activate the plugin. The repository installation was tested with a fresh Jellyfin 12.4.0 instance for 0.4.0.0 (manifest loaded, ZIP verified against its MD5 checksum, extracted, and the plugin loaded as **Active** after the restart). For 0.5.1.0, the plugin was installed and activated in a production Jellyfin 12.4 instance; the compact player view and TMDB mark were checked there with real video. For 0.5.2.0, package, manifest, and checksums were built and published with tag `v0.5.2.0`; the left-anchored translucent player look was checked with the real CSS in Firefox and stored in the JS Injector. For 0.5.3.0, package, manifest, and checksums were built and published with tag `v0.5.3.0`; the scroll fix was checked by DOM tests with a document-level wheel listener like Jellyfin Web and stored in the JS Injector. For 0.5.4.0, package, manifest, and checksums were built and published with tag `v0.5.4.0`; the increased clearance above the control bar was checked by DOM tests and stored in the JS Injector. A fresh catalog installation with a server restart is not documented for 0.5.2.0, 0.5.3.0, and 0.5.4.0. The concrete checksums are in `manifest.json` and `SHA256SUMS`; this guide invents none.

The manifest lists **0.5.4.0 as the current version**. **0.5.3.0, 0.5.2.0, 0.5.1.0, 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0, and 0.2.0.0 are retained as older versions**. Jellyfin selects based on version and target ABI.

The English guides are maintained in the source repository; the plugin ZIP contains the German guides.

## Contents

- `manifest.json` – Jellyfin plugin catalog with plugin ID, versions, target ABI `12.4.0.0`, download URLs, and MD5 checksums. The manifest lists **0.5.4.0** as current; 0.5.3.0, 0.5.2.0, 0.5.1.0, 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0, and 0.2.0.0 are the previous versions. Tag `v0.5.4.0` marks the state.
- `SmartXRay-0.5.4.0.zip` – published 0.5.4.0 package (DLL, `meta.json`, icon, web player script, documentation, examples, and Python worker). The DLL is located directly at the archive root for the Jellyfin installer.
- `SmartXRay-0.5.3.0.zip`, `SmartXRay-0.5.2.0.zip`, `SmartXRay-0.5.1.0.zip`, `SmartXRay-0.5.0.0.zip`, `SmartXRay-0.4.1.0.zip`, `SmartXRay-0.4.0.0.zip`, `SmartXRay-0.3.0.0.zip`, `SmartXRay-0.2.0.0.zip` – previous versions for history, provided they are offered in the manifest.
- `SHA256SUMS` – additional SHA-256 checksums for the files located here.

The brand image is located in the repository root in two versions: `icon.png` (square, 1024 × 1024) and `logo.png` (16:9, 1024 × 576). `logo.png` is used in the GitHub README, as the Jellyfin bitmap in the package, and in `imageUrl`. Both show the same motif; the 16:9 version takes into account the cropping with which Jellyfin displays plugin images.

**Face recognition.** It is optional and off by default. The plugin package contains the worker and the setup scripts, but no Python environment and no models. Since 0.4.0.0, it uses reference images from several sources: by default Jellyfin portraits and the legacy cache (provenance unverified, can be switched off), plus admin uploads with rights confirmation and – only under an express written special agreement outside the standard API terms and with `SMARTXRAY_TMDB_FACE_REFERENCES=1` set – TMDB portraits; the environment variable is self-attestation, and the software does not verify the agreement. Up to 8 references are stored per identity; per analysis, up to 64 reference images from up to 64 actors are used. Since 0.4.1.0, the service remembers fetch attempts per person, rotates empty galleries out of the batch of 16, tops up partial fetches after a cooldown, and cleans up expired TMDB references at startup and in the background. TMDB additional persons become candidates only while the TMDB display is active and the face gate is fully open. Setup is described in [docs/Gesichter.en.md](../docs/Gesichter.en.md) in the source folder and in `docs/Gesichter.md` in the installed plugin folder.

**TMDB.** The optional TMDB display is off by default. It supplements display cast and portraits only, supplies no scene times, and never uses display portraits as a face reference. The TMDB face reference source is a separate path, switched off by default. The TMDB API terms prohibit ML/AI use in §1.C and provide no standard permission for it; use is permitted only under an express written special agreement outside the standard API terms. The software does not verify it; `SMARTXRAY_TMDB_FACE_REFERENCES=1` is self-attestation. §1.C also prohibits derivatives; the treatment of embeddings and excerpts is unclear. TMDB content that reaches the system indirectly via Jellyfin images, the legacy cache, or admin uploads is not covered by the gates; that is not a circumvention, but it remains a rights risk. On revocation or unclear provenance, all references including files and backups must be deleted, not only `source='tmdb'`. API clients that display TMDB data must include the logo and mandatory text themselves in a permanently visible place; the complete mandatory text is permanently visible in the admin area (risk for the player and third-party clients). The operator needs their own key and bears attribution and usage obligations; details are in [docs/TMDB.en.md](../docs/TMDB.en.md) in the source repository and in `docs/TMDB.md` in the installed plugin folder. In the dashboard, **Quellen und Lizenzen** (Sources and licenses) shows the TMDB logo and the mandatory text; for TMDB content, the player shows a compact logo with an info control that expands the mandatory text.

## Installer

For native Ubuntu/Debian installations with systemd, [`deploy/install.sh`](../deploy/install.sh) is available. The installer adds this repository, installs the current version through the Jellyfin API, sets up optional face recognition, and checks the service. It enables neither face recognition nor reference sources, sets no TMDB key, and does not set `SMARTXRAY_TMDB_FACE_REFERENCES`.

The tag `v0.5.4.0` is released. The installer script is unchanged from 0.4.0.0. Usage:

```bash
curl -fsSL -o /tmp/smartxray-install.sh \
  https://raw.githubusercontent.com/Sorogoro/SmartXRay/v0.5.4.0/deploy/install.sh
less /tmp/smartxray-install.sh
sudo bash /tmp/smartxray-install.sh --dry-run
sudo bash /tmp/smartxray-install.sh
```

The tag pins the installer script; the plugin version comes from the manifest. To pin the installed plugin version, use `--plugin-version 0.5.4.0`. Options, rollback, and test limits are described in [the installer guide](../deploy/README.en.md). The installer is unchanged from 0.3.0.0 and selects the newest compatible version from the manifest unless a version is pinned. It is the alternative to manual selection in the Jellyfin plugin catalog; both paths install the same repository package.

## Updating

For a new version:

1. Build the plugin release and check the fixed version in `Directory.Build.props` as well as the plugin DLL.
2. Create a new package `SmartXRay-<Version>.zip` with the DLL, `meta.json`, `logo.png`, and the accompanying files at the archive root. The `meta.json` must contain the matching version and `targetAbi`.
3. Create a new entry in `manifest.json` under `versions`; `checksum` is the MD5 sum of the ZIP. Jellyfin supports only MD5 at this point. Older entries can remain as history; the current version is authoritative.
4. Update the package, manifest, icon, and checksums and commit them together.

The MD5 checksum in the manifest is the integrity check enforced by Jellyfin. The additional SHA-256 values in `SHA256SUMS` serve as an independent check.
