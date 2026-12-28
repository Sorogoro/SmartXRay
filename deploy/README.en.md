**English** · [Deutsch](README.md) · [Back to README](../README.md)
> The Smart X-Ray interface is currently in German. UI labels are quoted in German with English glosses in parentheses.

# Smart X-Ray 0.4.1.0 – One-command installer (native Ubuntu/Debian, systemd)

**Status: release candidate 0.4.1.0, not yet published.** The installer script is unchanged from 0.4.0.0; the package name, manifest, and tag refer to the intended release state. A `v0.4.1.0` tag and a push have not taken place.

`deploy/install.sh` installs Smart X-Ray (target version 0.4.1.0) on a **native** Jellyfin server (Ubuntu/Debian, systemd) and sets up the optional local face recognition. The script is unchanged from 0.3.0.0 and works on a manifest basis:

1. Preflight: root, Debian/Ubuntu, systemd unit `jellyfin.service` present and active, required tools, Python 3.10–3.14 with venv/ensurepip (missing packages `python3`/`python3-venv` only after confirmation via apt), Jellyfin URL (from `network.xml`, otherwise `http://127.0.0.1:8096`; prompt if not reachable), startup wizard completed.
2. Admin login: **The username is read visibly and the password hidden (without echo) interactively via `/dev/tty`**. There are deliberately no `--password`/`--api-key`/`--token` options. The login uses `POST /Users/AuthenticateByName` with the `MediaBrowser` header; the session token is kept only in memory and ended at the end via `POST /Sessions/Logout`.
3. Plugin repository: `GET /Repositories`, adding/enabling the manifest URL `https://raw.githubusercontent.com/Sorogoro/SmartXRay/main/repository/manifest.json` (the **complete** existing list is retained), `POST /Repositories` only if changed. Then a restart if necessary so that Jellyfin 12.4 loads the new source; `GET /Packages`, selection of **Smart X-Ray** by GUID `1ab62c65-6afb-488d-b0ba-72bba8a91f90` and compatible `targetAbi`. After the release, the manifest lists **0.4.1.0 as the current version**; **0.4.0.0, 0.3.0.0 and 0.2.0.0 remain as older versions**. Without `--plugin-version`, the installer selects the newest compatible version from the manifest. While the candidate is not published, that is the previous version.
4. Installation via `POST /Packages/Installed/{name}?assemblyGuid=&version=&repositoryUrl=` (no ZIP download by the script, no MD5 check in the script — Jellyfin handles that). Afterwards, old plugin folders of the same GUID are moved out of `plugins/` **after a backup**, so that no duplicate version remains active.
5. Face recognition: runs **`face-worker/setup.sh` from the installed plugin folder** with target `/opt/smart-xray/face` (venv, hashed wheels, models with SHA-256, worker smoke test). **Nothing** from `face-worker/` is copied to `/opt`; `worker.py` remains in the plugin folder.
6. systemd: writes `/etc/systemd/system/jellyfin.service.d/smart-xray.conf` with `Environment="SMARTXRAY_FACE_HOME=/opt/smart-xray/face"` (existing file is backed up, conflicting later drop-ins are detected), `daemon-reload`, restart, wait for readiness.
7. Verification: `GET /Plugins` (Smart X-Ray **Active**, expected version), `GET /SmartXRay/Admin` (`stats.faceReady == true`), effectiveness of `SMARTXRAY_FACE_HOME` in the service, read/execute permissions, and a real worker smoke test **as the service user** (`runuser -u jellyfin -- …`).
8. Read-only TMDb check: reads only `<PluginConfigurationsPath>/Jellyfin.Plugin.Tmdb.xml` and at the end outputs only `TMDb-API-Schlüssel gefunden: ja|nein` (TMDb API key found: yes|no). The key value and file content are **never** output or logged; nothing in the TMDb configuration is changed. The TMDB display and the optional TMDB face reference source are implemented; the installer sets **no key**, does not check any `SMARTXRAY_TMDB_*` environment variables (including `SMARTXRAY_TMDB_FACE_REFERENCES`), and does not enable any reference source.

