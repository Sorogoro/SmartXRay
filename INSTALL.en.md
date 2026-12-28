**English** · [Deutsch](INSTALL.md) · [Back to README](README.md)
> The Smart X-Ray interface is currently in German. UI labels are quoted in German with English glosses in parentheses.

# Installing Smart X-Ray 0.4.0.0 on Ubuntu

**The target version is Jellyfin Server 12.4.0 with Jellyfin Web 12.4 and .NET 10.** The package is unsuitable for Jellyfin 10.11. The plugin uses the server-supplied libraries for SQLite. No SDK is required for installation. Local image analysis for scene matching requires Jellyfin's FFmpeg and is off by default. The optional local face recognition requires a separately set up Python worker with OpenCV and two model files; it is also off by default. Full setup is described in the [face recognition guide](docs/Gesichter.en.md). The optional TMDB display is off by default, requires a server-side key, and provides only cast and portraits; see the [TMDB guide](docs/TMDB.en.md). TMDB face references are a separate source from the display, also off by default; they require express written TMDB permission and the server environment variable `SMARTXRAY_TMDB_FACE_REFERENCES=1`.

The steps apply to the [native package installation](https://jellyfin.org/docs/general/server/plugins/#manual) with the `jellyfin` user and the default directory `/var/lib/jellyfin/plugins`. If the data directory differs, use the path actually configured. Choose a time without ongoing playback for the installation.

**Upgrade from 0.3.0.0.** The database migration is additive: `face_references` is added and `PRAGMA user_version` is set to 4; scenes, voice corrections, face windows, the TMDB display cache, and metadata are retained. Before upgrading, back up the data folder (in particular `<DataPath>/smart-xray/`) and the plugin configuration. The worker setup (venv, models, `SMARTXRAY_FACE_HOME`) remains unchanged and does not need to be repeated. A rollback to 0.3.0.0 after the migration has not been tested as a supported path.

## One-command installer (native Ubuntu/Debian, systemd)

For a native Jellyfin server with systemd, [`deploy/install.sh`](deploy/install.sh) can handle the installation. The installer adds the plugin repository, installs or updates Smart X-Ray through the Jellyfin API, backs up old plugin folders, sets up the face worker under `/opt/smart-xray/face`, sets `SMARTXRAY_FACE_HOME` through a systemd drop-in, restarts Jellyfin, and checks the status, version, `faceReady`, and a worker smoke test. It does **not** enable face recognition, does not change any plugin settings, sets **no TMDB key**, and does **not** set `SMARTXRAY_TMDB_FACE_REFERENCES`. It does not enable any reference source. Docker/containers are rejected. The installer is unchanged for 0.4.0.0: it works on a manifest basis and contains no 0.4-specific steps.

Prerequisites, options such as `--dry-run`, rollback, and test limits are documented in the [installer guide](deploy/README.en.md). The installer reads the admin username visibly and the password hidden (without echo) via `/dev/tty`; there are no password, token, or key arguments.

The installer is available through tag `v0.4.0.0`. To review and run it:

```bash
curl -fsSL -o /tmp/smartxray-install.sh \
  https://raw.githubusercontent.com/Sorogoro/SmartXRay/v0.4.0.0/deploy/install.sh
less /tmp/smartxray-install.sh
sudo bash /tmp/smartxray-install.sh --dry-run
sudo bash /tmp/smartxray-install.sh
```

The tag pins the installer script; the plugin version comes from the manifest. Use `--plugin-version 0.4.0.0` to pin the version. Further steps and options are in the [installer guide](deploy/README.en.md#downloading-and-running-the-installer). Do not pipe the script directly into a shell.

## Manual installation from the repository package

The package `SmartXRay-0.4.0.0.zip` is available in the Jellyfin plugin repository alongside `manifest.json`, `SHA256SUMS`, and the previous versions; the manifest lists 0.4.0.0 as the current version, while 0.3.0.0 and 0.2.0.0 remain as history. The files are at the archive root; the ZIP contains no parent plugin folder. Download the ZIP and `SHA256SUMS` from the repository directory and verify the SHA-256 checksum. Jellyfin uses the MD5 checksum in the manifest when installing through the plugin catalog.

1. Check the server version through the dashboard or `dpkg-query -W jellyfin-server`. Download the ZIP and verify the SHA-256 checksum.
2. **Back up before upgrading:** stop Jellyfin and back up the data folder (in particular `<DataPath>/smart-xray/`) as well as the plugin configuration. The database migration is additive, but a rollback to 0.3.0.0 after the migration has not been tested as a supported path.
3. Extract as a normal user and copy the contents into the plugin folder `Smart X-Ray_0.4.0.0`. For an update, first back up old plugin folders outside `plugins`. Leave only one copy of the same plugin ID in the plugin directory.
4. Restart Jellyfin. From the restart onward, the administration page is available.

```bash
(
  set -eu
  pkg=SmartXRay-0.4.0.0.zip
  grep -F "  $pkg" SHA256SUMS | sha256sum --check -
  staging=$(mktemp -d)
  unzip -q "$pkg" -d "$staging"
  test -f "$staging/Jellyfin.Plugin.SmartXRay.dll"
  plugin="Smart X-Ray_0.4.0.0"
  target=/var/lib/jellyfin/plugins
  sudo test ! -e "$target/$plugin"
  sudo mkdir -p "$target/$plugin"
  sudo cp -R "$staging/." "$target/$plugin/"
  sudo chown -R jellyfin:jellyfin "$target/$plugin"
  sudo systemctl restart jellyfin
  sudo systemctl is-active jellyfin
  printf 'Installiertes Plugin in %s\n' "$target/$plugin"
)
```

In the dashboard under **Plugins → Smart X-Ray**, check the status. If the plugin is missing, check the messages with `sudo journalctl -u jellyfin -n 150 --no-pager`. In particular, watch for the loaded version, write permissions of the service account for the data folder, and duplicate plugin folders. For an update from 0.3.0.0, remove old plugin folders (e.g. `Smart X-Ray_0.3.0.0`) from `plugins` before restarting or back them up outside. The local database remains in the data folder and is extended additively at startup (`face_references`, `user_version=4`; `face_windows` and `tmdb_cache` remain). Existing face results and references are retained; a rollback to 0.3.0.0 has not been tested as a supported path.

## Player and first test

The X-Ray panel requires a separate web step. Either include `src/Web/player.js` as `smart-xray.js` next to `index.html` as described in the [Web guide](docs/Web.en.md#enabling-the-web-player-on-ubuntu), or load the script in the instance through the [JavaScript Injector](docs/Web.en.md#javascript-injector). The Jellyfin service itself does not write files in the web directory. After updating Jellyfin Web or Smart X-Ray, check the integration.

The plugin starts without a full scan. Initially, all libraries are included with their respective Jellyfin rights. Sidecar scene files are read. **External retrieval, local image analysis, local face recognition, TMDB display, and TMDB face references are off.** Libraries, sources, and limits can be restricted in the administration. Set up the optional scene catalog only after deciding which data may be released; the instructions are in the [scene catalog guide](docs/Dienst.en.md).

For a functional test, an artificial 40-second clip with a silent audio track marked as German can be created. The example roles are entirely fictional. Copy the files into a dedicated test folder of an enabled movie library. Do not overwrite any existing video file.

```bash
demo=$(mktemp -d)
/usr/lib/jellyfin-ffmpeg/ffmpeg -v error -f lavfi -i testsrc2=s=640x360:r=12:d=40 \
  -f lavfi -i anullsrc=d=40 -metadata:s:a:0 language=deu \
  -c:v libx264 -threads 1 -c:a aac "$demo/Film.mp4"
cp examples/Film.smartxray.json "$demo/Film.smartxray.json"
printf 'Beide Dateien in %s\n' "$demo"
```

After the normal Jellyfin library scan, open the clip in the web player. Wait a few seconds for the first asynchronous import. At 5 seconds, Mira is visible with her original and German dub voice. At 10 seconds, Kai joins her. At 20 seconds, “Allgemeine Besetzung” (General cast) is shown. If a real movie lacks evidence for a scene, this notice remains accurate. The test clip tests scene import and display, not face recognition.

## Optional face recognition

Local face recognition is independent of scene import, image matching, and TMDB display and is used only for titles without existing scene data. It matches actors already managed in Jellyfin using reference images; unknown people are not recognized. Which reference sources apply and which rights apply are described under [Setting up face references](#setting-up-face-references-0400) and in the [face recognition guide](docs/Gesichter.en.md).

For setup on the server, `face-worker/setup.sh`, `face-worker/setup.ps1`, `face-worker/requirements.txt`, and `face-worker/worker.py` are in the installation folder; `setup.sh` is intended for Linux and `setup.ps1` for Windows. The script sets up a Python environment including verified models under a separate target directory; these files do not belong in the plugin directory. Then set `SMARTXRAY_FACE_HOME` for the Jellyfin service, in the dashboard select the libraries to enable and **Lokale Gesichtserkennung aktivieren** (Enable local face recognition), and verify the setup with **Statistik aktualisieren** (Refresh statistics). Step-by-step instructions, rights, privacy, storage requirements, and rollback: [face recognition guide](docs/Gesichter.en.md).

Without a configured helper program, the administration page reports **Einrichtung fehlt** (Setup missing); the plugin remains fully usable. Face recognition does not start a library scan. It checks only a requested 60-second window, prefers existing Trickplay images, and uses Jellyfin's FFmpeg only when the option is explicitly enabled and previews are missing or insufficient.

## Setting up face references (0.4.0.0)

Since 0.4.0.0, face recognition uses reference images from multiple sources. Setup is optional; without a reference, a person does not appear as a face match. The sources can be switched independently:

| Source | Default | What the admin must do |
|---|---|---|
| Jellyfin portraits and legacy cache | **on** | Check rights; deselect in the dashboard if provenance is unclear. |
| Own reference images (admin upload) | possible | Upload only rights-checked images and set the rights confirmation. |
| TMDB portraits | **off** | Obtain written TMDB permission for biometric matching; set `SMARTXRAY_TMDB_FACE_REFERENCES=1`; enable the switch; key present; in the dashboard **TMDB-Referenzen laden** (Load TMDB references). |

At most **8 references** are stored per identity — across sources; Jellyfin/legacy cache copies count toward this. Each analysis uses up to **64 reference images** from up to **64 actors** (distributed fairly in round-robin). The margin of 0.10 applies between actors.

### 1. Jellyfin portraits and legacy cache (default on)

- The source is active by default (`FaceJellyfinReferences=true`) and retains the previous behavior. Jellyfin person images are localized on demand with `ConvertImageToLocal`; the legacy cache `<DataPath>/smart-xray/portraits/<personGuidN>.jpg` is read.
- **The provenance is unverified.** Jellyfin person images and the legacy cache may come from third-party sources, such as TMDB. The operator checks the rights before use. Anyone who cannot clarify the provenance deselects **Jellyfin-Porträts und Altbestand als Referenzen verwenden** (Use Jellyfin portraits and legacy cache as references) in the dashboard (or sets `faceJellyfinReferences=false` through the settings) and uses only their own uploads.
- On first use, Smart X-Ray creates **managed copies** under `<DataPath>/smart-xray/references/` (`face_references` with source `jellyfin` or `jellyfin-cache`). The originals in Jellyfin and under `smart-xray/portraits/` remain untouched. The copies count toward the limit of 8 and cannot be deleted via the **Löschen** (Delete) button in the administration.
- **One-time import:** Later changes to the Jellyfin image or the legacy cache are not adopted automatically in 0.4.0.0. To update, remove the relevant row in `face_references` and the file under `references/` with the service stopped; on the next use, the current image is copied again.

### 2. Uploading your own reference images (optional)

- In the dashboard under **Plugins → Smart X-Ray**, select a title; in the **Gesichtsreferenzen** (Face references) area, search for the actor.
- Select a file (JPEG, PNG, or WebP, max. 8 MiB; the worker accepts only images with exactly one detected face), optionally enter a note, and set the mandatory confirmation: “Ich habe die Rechte für dieses Bild geprüft und bestätige, dass ich es für den biometrischen Abgleich verwenden darf.” (“I have checked the rights to this image and confirm that I may use it for biometric matching.”)
- **Referenz hochladen** (Upload reference). Without confirmation, the server accepts nothing (400; the interface reports “Ohne bestätigte Rechte kein Upload. Bitte die Rechteprüfung bestätigen.” — “No upload without confirmed rights. Please confirm the rights check.”). At most 8 references are allowed per actor. The file is stored under `<DataPath>/smart-xray/references/`; no paths or image bytes appear in API responses or logs.
- **Löschen** (Delete) removes operator and TMDB references along with the managed file; Jellyfin/legacy cache copies cannot be deleted through the dashboard. After a successful upload or deletion, **all** face windows — including queued and running ones — are discarded; affected windows must be checked again.
- The dashboard does not mark a stored image as unusable. Group photos or unsuitable crops are skipped only in the worker; a missing match is then not an error.
- This confirmation is a self-attestation. It does not replace a rights check; the operator remains responsible for the rights to the images.

### 3. TMDB face references (only with written permission)

**Only proceed if express written TMDB permission for biometric matching is available.** TMDB's standard terms prohibit the use of TMDB content in connection with ML/AI (API Terms §1.C). There is no publicly documented ML permission process. The software cannot verify the permission; the environment variable is a self-attestation by the operator, not proof.

1. **Obtain and retain the permission.** Clarify the form and scope of the permission with TMDB; it should expressly cover biometric matching with TMDB person images and the use of TMDB credits as face candidates. Do not carry out this section without permission.
2. **Set the server environment variable.** It is not a secret, but an express confirmation:

   ```bash
   sudo install -d /etc/systemd/system/jellyfin.service.d
   printf '%s\n' '[Service]' 'Environment="SMARTXRAY_TMDB_FACE_REFERENCES=1"' | \
     sudo tee /etc/systemd/system/jellyfin.service.d/smart-xray-face-refs.conf >/dev/null
   sudo systemctl daemon-reload
   sudo systemctl restart jellyfin
   ```

   Alternatively, add the line `SMARTXRAY_TMDB_FACE_REFERENCES=1` to the existing root-only environment file `/etc/smart-xray/tmdb.env` (see the [TMDB guide](docs/TMDB.en.md)). The variable must have the exact value `1`. It has no effect on its own; the setting and the key must be added.
3. **TMDB key.** A key must be present as described in [Optional TMDB display](#optional-tmdb-display-display-only). The installer sets no key. Never output the key (see [No key output](#no-key-output)).
4. **Enable in the dashboard.** Under **Lokale Gesichtserkennung** (Local face recognition), check the option **TMDB-Porträts zusätzlich als Referenzen verwenden (Standard: aus)** (Also use TMDB portraits as references [default: off]) and click **Einstellungen speichern** (Save settings). If permission or the key is missing, the administration shows a warning; the **TMDB-Referenzen laden** button remains disabled in that case.
5. **Load references.** Select a title and click **TMDB-Referenzen laden** (Load TMDB references) in the **Gesichtsreferenzen** area. Per call, the server loads missing TMDB references for at most 16 candidates with a TMDB ID, at most 6 images per person, valid for 150 days. The response reports `saved` and `skipped`; load again if needed. Without permission, the route responds with 409 and sends no HTTP request to TMDB. TMDB additional persons become candidates only with complete permission; without permission, they remain display-only.
6. **Check.** Run **Minute prüfen** (Check minute) and refresh the statistics. After new references are loaded, **all** face windows — including queued and running ones — are discarded and must be checked again. **Gesichtsergebnisse verwerfen** (Discard face results) discards all windows, but no references.
7. **Revoke permission.** Remove `SMARTXRAY_TMDB_FACE_REFERENCES=1` from the service configuration and turn the setting off; restart Jellyfin. At startup, the service removes completed windows with matches to TMDB additional persons; locally recognized matches remain. Alternatively, run **Gesichtsergebnisse verwerfen**.

Details on the process, limits, separate storage, deletion, and open legal questions are in the [TMDB guide](docs/TMDB.en.md#tmdb-face-references-0400) and the [face recognition guide](docs/Gesichter.en.md#reference-sources-and-rights).

## Optional TMDB display (display only)

The TMDB display supplements missing people and portraits for movies and episodes. It is off by default and provides no scene times; display portraits are never used as face references. The optional TMDB reference source is a separate path (see above). The [TMDB API terms](https://www.themoviedb.org/api-terms-of-use) prohibit use in connection with ML/AI; attribution obligations, a six-month cache limit, and special rules for commercial use also apply. Details: [TMDB guide](docs/TMDB.en.md).

**Attribution.** In the dashboard under **Quellen und Lizenzen** (Sources and licenses), the display shows the TMDB logo and the mandatory text required by the API terms; for TMDB content in the player, the mandatory text appears together with the German notice. The attribution must not be removed or modified. TMDB's FAQ requires attribution in an “About”/“Credits” section and gives a different short form; Smart X-Ray uses the wording of the API terms. Smart X-Ray is not endorsed or certified by TMDB. See the [TMDB guide](docs/TMDB.en.md#legal-limits-and-attribution).

The key is resolved server-side in this order:

1. Environment variable `SMARTXRAY_TMDB_TOKEN` (TMDB v4 bearer token),
2. Environment variable `SMARTXRAY_TMDB_KEY` (TMDB v3 API key, 32 hex characters),
3. Field `TmdbApiKey` in `<PluginConfigurationsPath>/Jellyfin.Plugin.Tmdb.xml` (32 hex characters).

A hard-coded fallback key of the Jellyfin TMDB plugin is not used. The key does not appear in plugin settings, API responses, or logs. The installer sets no key; its read-only check of the Jellyfin TMDB XML is no substitute for configuration. The TMDb configuration page in Jellyfin 12.4.0 offers no key field; in this case, set the key via `SMARTXRAY_TMDB_KEY` in the service environment. The concrete steps are in the [TMDB guide](docs/TMDB.en.md), section “Setting the key on a native Ubuntu/systemd server”. Restart Jellyfin after setting an environment variable. Then in the dashboard enable **TMDB-Besetzung und -Porträts ergänzen (nur Anzeige)** (Add TMDB cast and portraits [display only]), save, and click **Statistik aktualisieren**. The status shows **Aus** (Off), **Bereit** (Ready), **Schlüssel fehlt** (Key missing), or **ungültig** (invalid); **Bereit** is not a live test.

TMDB uses the existing background jobs for opened or played titles; there is no full scan and no separate queue. Credits are used for 30 days without a new fetch; on errors, a valid state remains usable up to the hard limit of 180 days. 404/empty responses are negatively cached for 24 hours; 401/403 lock the key source for 24 hours. Cache and portraits are stored under `<DataPath>/smart-xray/tmdb/` and belong in the backup. Details on deadlines, errors, the image route, attribution, and rollback are in the [TMDB guide](docs/TMDB.en.md).

## No key output

TMDB keys, admin passwords, and session tokens must not appear in arguments, logs, error reports, screenshots, or shell history. For setup and operation:

- **Read keys without echo.** `read -rsp 'TMDB-v3-API-Key: ' K; echo` (without echo), then write and `unset K`. No `--key`/`--api-key` argument, no `export` into a shared shell, no `set -x` in scripts that export keys.
- **Keys in a protected file.** Create `/etc/smart-xray/tmdb.env` with `umask 077` (mode 600) for root and include it via systemd `EnvironmentFile=`. Do not copy the file into backups, tickets, or chat.
- **Do not print a complete environment listing.** `systemctl show jellyfin -p Environment`, `ps e`, `/proc/<pid>/environ`, `env`, or `printenv` can display key values if they were set via `Environment=`. Do not include such output in logs, tickets, or screenshots. For the face setup, it is enough to check in the dashboard whether `SMARTXRAY_FACE_HOME` takes effect; the dashboard shows the TMDB status as **Bereit / Schlüssel fehlt / ungültig** (Ready / key missing / invalid) without the key value.
- **Check targets, do not print them.** Instead of `systemctl show ... Environment`, inspect the systemd configuration with `systemctl cat jellyfin` (with `EnvironmentFile=` it contains no key value) and check the effect in the dashboard.
- **Installer and plugin print nothing.** The installer sets no key and no reference permission; it only prompts for the admin username (visible) and password (hidden). The plugin writes no keys, tokens, image paths, or image bytes to responses or logs. Reference management shows only metadata (provenance, rights, size, expiration, note).
- **Revocation.** If exposure is suspected, revoke the key with the provider, remove the file or environment variable, restart Jellyfin, and reset the 24-hour lock by saving the settings.

## Operation and rollback

- **Data folder.** The cache is at `<DataPath>/smart-xray/cache.db`, commonly `/var/lib/jellyfin/data/smart-xray/cache.db`. The directory contains local corrections, optional character images, the TMDB display cache (`tmdb/portraits/`, `tmdb_cache`), the legacy cache for face references (`portraits/`, originals are only read), and the managed reference images (`references/`, `face_references`). It is not a disposable directory. For a consistent backup with the server stopped, back up the entire directory and the associated plugin XML under `plugins/configurations`. Limit write permissions to the service account. Older backups may still contain deleted references or TMDB content.
- **Resources.** For small systems, initially choose one decoder thread, a 256 MiB FFmpeg budget, 60% active time, CPU, and enabled stream throttling. For face recognition, a 512 MiB budget and a minimum similarity of 0.55 are the default; during playback, the worker runs with one thread. Each analysis allows at most 64 reference images from at most 64 actors; up to 8 references are stored per identity. With GPU operation, check the service account's access to the shared device. The database belongs on a local file system. The media files may be read-only.
- **Temporarily disable.** Turn face recognition off in the dashboard: **all** face windows are discarded; no old estimates remain. After re-enabling, windows must be checked again; references and settings are retained. Deselect the reference source **Jellyfin/Altbestand** (Jellyfin/legacy cache): its copies are no longer used but remain stored; all face windows are discarded. TMDB references: turn the setting off **and** remove `SMARTXRAY_TMDB_FACE_REFERENCES=1` from the service configuration and restart Jellyfin; at startup, completed windows with matches to TMDB additional persons are removed. The TMDB display stops new fetches and hides additional entries; its cache remains until cleanup or manual deletion.
- **Delete references.** Remove individual operator/TMDB references via **Löschen** (only visible while the reference is listed as usable). **Gesichtsergebnisse verwerfen** discards all face windows (including queued and running ones), but no references. For complete deletion of all references, stop Jellyfin, remove `<DataPath>/smart-xray/references/`, and empty the `face_references` table. As long as Jellyfin/legacy cache is active, these sources are imported again on next use. Remove the legacy cache `portraits/` and Jellyfin person images only after your own review. Jellyfin/legacy cache copies can be removed individually for an update (row and file with the service stopped); there is no dashboard button for this.
- **Delete TMDB data.** For the display cache, remove `tmdb/portraits/` and `tmdb_cache`. All TMDB references can be deleted via the dashboard button **Alle TMDB-Referenzen löschen** (Delete all TMDB references) or the admin route `POST /SmartXRay/References/Tmdb/Delete` (`{"deleted":n}`; usable without permission, removes all rows with `source='tmdb'` together with files and discards all face windows; operator/Jellyfin references remain). Alternatively, with the service stopped, remove the TMDB rows in `face_references` and the associated files under `references/`. After TMDB termination or revocation, all TMDB content, including caches and backups, must be deleted immediately; the plugin does not detect this automatically. The complete sequence is in the [TMDB guide](docs/TMDB.en.md#deletion-and-rollback).
- **Remove keys and permission.** Remove `SMARTXRAY_TMDB_KEY`/`SMARTXRAY_TMDB_TOKEN` from the service configuration, revoke the key with the provider, and remove `SMARTXRAY_TMDB_FACE_REFERENCES=1`; restart Jellyfin.
- **Remove the worker.** First turn face recognition off in the dashboard and stop Jellyfin. Then remove the setup target (default `/opt/smart-xray/face`) and remove `SMARTXRAY_FACE_HOME` from the service configuration. The plugin folder can then be removed as described above. Stored estimates, references, and data remain as long as the data folder is not removed; for complete deletion, remove the data directory after a backup. The model and Python licenses apply independently of this.
- **Installer backups.** The installer backs up old plugin folders before moving them; its backup directory, rollback steps, and options are in the [installer guide](deploy/README.en.md).
- **Upgrade/rollback.** The migration to `user_version=4` is additive; back up before upgrading. A rollback to 0.3.0.0 after the migration has not been tested as a supported path. The file and database states belong in a controlled backup; older backups may still contain deleted references or TMDB content.

The server and web tests took place on Windows with Jellyfin 12.4, test media, synthetic face images, and the local worker. The TMDB tests use a fake HTTP handler; a live run against TMDB with a real key, real written permission, and real titles is not part of the automated tests. The Ubuntu commands are written for the native package structure. A native Ubuntu/systemd run of the installer, a hardware-acceleration run, and face recognition with real movies and commercial content were not checked for accuracy. The software does not check rights to reference images or TMDB permission. Further test figures and limits are in the [Change report 0.4.0.0](docs/Änderungsbericht-0.4.0.0.en.md#tests-and-evidence).
