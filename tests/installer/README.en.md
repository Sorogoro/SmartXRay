**English** · [Deutsch](README.md) · [Back to README](../../README.md)

# Tests for `deploy/install.sh`

These tests cover the one-command installer for native Ubuntu/Debian servers (systemd), as far as this is possible without a real Ubuntu VM/root. They require **Node.js 20+** and **Git Bash** (Windows) or `bash` (Linux/macOS). For the real Jellyfin test, they additionally require the local Jellyfin 12.4 instance under `work/server/jellyfin/` and FFmpeg under `work/ffmpeg/`.

## Running

```bash
# Everything (syntax + helper mock + E2E sandbox + real Jellyfin API test)
node tests/installer/run-all.mjs

# Without a real Jellyfin instance
node tests/installer/run-all.mjs --no-real

# Individually
node tests/installer/helper-mock.test.mjs
node tests/installer/e2e-sandbox.mjs
node tests/installer/api-real-jellyfin.mjs
```

Optional environment variables:

| Variable | Meaning |
|---|---|
| `SXR_TEST_BASH` | Path to bash (default: Git Bash on Windows, otherwise `bash`). |
| `SXR_TEST_PYTHON` | Python 3.10–3.14 with `venv`/`ensurepip` (default: `work/face-final-sh/venv/Scripts/python.exe` on Windows, otherwise `python3`). |
| `SXR_JELLYFIN_BIN` | Jellyfin 12.4 binary (default: `work/server/jellyfin/jellyfin.exe`). |
| `SXR_FFMPEG_BIN` | FFmpeg (default: `work/ffmpeg/ffmpeg.exe`). |
| `SXR_SKIP_REAL_JELLYFIN=1` | Same as `--no-real`. |

The real Jellyfin test starts a temporary server in `os.tmpdir()`, sets up an admin, loads the plugin through the public Smart X-Ray repository, and shuts the server down again. It needs network access from the Jellyfin process to `raw.githubusercontent.com`. If the binary is missing, the test is skipped with `REAL_JELLYFIN_TEST_SKIPPED` and exit 0.

## Files

| File | Purpose |
|---|---|
| `helpers.mjs` | Path/Python/Bash detection, extraction of the embedded Python helper (`SXR_PY_HELPER` heredoc), mock startup, key-value parser. |
| `mock_jellyfin.mjs` | Configurable mock of the Jellyfin 12.4 endpoints used by `install.sh` (`/System/Info/Public`, `/Users/AuthenticateByName`, `/Sessions/Logout`, `/Repositories`, `/Packages`, `/Packages/Installed/{name}`, `/Plugins`, `/SmartXRay/Admin`). On install, it creates a plugin directory with a **fake** `face-worker/setup.sh` that creates a fake venv/models and returns the expected smoke response. |
| `stubs/systemctl` | Emulates `cat`, `is-active`, `show -p User`, `show -p Environment`, `daemon-reload`, and `restart`; as with systemd, `Environment` takes effect only after a `restart` (snapshot in `effective-env`). |
| `stubs/runuser` | Runs `runuser -u USER -- CMD` without an actual user switch and logs the call. |
| `stubs/flock` | Lock stub (sandbox tests run sequentially). |
| `stubs/docker` | Returns a Jellyfin container for `docker ps` if `SXR_TEST_STATE/docker-running` exists. |
| `helper-mock.test.mjs` | Tests the embedded API helper against the mock (login, repository merge including preservation of existing entries, re-enabling of disabled entries, trailing-slash URL, target version/ABI, dry run, install query, status before/after restart, faceReady, logout, error cases). 160 checks. |
| `e2e-sandbox.mjs` | Runs `deploy/install.sh` entirely in a sandbox (system paths via `SXR_INSTALLER_TEST_ROOT`, TTY fixture via `SXR_INSTALLER_TTY`, stubbed system commands, mock Jellyfin). Checks, among other things: repository merge, install request, execution of the installed `setup.sh`, drop-in content, two restarts on the first run, `faceReady`/worker smoke as the service user, backup of the old folder, password/token leaks, log permissions, idempotency on the second run (no POST, no restart, no new backup), dry run without write tests, TMDb yes/no without revealing the value, wrong password (exit 4), Docker abort (exit 3), `--skip-face`, drop-in conflict (exit 8, before any API call), `--no-restart` with missing repository URL (exit 8, without POST), invalid `--python` (exit 3), `--help`/`--version`, the rejection of `--password`/`--api-key`, and that the installer changes **no** settings via API (no POST to `/SmartXRay` or `/Plugins/...`). 473 checks. |
| `api-real-jellyfin.mjs` | Starts real Jellyfin 12.4, sets up the admin, and calls the **embedded helper** directly: `public-info`, login (wrong/correct), `ensure-repo` (including preservation of “Jellyfin Stable”, second call without change), restart, `catalog`, `install`, waiting for `plugins/Smart X-Ray_0.5.3.0` with `face-worker/setup.sh`, restart, `plugins` (Active 0.5.3.0), `admin` (faceReady=false without face environment), logout. 75 checks. The version expectation was updated for 0.5.3.0; the run without a real Jellyfin passed for 0.5.3.0 (8/8). A run against a real Jellyfin instance with a published 0.5.3.0 repository package is not documented. |
| `run-all.mjs` | Runs everything sequentially and summarizes. |