**Face recognition, reference sources, and TMDB display are not enabled automatically.** The installer changes no plugin settings, no library permissions, no plugin database, and no cache. Activation is done manually in the dashboard afterward (see “Next steps”). The database migration to `face_reference_fetches`, `face_windows.ref_sources`, `face_windows.diag`, and `user_version=5` is performed by the plugin at startup; back up before an upgrade.

## Downloading and running the installer

The tag `v0.4.1.0` is intended for this release candidate but is not yet published. The tag pins the installer script, not the package version: manifest and ZIP are loaded from `main`; without `--plugin-version`, the installer installs the newest compatible version. Since the script is unchanged, the previous tag `v0.4.0.0` provides the same script version until publication.

```bash
curl -fsSL -o /tmp/smartxray-install.sh \
  https://raw.githubusercontent.com/Sorogoro/SmartXRay/v0.4.1.0/deploy/install.sh
less /tmp/smartxray-install.sh
sudo bash /tmp/smartxray-install.sh --dry-run   # dry run (read-only)
sudo bash /tmp/smartxray-install.sh
```

Do not pipe the script directly into a shell. For a reproducible run, set `--plugin-version 0.4.1.0` and verify the ZIP checksum. Without root, the run fails with exit code 3. The installer is built as a **single, self-contained Bash file** (the Jellyfin API helper is embedded as a Python heredoc); no further files need to be loaded. `--help` shows all options.

## Prerequisites

- Ubuntu/Debian with systemd, Jellyfin Server **12.4.x** native (package, service `jellyfin.service`), completed startup wizard, admin user.
- Python 3.10–3.14 with `python3-venv`/`ensurepip`; installed via apt on demand after confirmation (`--apt ask` default, `--apt yes`, `--apt no`). Ubuntu 22.04 (3.10) and 24.04 (3.12) are suitable; older systems with Python <3.10 are rejected.
- Network: the Jellyfin process must be able to reach `raw.githubusercontent.com` (manifest + plugin ZIP); `setup.sh` downloads wheels from PyPI and the models from `media.githubusercontent.com` (a proxy from the calling environment is respected; with `sudo`, use `sudo -E` if necessary or set the proxy in the service environment). The installer itself only talks to the local Jellyfin. For the optional TMDB display, the Jellyfin process must additionally be able to reach `api.themoviedb.org` and `image.tmdb.org`; the installer does not check this and sets neither a TMDB key nor `SMARTXRAY_TMDB_FACE_REFERENCES`.
- Free space for venv/wheels/models (guideline at least ~1 GiB), approx. 512 MiB worker budget in operation (see `docs/Gesichter.en.md`).
- Sufficient permissions: root; the Jellyfin service user (default `jellyfin`) must be able to read/execute the face target.
- **No Docker**: Docker/containers are detected and rejected with instructions (exit code 3). Face recognition there needs a derived image with Python; a host venv is not usable in the container, and `SMARTXRAY_FACE_HOME` requires recreating the container.

## Options

| Option | Meaning |
|---|---|
| `--dry-run` | Read-only checks and plan output only; no apt, no setup.sh, no drop-in, no restart, no log writing (except `--log-file`). Admin login is required for the API checks. |
| `--jellyfin-url URL` | Base URL; default from `<config>/network.xml` (`InternalHttpPort`) or `http://127.0.0.1:8096`. `http://` only for loopback; otherwise `https://`. |
| `--service-name NAME` | systemd service name (default `jellyfin`). |
| `--service-user NAME` | Service user; default from `systemctl show -p User`, otherwise `jellyfin`. |
| `--data-dir DIR` | Jellyfin data folder; default `JELLYFIN_DATA_DIR` from `/etc/default/jellyfin`, otherwise `/var/lib/jellyfin`. Plugins: `<DIR>/plugins`. |
| `--config-dir DIR` | Jellyfin config folder; default `JELLYFIN_CONFIG_DIR` or `/etc/jellyfin`. |
| `--face-home DIR` | Target for venv/models (default `/opt/smart-xray/face`; absolute, no spaces/special characters, no symlink). |
| `--python PATH` | Python 3.10–3.14 (default `python3`). |
| `--plugin-version VERSION` | Pin the version explicitly; default: newest compatible from the repository (with the release 0.4.1.0; 0.4.0.0, 0.3.0.0, and 0.2.0.0 remain in the manifest as history). |
| `--apt ask\|yes\|no` | Install missing packages: ask (default), yes, no. |
| `--yes` | No prompts (apt if needed); the admin password is still requested via `/dev/tty`. |
| `--skip-face` | Install plugin only; no setup.sh, no drop-in, no faceReady/smoke check. |
| `--skip-plugin` | Do not touch the repository/plugin; only setup.sh/drop-in/restart with the existing plugin. |
| `--no-restart` | No restart; changes take effect only after a manual restart, and verification is skipped (warning). If the repository URL is missing, the run aborts before any POST with exit 8. |
| `--wait SECONDS` | Maximum wait time for Jellyfin readiness after a restart (default 300; 30–3600). Increase if necessary for large libraries/migrations. |
| `--log-file PATH` | Log file (default `/var/log/smart-xray-installer.log`, mode 0640; in a dry run only on explicit request). |
| `--no-color` | No colors. |
| `-h`, `--help`, `--version` | Help / version. |

`--password`, `--api-key`, and `--token` are **rejected** (exit code 2).

Exit codes: `0` ok · `2` usage · `3` preflight/unsupported · `4` authentication · `5` network/API · `6` plugin · `7` face recognition · `8` restart/verification.

## Security and privacy

- **No credentials in arguments, logs, or files.** Username and password come exclusively interactively from `/dev/tty`; the password is read without echo (the username is entered visibly for verification). Both are passed only to the respective Python helper process environment (not the command line), never logged, and never written to disk. The session token is kept only in memory (briefly as an environment variable of the helper process for API calls) and logged out at the end. `set -x` is not used; error messages contain no headers/bodies.
- **Separation of secrets:** The log contains only steps, versions, status values, and paths; never the password, token, or TMDb key value.
- **Transport:** HTTP only for loopback addresses; for remote Jellyfin URLs, HTTPS is mandatory (certificate verification active, no `--insecure` option).
- **Root:** Root check; drop-in 0644 (root), backup directory 0700, log file 0640, temporary working directory 0700, embedded helper 0600. **No** `chown -R` is performed on venv/models or system paths; only when needed, `chmod a+rx` on the face target and its direct parent folder.
- **TMDb:** Read-only check for a non-empty `<TmdbApiKey>` element in the Jellyfin TMDb plugin XML; `SMARTXRAY_TMDB_TOKEN`/`SMARTXRAY_TMDB_KEY` and `SMARTXRAY_TMDB_FACE_REFERENCES` are not checked and not set. No value output, no logging of the file, no change. Output exclusively `TMDb-API-Schlüssel gefunden: ja|nein`.
- **Data:** Plugin database/cache (`<DataPath>/smart-xray`, including `tmdb_cache`, TMDB portraits, `references/`, and `face_references`), the portrait cache, and the plugin XML are neither modified nor deleted. Old plugin folders are only moved (backup), never deleted. In v1 there is no automatic uninstall; rollback is described below.
- **Face recognition, reference sources, and TMDB display are not enabled**, no library permission is granted, and no settings of the plugin administration are changed (not even via API).
- **Conflict handling:** Another drop-in that sets `SMARTXRAY_FACE_HOME` and is loaded lexicographically after `smart-xray.conf` causes an abort (exit 8), so the value is not overwritten unnoticed. Earlier-loaded drop-ins and `/etc/default/jellyfin` are reported; the installer drop-in wins. An existing `smart-xray.conf` with different content is backed up before replacement.

## Idempotency