## What the sandbox tests specifically cover

- **Orchestration in Bash:** arguments, root/test detection, lock, temp handling, configuration/URL detection from `/etc/default/jellyfin` + `network.xml`, Python detection, TTY input (one open file, sequential lines), API calls via the embedded helper, error handling/exit codes, drop-in comparison/backup/`daemon-reload`, restart logic, verification, TMDb check, summary.
- **Idempotency:** The second run does not reinstall, does not rewrite a drop-in, does not restart, and does not create a backup; `setup.sh` may run again.
- **Security:** Password and session token appear neither in stdout/stderr nor in the log nor in any file in the sandbox; the TMDb key secret remains exclusively in its fixture XML and appears only as yes/no; `--password`/`--api-key` are rejected and not echoed.
- **Dry run:** No POSTs to `/Repositories` or `/Packages/Installed`, no restart, no backup, drop-in and TMDb XML unchanged, default log not written.
- **Abort cases:** wrong password (4), Docker (3), missing/invalid arguments (2).

The mock checks neither real ZIP contents nor MD5 values; the installation is checked as an HTTP request with `assemblyGuid`, `version`, `repositoryUrl`, and a URL-encoded name. Real Jellyfin handles the download, MD5 verification, and extraction (demonstrated in the real test).

## Test limitations (intentionally open)

This environment is Windows with Git Bash. **Not** run or not covered:

1. **Real Ubuntu/systemd run as root:** `systemctl cat/is-active/show/restart`, `daemon-reload`, `runuser`, the real drop-in effect, and a real service restart are stubbed. A run on Ubuntu 22.04 and 24.04 with the real `jellyfin-server` package is still pending.
2. **Real `face-worker/setup.sh` on Linux:** wheel installation, model downloads (SHA-256), and venv creation with the real script were not run here; the sandbox uses a fake `setup.sh`, and the real API test installs the real package but does not run `setup.sh` (the test host has no Linux venv). The real Jellyfin test only confirms that `face-worker/setup.sh` is present in the installed package.
3. **Permission check/worker smoke as `jellyfin`:** `runuser` is stubbed; the real permissions (root-created venv, 0755/0644, `runuser -u jellyfin`) and the real OpenCV import/model smoke on Linux are not tested.
4. **Conflict cases with real drop-ins/`/etc/default/jellyfin`:** The logic is implemented, but only the standard cases (empty drop-in directory, existing drop-in with the same name, TMDb XML) are tested.
5. **`--skip-plugin`, `--no-restart`, `--plugin-version` (downgrade/pin), reinstallation of an existing manual plugin version, conflict drop-in, aborted run (SIGINT), parallel runs** are not tested as separate scenarios (some are present in the code).
6. **ShellCheck/shfmt** were not installed in this environment; `bash -n` was checked for the installer and stubs.
7. **Docker:** Only the abort with instructions is tested; the Docker path (derived image) is not part of v1.
8. **Real `runuser`/`sudo` environment:** `sudo` fallback not tested.

For future releases, items 1–3 should be completed on an Ubuntu VM (22.04/24.04) and the results added to `deploy/README.en.md`/`INSTALL.en.md`.

## Notes for modifications

- The embedded Python helper is in `deploy/install.sh` between `cat >"$dest" <<'SXR_PY_HELPER'` and the line `SXR_PY_HELPER`. The marker must not be renamed, otherwise extraction in `helpers.mjs` fails.
- The test-only environment variables `SXR_INSTALLER_TEST_ROOT` and `SXR_INSTALLER_TTY` are intended exclusively for these tests. Without `SXR_INSTALLER_TEST_ROOT`, the installer requires root and uses the real system paths; `SXR_INSTALLER_TTY` is observed only in test mode.
- New API fields: The helper reads JSON fields tolerantly in both spellings (`field()`); the mock should reflect the real Jellyfin 12.4 shape (standard objects PascalCase, `PackageInfo`/`VersionInfo` lower-case, plugin `/SmartXRay/Admin` camelCase).