- Repository: `GET /Repositories`, `POST` only if the manifest URL is missing or disabled; existing entries remain unchanged.
- Plugin: if the target version is already `Active` or `Restart`, it is not installed again. A newer installed version is not downgraded without `--plugin-version`. A second run determines the version again from the catalog and ensures idempotency via version/status.
- Drop-in: content is compared; only on deviation is it written (after backup) and `daemon-reload` run.
- Restart: only if the plugin was installed/enabled, old folders were moved, or `SMARTXRAY_FACE_HOME` is not yet effective. A second run without changes does **not** restart Jellyfin.
- `setup.sh` is run again on every run (without `--skip-face`); it is idempotent on the project side (models are skipped by SHA-256, venv reused, wheels checked again). A broken existing venv/model is rejected by `setup.sh` (no automatic deletion).
- Lock (`/run/lock/smartxray-installer.lock` via `flock -n`) prevents parallel runs; `--dry-run` takes no lock and does not write.

## Backup, rollback

- Backup directory: `/var/backups/smart-xray-installer/<UTC timestamp>.XXXXXX/` with `plugins/<old folder>` and, if applicable, `systemd/smart-xray.conf` (previous file). The path is output at the end (only if a backup was created).
- Rollback (manual):
  1. Disable face recognition in the dashboard.
  2. `sudo rm /etc/systemd/system/jellyfin.service.d/smart-xray.conf` (only this file managed by the installer), `sudo systemctl daemon-reload`, `sudo systemctl restart jellyfin`.
  3. If needed, restore old plugin folders from the backup (previous version), or disable/remove the plugin in the dashboard.
  4. Remove `/opt/smart-xray/face` only if face recognition is to be removed permanently. The plugin database and corrections under `<DataPath>/smart-xray` are intentionally retained.
- No automatic removal of data, portraits, or plugin XML.

## Next steps after installation (manual)

1. Jellyfin dashboard → **Plugins → Smart X-Ray**: enable the library, **Lokale Gesichtserkennung aktivieren** (Enable local face recognition), save, **Statistik aktualisieren** (Refresh statistics) (with face recognition, **Eingerichtet** (Configured) must appear).
2. **Check reference sources.** In the **Lokale Gesichtserkennung** (Local face recognition) area, **Jellyfin-Porträts und Altbestand als Referenzen verwenden** (Use Jellyfin portraits and legacy cache as references) is on by default. The provenance is unverified; Jellyfin images and the legacy cache can also contain TMDB content. Anyone who cannot clarify the rights deselects the source and uses only their own uploads. In the tool area, **Gesichtsreferenzen** (Face references) shows each actor's sources, rights, expiration, and reasons for missing entries. Your own images can be uploaded there only with rights confirmation (JPEG/PNG/WebP, max. 8 MiB, at most 8 references per identity including Jellyfin/legacy cache copies). Deletion is possible for operator and TMDB references; Jellyfin/legacy cache copies are write-protected and are imported only once. If a source is disabled, startup removes completed windows with matches that depended on it or have no provenance; provenance is stored only as a source label per actor.
3. Initially leave **Bei fehlenden Trickplay-Bildern FFmpeg verwenden** (Use FFmpeg when Trickplay images are missing) off; for a test, use **Minute prüfen** (Check minute) or playback. After reference changes, all face windows are discarded; **Gesichtsergebnisse verwerfen** (Discard face results) empties the windows, not the references. Trickplay tiles with an interval above 12 s are not used for confirmation; without FFmpeg, such a window can end without a match. The administration summarises the face matching and names the finding (e.g. “Treffer bestätigt” [match confirmed], “zu wenige verwertbare Beobachtungen” [too few usable observations]) as well as usable reference images, so missing matches can be distinguished by reference quality, image material, and evidence.
4. Optionally embed the X-Ray button in the web player — a separate step, see `docs/Web.en.md`; the installer does not change Jellyfin Web.
5. TMDB display: off by default. The installer sets neither `SMARTXRAY_TMDB_TOKEN`/`SMARTXRAY_TMDB_KEY` nor a key in the Jellyfin TMDb plugin XML and does not enable the feature; its read-only check only reports whether the XML already contains a non-empty `TmdbApiKey`. Set the key source as described in the [TMDB guide](../docs/TMDB.en.md), restart Jellyfin when using environment variables, then in the dashboard enable **TMDB-Besetzung und -Porträts ergänzen (nur Anzeige)** (Add TMDB cast and portraits [display only]) and save. The operator is responsible for compliance with the TMDB API terms (including no ML/AI use and no standard permission for it, attribution, cache limit, commercial use). The dashboard and player show the TMDB attribution; permanently visible attribution is currently implemented only in the admin area. API clients that display TMDB data must include the logo and mandatory text themselves in a permanently visible place; this remains a risk for the player and third-party clients.
6. **TMDB face references only under an express written special agreement.** In addition to the display, TMDB can be used as a reference source if an express written special agreement with TMDB outside the standard API terms exists for biometric matching. The software does not verify it; the environment variable is only self-attestation. Then set `SMARTXRAY_TMDB_FACE_REFERENCES=1` in the service environment, restart Jellyfin, enable **TMDB-Porträts zusätzlich als Referenzen verwenden (Standard: aus)** (Also use TMDB portraits as references [default: off]) in the dashboard, and choose **TMDB-Referenzen laden** (Load TMDB references) in the **Gesichtsreferenzen** area (max. 16 candidates per call, max. 6 images per person, 150 days; 60 s total budget per call, 30 s per person). The response names `contacted`, `waiting`, and `retryAfterSeconds`; empty galleries wait 24 h, incomplete downloads 1 h, and are then topped up. Without all prerequisites, the source remains ineffective (409, no HTTP); the installer does not set the variable. On revocation or unclear provenance, all references including files and backups must be deleted, not only `source='tmdb'`. See the [face recognition guide](../docs/Gesichter.en.md) and the [TMDB guide](../docs/TMDB.en.md).

## Troubleshooting

- `sudo journalctl -u jellyfin -n 150 --no-pager`, `systemctl status jellyfin`.
- Check `systemctl cat jellyfin` and the effect of `SMARTXRAY_FACE_HOME` in the dashboard; do not print the full service environment with key values.
- Permissions: `sudo -u jellyfin test -x /opt/smart-xray/face/venv/bin/python` and `test -r /opt/smart-xray/face/models/face_detection_yunet_2023mar.onnx`.
- Repository/installation: Jellyfin 12.4 required; the **Jellyfin process** (not just the shell) must be able to reach GitHub; with a proxy, set `HTTPS_PROXY` for the service. Check the manifest URL for validity.
- If `faceReady` is `false` despite a successful run: check the drop-in/service environment, restart, run `face-worker/setup.sh` from the installed plugin folder again; check the log for the error type (worker content is deliberately not logged).

## Tests

See the [installer tests](../tests/installer/README.en.md). In short:

```bash
node tests/installer/run-all.mjs            # syntax, helper mock, E2E sandbox, real Jellyfin API test
node tests/installer/run-all.mjs --no-real  # without a local Jellyfin 12.4 instance
```

The installer script is unchanged for 0.4.1.0. The stated test figures come from the run for 0.4.0.0; no new installer test run is documented for release candidate 0.4.1.0. Status of the run **without a real Jellyfin**: **8/8 checks**, API helper mock with **160** checks, Bash sandbox with **473** checks, and **5× `bash -n`**. The tests cover Bash syntax, the embedded API helper against a mock, the complete Bash orchestration in a Git Bash sandbox with stubbed system commands (including idempotency, dry run, wrong password, Docker abort, `--skip-face`, drop-in conflict, `--no-restart` abort before repository change, invalid `--python`, TMDb no/yes without value output). **A real installer test against the repository is not documented for 0.4.1.0**; the version expectation in the real test has been switched to 0.4.1.0 and requires a published repository package. The test description and the last run are in the [installer tests](../tests/installer/README.en.md).

**Not tested:** a real Ubuntu/systemd run as root with a real Jellyfin package, real `setup.sh` (wheel/model download, venv under Linux), `runuser`/permission check on Linux, real `systemctl` drop-in and restart. These limits are listed in the [installer tests](../tests/installer/README.en.md) and should be completed for future releases on an Ubuntu VM (22.04/24.04). Docker is not part of v1.
