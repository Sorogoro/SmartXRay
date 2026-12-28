#!/usr/bin/env bash
# Smart X-Ray installer for a native Jellyfin server on Ubuntu/Debian (systemd).
#
# What it does
#   1. Preflight: root, Debian/Ubuntu, systemd unit "jellyfin" active, tools,
#      Python 3.10-3.14 with venv/pip (installs python3/python3-venv via apt only
#      after confirmation), Jellyfin URL detection/probe.
#   2. Admin login: username and password are read from /dev/tty (password
#      without echo) and used to obtain a Jellyfin session token. No credential
#      is accepted as a command line argument, written to a file or logged.
#   3. Plugin repository: adds the Smart X-Ray manifest URL to /Repositories
#      (preserving the complete existing list), then installs Smart X-Ray via
#      POST /Packages/Installed/{name} with assemblyGuid/version/repositoryUrl.
#   4. Face worker: runs face-worker/setup.sh from the *installed* plugin
#      directory with /opt/smart-xray/face as target.
#   5. systemd: writes /etc/systemd/system/jellyfin.service.d/smart-xray.conf
#      with Environment="SMARTXRAY_FACE_HOME=/opt/smart-xray/face" (existing
#      definitions are detected/backed up), daemon-reload, restart.
#   6. Verification: /Plugins (Smart X-Ray Active, expected version),
#      /SmartXRay/Admin (stats.faceReady == true) and a real worker smoke test
#      as the Jellyfin service user.
#
# It never enables face recognition (or changes any plugin setting), never
# touches plugin data/databases and never deletes data. Face recognition must
# be enabled manually in the Jellyfin dashboard after installation.
#
# Exit codes: 0 ok, 2 usage, 3 preflight/unsupported, 4 authentication,
#             5 network/API, 6 plugin, 7 face setup, 8 restart/verification.
#
# Test-only environment overrides (never needed in production):
#   SXR_INSTALLER_TEST_ROOT   sandbox prefix for /etc, /run, /var and /opt
#                             default; also allows running without root.
#   SXR_INSTALLER_TTY         alternative input file instead of /dev/tty.
#
set -euo pipefail
set -E

SCRIPT_VERSION="1.0.0"
PLUGIN_NAME="Smart X-Ray"
PLUGIN_GUID="1ab62c65-6afb-488d-b0ba-72bba8a91f90"
PLUGIN_GUID_COMPACT="1ab62c656afb488db0ba72bba8a91f90"
MANIFEST_URL="https://raw.githubusercontent.com/Sorogoro/SmartXRay/main/repository/manifest.json"
DEFAULT_SERVICE_NAME="jellyfin"
DEFAULT_FACE_HOME="/opt/smart-xray/face"
DROPIN_NAME="smart-xray.conf"
BACKUP_DIR_NAME="smart-xray-installer"
LOCK_FILE_NAME="smartxray-installer.lock"
LOG_FILE_NAME="smart-xray-installer.log"
MODEL_FILES=(
  "face_detection_yunet_2023mar.onnx"
  "face_recognition_sface_2021dec.onnx"
)

# ---------------------------------------------------------------------------
# Defaults and test-only overrides
# ---------------------------------------------------------------------------
SYSROOT="${SXR_INSTALLER_TEST_ROOT:-}"
if [[ -n "$SYSROOT" ]]; then
  if [[ "$SYSROOT" != /* ]]; then
    printf 'Fehler: SXR_INSTALLER_TEST_ROOT muss ein absoluter Pfad sein.\n' >&2
    exit 2
  fi
  SYSROOT="${SYSROOT%/}"
  TEST_MODE=1
else
  TEST_MODE=0
fi

TTY_DEV="/dev/tty"
if [[ "$TEST_MODE" -eq 1 && -n "${SXR_INSTALLER_TTY:-}" ]]; then
  TTY_DEV="$SXR_INSTALLER_TTY"
fi

OPT_JELLYFIN_URL=""
OPT_SERVICE_NAME=""
OPT_SERVICE_USER=""
OPT_DATA_DIR=""
OPT_CONFIG_DIR=""
OPT_FACE_HOME=""
OPT_PYTHON=""
OPT_PLUGIN_VERSION=""
OPT_LOG_FILE=""
OPT_APT="ask"
DRY_RUN=0
ASSUME_YES=0
SKIP_FACE=0
SKIP_PLUGIN=0
NO_RESTART=0
NO_COLOR=0
WAIT_SECONDS=300
NO_PYTHON=""
NO_COLOR_ENV="${NO_COLOR:-}"
USE_COLOR=0

# Resolved paths and state (globals, used by traps/summary)
LOG_FILE=""
TMP_WORKDIR=""
HELPER_PATH=""
PYTHON_BIN=""
PYTHON_VERSION=""
PYTHON_NEEDS_VENV_BIN=""
PYTHON_DETECTED_VERSION=""
JELLYFIN_URL=""
SERVER_VERSION=""
WIZARD_COMPLETED=""
SERVICE_NAME=""
UNIT=""
SERVICE_USER=""
DATA_DIR=""
CONFIG_DIR=""
PLUGINS_DIR=""
PLUGIN_CONFIGS_DIR=""
FACE_HOME=""
BACKUP_ROOT=""
BACKUP_DIR=""
DROPIN_DIR=""
DROPIN_FILE=""
LOCK_FILE=""
ADMIN_USER=""
ADMIN_PASSWORD=""
SESSION_TOKEN=""
API_OUT=""
API_RC=0
HELPER_TMP_DIR=""
TTY_OPENED=0

# Installer state
REPO_CHANGED=0
REPO_RESTARTED=0
TARGET_VERSION=""
TARGET_ABI=""
PACKAGE_NAME=""
REPOSITORY_EFFECTIVE=""
TARGET_PLUGIN_DIR=""
PLUGIN_DIR=""
PLUGIN_DIR_FOUND=""
INSTALLED=""
INSTALLED_VERSION=""
INSTALLED_STATUS=""
INSTALLED_NAME=""
NEED_INSTALL=0
INSTALLED_NOW=0
PLUGIN_ACTION="skip"
PLUGIN_VERIFIED=0
LAST_PLUGIN_VERSION=""
LAST_PLUGIN_STATUS=""
LAST_PLUGIN_ERROR=""
STALE_MOVED=0
BACKUP_USED=0
DROPIN_CHANGED=0
ENV_EFFECTIVE=0
PENDING_RESTART=0
RESTART_COUNT=0
FACE_DONE=0
TMDB_KEY_FOUND=0

# ---------------------------------------------------------------------------
# Logging
# ---------------------------------------------------------------------------
_colour() {
  local code="$1"
  shift
  if [[ "$USE_COLOR" -eq 1 ]]; then
    printf '\033[%sm%s\033[0m' "$code" "$*"
  else
    printf '%s' "$*"
  fi
}

_log_file_write() {
  local level="$1"
  local message="$2"
  if [[ -n "${LOG_FILE:-}" ]]; then
    {
      printf '%s [%s] %s\n' "$(date -u '+%Y-%m-%dT%H:%M:%SZ')" "$level" "$message" >>"$LOG_FILE"
    } 2>/dev/null || true
  fi
}

info() {
  _log_file_write "INFO" "$*"
  printf '%s %s\n' "$(_colour '36' '[i]')" "$*"
}

ok() {
  _log_file_write "OK" "$*"
  printf '%s %s\n' "$(_colour '32' '[ok]')" "$*"
}

warn() {
  _log_file_write "WARN" "$*"
  printf '%s %s\n' "$(_colour '33' '[!]')" "$*" >&2
}

err() {
  _log_file_write "ERROR" "$*"
  printf '%s %s\n' "$(_colour '31' '[Fehler]')" "$*" >&2
}

step() {
  _log_file_write "STEP" "$*"
  printf '\n%s %s\n' "$(_colour '1' '==>')" "$(_colour '1' "$*")"
}

die() {
  local message="$1"
  local code="${2:-1}"
  err "$message"
  exit "$code"
}

on_err() {
  local line="${1:-?}"
  local fn="${FUNCNAME[1]:-main}"
  _log_file_write "ERROR" "Unerwarteter Fehler in Zeile ${line} (${fn})."
  printf '%s Unerwarteter Fehler in Zeile %s (%s). Log: %s\n' \
    "$(_colour '31' '[Fehler]')" "$line" "$fn" "${LOG_FILE:-Konsole}" >&2
}

cleanup() {
  local rc=$?
  set +e
  trap - EXIT INT TERM ERR
  # Best effort: end our own Jellyfin session. Never touches credentials on disk.
  if [[ -n "${SESSION_TOKEN:-}" && -n "${PYTHON_BIN:-}" && -n "${HELPER_PATH:-}" && -f "${HELPER_PATH:-}" && -n "${JELLYFIN_URL:-}" ]]; then
    SXR_JELLYFIN_TOKEN="$SESSION_TOKEN" "$PYTHON_BIN" -I -B "$HELPER_PATH" logout --url "$JELLYFIN_URL" >/dev/null 2>&1 || true
  fi
  SESSION_TOKEN=""
  ADMIN_PASSWORD=""
  exec 7<&- 2>/dev/null || true
  if [[ -n "${TMP_WORKDIR:-}" && -d "${TMP_WORKDIR:-}" ]]; then
    rm -rf -- "$TMP_WORKDIR" 2>/dev/null || true
  fi
  exit "$rc"
}

# ---------------------------------------------------------------------------
# Embedded Jellyfin API helper (Python standard library only)
# ---------------------------------------------------------------------------
write_api_helper() {
  local dest="$1"
  cat >"$dest" <<'SXR_PY_HELPER'
#!/usr/bin/env python3
"""Smart X-Ray installer: Jellyfin API helper (Python standard library only).

Credentials are never required as arguments:
  SXR_JELLYFIN_TOKEN   session token, used for authenticated calls
  SXR_ADMIN_USER       admin user name, read only by the "login" action
  SXR_ADMIN_PASSWORD   admin password, read only by the "login" action
(--username is accepted for tests/manual use; install.sh passes the user name
through the environment so no credential appears in a process argument list.)

Output is a small set of KEY=VALUE lines on stdout. Errors yield ERROR=<code>
and exit status 1. No response body, header, token or password is logged.
"""
from __future__ import annotations

import argparse
import json
import os
import re
import socket
import sys
import urllib.error
import urllib.parse
import urllib.request

PLUGIN_NAME = "Smart X-Ray"
PLUGIN_GUID = "1ab62c65-6afb-488d-b0ba-72bba8a91f90"
GUID_COMPACT = "1ab62c656afb488db0ba72bba8a91f90"
CLIENT_VERSION = "1.0.0"
MAX_RESPONSE = 16 * 1024 * 1024
LOOPBACK = {"127.0.0.1", "localhost", "::1"}
STATUS_NAMES = {
    0: "Active",
    1: "Restart",
    -1: "Disabled",
    -2: "NotSupported",
    -3: "Malfunctioned",
    -4: "Superseded",
    -5: "Deleted",
}


class ApiError(Exception):
    def __init__(self, code: str, extras=None):
        super().__init__(code)
        self.code = code
        self.extras = extras or {}


def emit(pairs) -> None:
    for key, value in pairs.items():
        print(f"{key}={value}")


def field(obj, *names):
    """Read a JSON field tolerantly (Jellyfin mixes PascalCase/camelCase)."""
    if not isinstance(obj, dict):
        return None
    lowered = {str(key).lower(): value for key, value in obj.items()}
    for name in names:
        if name in obj:
            return obj[name]
        if name.lower() in lowered:
            return lowered[name.lower()]
    return None


def safe_token(token) -> str:
    if not isinstance(token, str) or not re.fullmatch(r"[A-Za-z0-9._~+/=-]{1,512}", token):
        raise ApiError("bad_token")
    return token


def safe_name(name) -> bool:
    if not isinstance(name, str) or not 1 <= len(name) <= 80 or ".." in name:
        return False
    return re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9 ._+-]{0,79}", name) is not None


def auth_header(token=None) -> str:
    parts = [
        'Client="Smart X-Ray Installer"',
        'Device="smartxray-installer"',
        'DeviceId="smartxray-installer"',
        f'Version="{CLIENT_VERSION}"',
    ]
    if token:
        parts.append(f'Token="{safe_token(token)}"')
    return "MediaBrowser " + ", ".join(parts)


def base_url(args) -> str:
    url = (args.url or "").strip().rstrip("/")
    parsed = urllib.parse.urlsplit(url)
    if parsed.scheme not in ("http", "https") or not parsed.hostname:
        raise ApiError("usage")
    if parsed.scheme == "http" and parsed.hostname not in LOOPBACK and not parsed.hostname.startswith("127."):
        raise ApiError("usage")
    return url


def timeout_for(args, default: float) -> float:
    if args.timeout is None:
        return float(default)
    if args.timeout <= 0 or args.timeout > 1800:
        raise ApiError("usage")
    return float(args.timeout)


def http_code(status: int) -> str:
    if status in (401, 403):
        return "auth"
    if status == 404:
        return "not_found"
    if 500 <= status <= 599:
        return "server"
    return f"http_{status}"


def http_request(url, method="GET", body=None, token=None, auth=True, timeout=30.0):
    headers = {
        "Accept": "application/json",
        "User-Agent": f"Smart-X-Ray-Installer/{CLIENT_VERSION}",
    }
    if auth:
        headers["Authorization"] = auth_header(token)
    data = None
    if body is not None:
        data = json.dumps(body).encode("utf-8")
        headers["Content-Type"] = "application/json"
    request = urllib.request.Request(url, data=data, headers=headers, method=method)
    host = urllib.parse.urlsplit(url).hostname or ""
    handlers = []
    if host in LOOPBACK or host.startswith("127."):
        # Always talk to loopback Jellyfin directly, ignoring proxy variables.
        handlers.append(urllib.request.ProxyHandler({}))
    opener = urllib.request.build_opener(*handlers)
    try:
        with opener.open(request, timeout=timeout) as response:
            status = response.status
            raw = response.read(MAX_RESPONSE + 1)
    except urllib.error.HTTPError as exc:
        raise ApiError(http_code(exc.code)) from None
    except (socket.timeout, TimeoutError):
        raise ApiError("timeout") from None
    except urllib.error.URLError as exc:
        if isinstance(exc.reason, (socket.timeout, TimeoutError)):
            raise ApiError("timeout") from None
        raise ApiError("network") from None
    except OSError:
        raise ApiError("network") from None
    if len(raw) > MAX_RESPONSE:
        raise ApiError("bad_response")
    return status, raw


def decode_json(raw):
    try:
        return json.loads(raw.decode("utf-8"))
    except (UnicodeDecodeError, json.JSONDecodeError):
        raise ApiError("bad_response") from None


def require_token() -> str:
    token = os.environ.get("SXR_JELLYFIN_TOKEN", "")
    if not token:
        raise ApiError("auth")
    return safe_token(token)


def version_tuple(value):
    parts = [int(part) for part in re.findall(r"\d+", str(value or ""))[:4]]
    while len(parts) < 4:
        parts.append(0)
    return tuple(parts)


def target_compatible(target_abi, server_version) -> bool:
    if not target_abi:
        return True
    try:
        return version_tuple(target_abi) <= version_tuple(server_version)
    except (TypeError, ValueError):
        return True


def repo_norm(url) -> str:
    return str(url or "").strip().rstrip("/").casefold()


def get_public(base: str, timeout: float):
    _status, raw = http_request(base + "/System/Info/Public", auth=False, timeout=timeout)
    data = decode_json(raw)
    version = field(data, "Version")
    if not isinstance(version, str) or not version:
        raise ApiError("bad_response")
    return data


def get_repos(base: str, token: str, timeout: float):
    _status, raw = http_request(base + "/Repositories", token=token, timeout=timeout)
    data = decode_json(raw)
    if data is None:
        return []
    if not isinstance(data, list):
        raise ApiError("bad_response")
    return [item for item in data if isinstance(item, dict)]


def find_repo(repos, manifest_url: str):
    wanted = repo_norm(manifest_url)
    for item in repos:
        if repo_norm(field(item, "Url")) == wanted:
            return item
    return None


def repo_enabled(item) -> bool:
    value = field(item, "Enabled")
    return True if value is None else bool(value)


def validate_manifest_url(args) -> str:
    url = (args.manifest_url or "").strip()
    if not url.startswith("https://"):
        raise ApiError("usage")
    return url


def select_package(args):
    """Resolve the Smart X-Ray package from the configured plugin repository."""
    base = base_url(args)
    token = require_token()
    manifest = validate_manifest_url(args)
    timeout = timeout_for(args, 90)
    public = get_public(base, timeout)
    server_version = str(field(public, "Version"))
    repos = get_repos(base, token, timeout)
    repo = find_repo(repos, manifest)
    if repo is None:
        return {"found": False, "reason": "no_repo", "server_version": server_version}
    effective = str(field(repo, "Url") or manifest)
    if not repo_enabled(repo):
        return {
            "found": False,
            "reason": "repo_disabled",
            "server_version": server_version,
            "repository_url": effective,
        }
    _status, raw = http_request(base + "/Packages", token=token, timeout=timeout)
    packages = decode_json(raw)
    if not isinstance(packages, list):
        raise ApiError("bad_response")
    package = None
    for item in packages:
        if not isinstance(item, dict):
            continue
        guid = re.sub(r"[^0-9a-f]", "", str(field(item, "guid", "id") or "").lower())
        name = field(item, "name")
        if guid == GUID_COMPACT or (isinstance(name, str) and name.casefold() == PLUGIN_NAME.casefold()):
            package = item
            break
    if package is None:
        return {
            "found": False,
            "reason": "no_package",
            "server_version": server_version,
            "repository_url": effective,
        }
    package_name = field(package, "name") or PLUGIN_NAME
    if not safe_name(package_name):
        raise ApiError("bad_manifest")
    versions = field(package, "versions")
    if not isinstance(versions, list):
        versions = []
    candidates = []
    for version in versions:
        if not isinstance(version, dict):
            continue
        repo_url = field(version, "repositoryUrl")
        if repo_url and repo_norm(repo_url) != repo_norm(effective):
            continue
        abi = field(version, "targetAbi")
        if abi and not target_compatible(abi, server_version):
            continue
        ver = field(version, "version")
        if not isinstance(ver, str) or not ver:
            continue
        if args.version and ver != args.version:
            continue
        candidates.append(version)
    if not candidates:
        return {
            "found": False,
            "reason": "pinned_missing" if args.version else "no_compatible",
            "server_version": server_version,
            "repository_url": effective,
        }
    chosen = max(candidates, key=lambda item: version_tuple(field(item, "version")))
    guid = field(package, "guid", "id") or PLUGIN_GUID
    return {
        "found": True,
        "reason": "ok",
        "server_version": server_version,
        "repository_url": effective,
        "package_name": str(package_name),
        "version": str(field(chosen, "version")),
        "target_abi": str(field(chosen, "targetAbi") or ""),
        "guid": str(guid),
    }


def action_public_info(args):
    base = base_url(args)
    data = get_public(base, timeout_for(args, 15))
    emit({
        "VERSION": str(field(data, "Version")),
        "WIZARD_COMPLETED": 1 if field(data, "StartupWizardCompleted") else 0,
    })


def action_login(args):
    password = os.environ.get("SXR_ADMIN_PASSWORD", "")
    username = args.username or os.environ.get("SXR_ADMIN_USER", "")
    if not password or not username:
        raise ApiError("usage")
    base = base_url(args)
    _status, raw = http_request(
        base + "/Users/AuthenticateByName",
        method="POST",
        body={"Username": username, "Pw": password},
        token=None,
        auth=True,
        timeout=timeout_for(args, 30),
    )
    data = decode_json(raw)
    token = field(data, "AccessToken")
    if not isinstance(token, str) or not token:
        raise ApiError("bad_response")
    safe_token(token)
    emit({"TOKEN": token})


def action_ensure_repo(args):
    base = base_url(args)
    token = require_token()
    manifest = validate_manifest_url(args)
    timeout = timeout_for(args, 30)
    repos = get_repos(base, token, timeout)
    existing = find_repo(repos, manifest)
    changed = False
    if existing is None:
        repos.append({"Name": PLUGIN_NAME, "Url": manifest, "Enabled": True})
        effective = manifest
        changed = True
    else:
        effective = str(field(existing, "Url") or manifest)
        if not repo_enabled(existing):
            key = "Enabled" if "Enabled" in existing else ("enabled" if "enabled" in existing else "Enabled")
            existing[key] = True
            changed = True
    if changed and not args.dry_run:
        status, _raw = http_request(
            base + "/Repositories",
            method="POST",
            body=repos,
            token=token,
            timeout=timeout,
        )
        if status not in (200, 201, 204):
            raise ApiError("bad_response")
    emit({
        "CHANGED": 1 if changed else 0,
        "REPO_URL": effective,
        "REPO_COUNT": len(repos),
    })


def action_catalog(args):
    selected = select_package(args)
    if not selected["found"]:
        out = {
            "FOUND": 0,
            "REASON": selected["reason"],
            "SERVER_VERSION": selected["server_version"],
        }
        if selected.get("repository_url"):
            out["REPOSITORY_URL"] = selected["repository_url"]
        emit(out)
        return
    emit({
        "FOUND": 1,
        "REASON": "ok",
        "SERVER_VERSION": selected["server_version"],
        "VERSION": selected["version"],
        "TARGET_ABI": selected["target_abi"],
        "PACKAGE_NAME": selected["package_name"],
        "GUID": selected["guid"],
        "REPOSITORY_URL": selected["repository_url"],
    })


def action_install(args):
    selected = select_package(args)
    if not selected["found"]:
        extras = {"REASON": selected["reason"]}
        if selected.get("repository_url"):
            extras["REPOSITORY_URL"] = selected["repository_url"]
        raise ApiError("not_found", extras)
    if args.dry_run:
        emit({
            "WOULD_INSTALL": 1,
            "VERSION": selected["version"],
            "PACKAGE_NAME": selected["package_name"],
            "REPOSITORY_URL": selected["repository_url"],
        })
        return
    base = base_url(args)
    token = require_token()
    query = urllib.parse.urlencode({
        "assemblyGuid": selected["guid"],
        "version": selected["version"],
        "repositoryUrl": selected["repository_url"],
    })
    path = "/Packages/Installed/" + urllib.parse.quote(selected["package_name"], safe="")
    timeout = timeout_for(args, 900)
    status, _raw = http_request(
        base + path + "?" + query,
        method="POST",
        token=token,
        timeout=timeout,
    )
    if status not in (200, 204):
        raise ApiError("bad_response")
    emit({
        "INSTALLED": 1,
        "VERSION": selected["version"],
        "PACKAGE_NAME": selected["package_name"],
        "REPOSITORY_URL": selected["repository_url"],
    })


def status_text(value) -> str:
    if isinstance(value, bool):
        return str(value)
    if isinstance(value, int) and value in STATUS_NAMES:
        return STATUS_NAMES[value]
    if isinstance(value, str) and value.lstrip("-").isdigit() and int(value) in STATUS_NAMES:
        return STATUS_NAMES[int(value)]
    return str(value or "")


def action_plugins(args):
    base = base_url(args)
    token = require_token()
    _status, raw = http_request(base + "/Plugins", token=token, timeout=timeout_for(args, 30))
    data = decode_json(raw)
    if not isinstance(data, list):
        raise ApiError("bad_response")
    entries = []
    for item in data:
        if not isinstance(item, dict):
            continue
        guid = re.sub(r"[^0-9a-f]", "", str(field(item, "Id", "id") or "").lower())
        name = field(item, "Name", "name")
        if guid == GUID_COMPACT or (isinstance(name, str) and name.casefold() == PLUGIN_NAME.casefold()):
            entries.append({
                "name": str(name or PLUGIN_NAME),
                "version": str(field(item, "Version", "version") or ""),
                "status": status_text(field(item, "Status", "status")),
            })
    if not entries:
        emit({"INSTALLED": 0, "COUNT": 0})
        return
    best = max(entries, key=lambda entry: (entry["status"] == "Active", version_tuple(entry["version"])))
    emit({
        "INSTALLED": 1,
        "COUNT": len(entries),
        "VERSION": best["version"],
        "STATUS": best["status"],
        "PACKAGE_NAME": best["name"],
    })


def action_admin(args):
    base = base_url(args)
    token = require_token()
    _status, raw = http_request(base + "/SmartXRay/Admin", token=token, timeout=timeout_for(args, 30))
    data = decode_json(raw)
    stats = field(data, "stats")
    ready = field(stats, "faceReady") if isinstance(stats, dict) else None
    if ready is None:
        ready = field(data, "faceReady")
    emit({"FACE_READY": 1 if ready else 0})


def action_logout(args):
    base = base_url(args)
    token = require_token()
    status, _raw = http_request(
        base + "/Sessions/Logout",
        method="POST",
        token=token,
        timeout=timeout_for(args, 15),
    )
    if status not in (200, 204):
        raise ApiError("bad_response")
    emit({"LOGGED_OUT": 1})


ACTIONS = {
    "public-info": action_public_info,
    "login": action_login,
    "ensure-repo": action_ensure_repo,
    "catalog": action_catalog,
    "install": action_install,
    "plugins": action_plugins,
    "admin": action_admin,
    "logout": action_logout,
}


def build_parser():
    parser = argparse.ArgumentParser(prog="jellyfin_api.py")
    parser.add_argument("action", choices=sorted(ACTIONS))
    parser.add_argument("--url", default="")
    parser.add_argument("--manifest-url", default="")
    parser.add_argument("--username", default="")
    parser.add_argument("--version", default="")
    parser.add_argument("--timeout", type=float, default=None)
    parser.add_argument("--dry-run", action="store_true")
    return parser


def main(argv=None) -> int:
    args = build_parser().parse_args(argv)
    try:
        # Emit LF on every platform (Windows text mode would emit CRLF, which
        # complicates the shell-side KEY=VALUE parsing).
        sys.stdout.reconfigure(newline="\n")
    except (AttributeError, ValueError):
        pass
    try:
        ACTIONS[args.action](args)
        return 0
    except ApiError as exc:
        for key, value in exc.extras.items():
            print(f"{key}={value}")
        print(f"ERROR={exc.code}")
        return 1
    except KeyboardInterrupt:
        print("ERROR=interrupted")
        return 130
    except Exception:
        # Deliberately no traceback: it could contain request data or paths.
        print("ERROR=internal")
        return 1


if __name__ == "__main__":
    sys.exit(main())
SXR_PY_HELPER
  chmod 0600 -- "$dest"
}

# ---------------------------------------------------------------------------
# Usage / argument parsing
# ---------------------------------------------------------------------------
usage() {
  cat <<'EOF'
Smart X-Ray Installer (native Ubuntu/Debian, systemd)

Verwendung:
  sudo bash deploy/install.sh [OPTIONEN]

Der Installer ergänzt das Jellyfin-Plugin-Repository (REST-API), installiert
Smart X-Ray, richtet die lokale Gesichtserkennung unter /opt/smart-xray/face
ein, schreibt ein systemd-Drop-in mit SMARTXRAY_FACE_HOME, startet Jellyfin neu
und verifiziert Plugin, faceReady und den Worker. Die Gesichtserkennung selbst
wird NICHT automatisch aktiviert (das erfolgt danach im Dashboard).

Admin-Benutzername und Passwort werden interaktiv über /dev/tty abgefragt
(Passwort ohne Echo). Zugangsdaten werden nicht als Argument akzeptiert, nicht
in Dateien geschrieben und nicht protokolliert.

Optionen:
  --jellyfin-url URL       Jellyfin-Basis-URL (Standard: aus network.xml bzw.
                           http://127.0.0.1:8096). HTTP nur für Loopback.
  --service-name NAME      systemd-Dienstname (Standard: jellyfin)
  --service-user NAME      Dienstbenutzer (Standard: aus systemd-Unit, sonst jellyfin)
  --data-dir DIR           Jellyfin-Datenordner (Standard: JELLYFIN_DATA_DIR bzw.
                           /var/lib/jellyfin); Plugins liegen unter <DIR>/plugins
  --config-dir DIR         Jellyfin-Konfigurationsordner (Standard: JELLYFIN_CONFIG_DIR
                           bzw. /etc/jellyfin)
  --face-home DIR          Ziel für venv/Modelle (Standard: /opt/smart-xray/face)
  --python PATH            Python 3.10-3.14 (Standard: python3 aus PATH)
  --plugin-version VERSION Version fest vorgeben (Standard: neueste kompatible
                           Version aus dem Plugin-Repository)
  --apt ask|yes|no         Fehlende Pakete (python3, python3-venv) per apt-get
                           installieren: fragen (Standard), ja, nein
  --dry-run                Trockenlauf: nur lesende Prüfungen, keine Änderungen,
                           kein setup.sh, kein Drop-in, kein Neustart
  --yes                    Keine Rückfragen (apt wird bei Bedarf installiert);
                           Admin-Passwort wird weiterhin über /dev/tty abgefragt
  --skip-face              Gesichtserkennung nicht einrichten (kein setup.sh,
                           kein Drop-in, keine faceReady-Prüfung)
  --skip-plugin            Plugin-Repository/Installation nicht anfassen
                           (nur setup.sh/Drop-in/Neustart; Plugin muss vorhanden sein)
  --no-restart             Jellyfin nicht neu starten (Änderungen werden erst nach
                           manuellem Neustart wirksam; Verifikation entfällt dann)
  --wait SECONDS           Maximale Wartezeit auf Jellyfin-Bereitschaft nach einem
                           Neustart (Standard: 300; 30-3600)
  --log-file PATH          Logdatei (Standard: /var/log/smart-xray-installer.log;
                           im Trockenlauf standardmäßig nur Konsole)
  --no-color               Keine Farben
  --help, -h               Diese Hilfe
  --version                Version des Installers

Ausdrücklich NICHT unterstützt: --password, --api-key, --token (Zugangsdaten
nur interaktiv über /dev/tty). Docker wird erkannt und mit Anleitung abgelehnt;
dieser Installer ist für native systemd-Installationen gedacht.

Exit-Codes: 0 ok, 2 Verwendung, 3 Vorprüfung/nicht unterstützt,
            4 Authentifizierung, 5 Netzwerk/API, 6 Plugin,
            7 Gesichtserkennung, 8 Neustart/Verifikation.
EOF
}

parse_args() {
  while [[ $# -gt 0 ]]; do
    case "$1" in
      -h|--help) usage; exit 0 ;;
      --version) printf 'smartxray-install %s\n' "$SCRIPT_VERSION"; exit 0 ;;
      --jellyfin-url) [[ $# -ge 2 ]] || { printf 'Fehler: --jellyfin-url benötigt einen Wert.\n' >&2; exit 2; }; OPT_JELLYFIN_URL="$2"; shift 2 ;;
      --jellyfin-url=*) OPT_JELLYFIN_URL="${1#*=}"; shift ;;
      --service-name) [[ $# -ge 2 ]] || { printf 'Fehler: --service-name benötigt einen Wert.\n' >&2; exit 2; }; OPT_SERVICE_NAME="$2"; shift 2 ;;
      --service-name=*) OPT_SERVICE_NAME="${1#*=}"; shift ;;
      --service-user) [[ $# -ge 2 ]] || { printf 'Fehler: --service-user benötigt einen Wert.\n' >&2; exit 2; }; OPT_SERVICE_USER="$2"; shift 2 ;;
      --service-user=*) OPT_SERVICE_USER="${1#*=}"; shift ;;
      --data-dir) [[ $# -ge 2 ]] || { printf 'Fehler: --data-dir benötigt einen Wert.\n' >&2; exit 2; }; OPT_DATA_DIR="$2"; shift 2 ;;
      --data-dir=*) OPT_DATA_DIR="${1#*=}"; shift ;;
      --config-dir) [[ $# -ge 2 ]] || { printf 'Fehler: --config-dir benötigt einen Wert.\n' >&2; exit 2; }; OPT_CONFIG_DIR="$2"; shift 2 ;;
      --config-dir=*) OPT_CONFIG_DIR="${1#*=}"; shift ;;
      --face-home) [[ $# -ge 2 ]] || { printf 'Fehler: --face-home benötigt einen Wert.\n' >&2; exit 2; }; OPT_FACE_HOME="$2"; shift 2 ;;
      --face-home=*) OPT_FACE_HOME="${1#*=}"; shift ;;
      --python) [[ $# -ge 2 ]] || { printf 'Fehler: --python benötigt einen Wert.\n' >&2; exit 2; }; OPT_PYTHON="$2"; shift 2 ;;
      --python=*) OPT_PYTHON="${1#*=}"; shift ;;
      --plugin-version) [[ $# -ge 2 ]] || { printf 'Fehler: --plugin-version benötigt einen Wert.\n' >&2; exit 2; }; OPT_PLUGIN_VERSION="$2"; shift 2 ;;
      --plugin-version=*) OPT_PLUGIN_VERSION="${1#*=}"; shift ;;
      --apt) [[ $# -ge 2 ]] || { printf 'Fehler: --apt benötigt ask|yes|no.\n' >&2; exit 2; }; OPT_APT="$2"; shift 2 ;;
      --apt=*) OPT_APT="${1#*=}"; shift ;;
      --log-file) [[ $# -ge 2 ]] || { printf 'Fehler: --log-file benötigt einen Wert.\n' >&2; exit 2; }; OPT_LOG_FILE="$2"; shift 2 ;;
      --log-file=*) OPT_LOG_FILE="${1#*=}"; shift ;;
      --wait) [[ $# -ge 2 ]] || { printf 'Fehler: --wait benötigt einen Wert (Sekunden).\n' >&2; exit 2; }; WAIT_SECONDS="$2"; shift 2 ;;
      --wait=*) WAIT_SECONDS="${1#*=}"; shift ;;
      --dry-run) DRY_RUN=1; shift ;;
      --yes|-y) ASSUME_YES=1; shift ;;
      --skip-face) SKIP_FACE=1; shift ;;
      --skip-plugin) SKIP_PLUGIN=1; shift ;;
      --no-restart) NO_RESTART=1; shift ;;
      --no-color) NO_COLOR=1; shift ;;
      --password|--password=*|--api-key|--api-key=*|--token|--token=*)
        printf 'Fehler: Zugangsdaten dürfen nicht als Argument übergeben werden. Bitte interaktiv über /dev/tty (Passwort-Prompt) anmelden.\n' >&2
        exit 2 ;;
      --) shift; break ;;
      -*) printf 'Fehler: Unbekannte Option: %s\n' "$1" >&2; exit 2 ;;
      *) printf 'Fehler: Unerwartetes Argument: %s\n' "$1" >&2; exit 2 ;;
    esac
  done
  [[ $# -eq 0 ]] || { printf 'Fehler: Unerwartete Argumente: %s\n' "$*" >&2; exit 2; }
  case "$OPT_APT" in ask|yes|no) ;; *) printf 'Fehler: --apt muss ask, yes oder no sein.\n' >&2; exit 2 ;; esac
  if [[ -n "$OPT_PLUGIN_VERSION" && ! "$OPT_PLUGIN_VERSION" =~ ^[0-9]+(\.[0-9]+){1,3}$ ]]; then
    printf 'Fehler: --plugin-version muss wie 0.2.0.0 aussehen.\n' >&2
    exit 2
  fi
  if [[ ! "$WAIT_SECONDS" =~ ^[0-9]+$ ]] || [[ "$WAIT_SECONDS" -lt 30 || "$WAIT_SECONDS" -gt 3600 ]]; then
    printf 'Fehler: --wait muss eine Zahl zwischen 30 und 3600 sein.\n' >&2
    exit 2
  fi
  local opt
  for opt in OPT_DATA_DIR OPT_CONFIG_DIR OPT_FACE_HOME OPT_LOG_FILE OPT_JELLYFIN_URL; do
    local value="${!opt}"
    if [[ -n "$value" && "$value" != /* ]]; then
      printf 'Fehler: %s muss ein absoluter Pfad sein: %s\n' "$opt" "$value" >&2
      exit 2
    fi
  done
  if [[ -n "$OPT_SERVICE_USER" && ! "$OPT_SERVICE_USER" =~ ^[A-Za-z0-9_.-]+$ ]]; then
    printf 'Fehler: Ungültiger Dienstbenutzer: %s\n' "$OPT_SERVICE_USER" >&2
    exit 2
  fi
}

# ---------------------------------------------------------------------------
# Small helpers
# ---------------------------------------------------------------------------
trim() {
  local s="${1:-}"
  s="${s#"${s%%[![:space:]]*}"}"
  s="${s%"${s##*[![:space:]]}"}"
  printf '%s' "$s"
}

version_gt() {
  # 0 when $1 > $2 (numeric, four components, missing parts are 0)
  local a b i x y
  IFS=. read -r -a a <<<"$1"
  IFS=. read -r -a b <<<"$2"
  for i in 0 1 2 3; do
    x="${a[$i]:-0}"
    y="${b[$i]:-0}"
    [[ "$x" =~ ^[0-9]+$ ]] || x=0
    [[ "$y" =~ ^[0-9]+$ ]] || y=0
    if [[ $((10#$x)) -gt $((10#$y)) ]]; then return 0; fi
    if [[ $((10#$x)) -lt $((10#$y)) ]]; then return 1; fi
  done
  return 1
}

tty_available() {
  [[ -r "$TTY_DEV" ]]
}

open_tty() {
  if [[ "${TTY_OPENED:-0}" -eq 1 ]]; then return 0; fi
  if ! tty_available; then
    die "Kein Terminal ($TTY_DEV) für die Admin-Anmeldung verfügbar. Bitte den Installer interaktiv in einer Shell ausführen (z. B. 'sudo bash deploy/install.sh')." 4
  fi
  exec 7<"$TTY_DEV"
  TTY_OPENED=1
}

prompt_line() {
  local __var="$1"
  local __prompt="$2"
  local __value=""
  open_tty
  printf '%s' "$__prompt" >&2
  if ! IFS= read -r __value <&7; then
    printf '\n' >&2
    die "Eingabe von $TTY_DEV fehlgeschlagen. Das Skript benötigt ein Terminal für die Admin-Anmeldung; bitte interaktiv in einer Shell ausführen." 4
  fi
  printf -v "$__var" '%s' "$__value"
}

prompt_secret() {
  local __var="$1"
  local __prompt="$2"
  local __value=""
  open_tty
  printf '%s' "$__prompt" >&2
  if ! IFS= read -r -s __value <&7; then
    printf '\n' >&2
    die "Eingabe von $TTY_DEV fehlgeschlagen. Das Skript benötigt ein Terminal für die Admin-Anmeldung; bitte interaktiv in einer Shell ausführen." 4
  fi
  printf '\n' >&2
  printf -v "$__var" '%s' "$__value"
}

confirm() {
  local prompt="$1"
  local answer=""
  if [[ "$ASSUME_YES" -eq 1 ]]; then return 0; fi
  if ! tty_available; then return 1; fi
  open_tty
  printf '%s [J/n] ' "$prompt" >&2
  if ! IFS= read -r answer <&7; then return 1; fi
  case "${answer:-j}" in
    j|J|y|Y|ja|Ja|JA|yes|Yes) return 0 ;;
    *) return 1 ;;
  esac
}

# ---------------------------------------------------------------------------
# Jellyfin API calls through the embedded helper
# ---------------------------------------------------------------------------
api_error_message() {
  case "${1:-unknown}" in
    auth) printf '%s' "Jellyfin-Anmeldung/Autorisierung fehlgeschlagen (401/403). Benutzername/Passwort bzw. Admin-Rechte prüfen." ;;
    network) printf '%s' "Jellyfin ist nicht erreichbar (URL/Port/Netzwerk prüfen)." ;;
    timeout) printf '%s' "Zeitüberschreitung bei der Jellyfin-Anfrage." ;;
    not_found) printf '%s' "Jellyfin meldet 'nicht gefunden' (404)." ;;
    server) printf '%s' "Jellyfin meldet einen Serverfehler (5xx). Details im Jellyfin-Log." ;;
    bad_response) printf '%s' "Jellyfin lieferte eine unerwartete Antwort." ;;
    bad_manifest) printf '%s' "Das Plugin-Manifest enthält einen ungültigen Paketnamen." ;;
    bad_token) printf '%s' "Ungültiges Sitzungstoken." ;;
    usage) printf '%s' "Ungültige Parameter für den API-Aufruf." ;;
    *) printf '%s' "API-Fehler (${1:-unbekannt})." ;;
  esac
}

api_get() {
  # api_get KEY [OUTPUT]; prints the value of KEY=VALUE line(s), fails if absent
  local key="$1"
  local out="${2:-$API_OUT}"
  local line value
  while IFS= read -r line; do
    if [[ "$line" == "$key="* ]]; then
      value="${line#"$key="}"
      value="${value%$'\r'}"
      printf '%s' "$value"
      return 0
    fi
  done <<<"$out"
  return 1
}

api_call() {
  # api_call ACTION [ARGS...]
  # Sets API_OUT and API_RC. Secrets only travel in the child's environment.
  # The invocation is wrapped in an "if" so expected API failures never trigger
  # the ERR trap (which is active independently of errexit).
  local action="$1"
  shift
  API_OUT=""
  API_RC=0
  if [[ "$action" == "login" ]]; then
    if API_OUT=$(SXR_ADMIN_USER="${ADMIN_USER:-}" SXR_ADMIN_PASSWORD="${ADMIN_PASSWORD:-}" "$PYTHON_BIN" -I -B "$HELPER_PATH" "$action" --url "$JELLYFIN_URL" "$@" 2>/dev/null); then
      API_RC=0
    else
      API_RC=$?
    fi
  else
    if API_OUT=$(SXR_JELLYFIN_TOKEN="${SESSION_TOKEN:-}" "$PYTHON_BIN" -I -B "$HELPER_PATH" "$action" --url "$JELLYFIN_URL" "$@" 2>/dev/null); then
      API_RC=0
    else
      API_RC=$?
    fi
  fi
  return 0
}

api_fail() {
  local message="$1"
  local code="${2:-5}"
  local error=""
  error=$(api_get ERROR || true)
  local reason=""
  reason=$(api_get REASON || true)
  if [[ -n "$reason" ]]; then
    die "${message}: $(api_error_message "$error") [Grund: ${reason}]" "$code"
  fi
  die "${message}: $(api_error_message "$error")" "$code"
}

# ---------------------------------------------------------------------------
# Root, lock, work directory, helper
# ---------------------------------------------------------------------------
require_root() {
  local uid="${EUID:-}"
  if [[ -z "$uid" ]]; then uid=$(id -u); fi
  if [[ "$TEST_MODE" -eq 0 && "$uid" -ne 0 ]]; then
    die "Dieser Installer muss als root laufen (z. B. 'sudo bash deploy/install.sh')." 3
  fi
  if [[ "$TEST_MODE" -eq 1 ]]; then
    info "Testmodus: SXR_INSTALLER_TEST_ROOT=$SYSROOT (Root-Prüfung übersprungen, Systempfade umgelenkt)."
  fi
}

acquire_lock() {
  if [[ "$DRY_RUN" -eq 1 ]]; then return 0; fi
  local lock_dir
  lock_dir=$(dirname -- "$LOCK_FILE")
  mkdir -p -- "$lock_dir" || die "Lock-Verzeichnis kann nicht angelegt werden: $lock_dir" 3
  exec 9>"$LOCK_FILE" || die "Lock-Datei kann nicht geöffnet werden: $LOCK_FILE" 3
  if ! flock -n 9; then
    die "Ein anderer Smart-X-Ray-Installer-Lauf ist bereits aktiv (Lock: $LOCK_FILE). Bitte warten und erneut versuchen." 3
  fi
}

setup_workdir() {
  local base_tmp="${TMPDIR:-/tmp}"
  TMP_WORKDIR=$(mktemp -d "${base_tmp}/smartxray-installer.XXXXXX") || die "Temporäres Arbeitsverzeichnis kann nicht angelegt werden." 3
  chmod 0700 -- "$TMP_WORKDIR" || true
  HELPER_PATH="$TMP_WORKDIR/jellyfin_api.py"
  write_api_helper "$HELPER_PATH" || die "API-Helfer kann nicht geschrieben werden." 3
}

setup_paths() {
  SYSTEMD_DIR="${SYSROOT}/etc/systemd/system"
  OS_RELEASE_FILE="${SYSROOT}/etc/os-release"
  DEFAULT_ENV_FILE="${SYSROOT}/etc/default/jellyfin"
  DEFAULT_CONFIG_DIR="${SYSROOT}/etc/jellyfin"
  DEFAULT_DATA_DIR="${SYSROOT}/var/lib/jellyfin"
  DEFAULT_FACE_TARGET="${SYSROOT}${DEFAULT_FACE_HOME}"
  LOCK_FILE="${SYSROOT}/run/lock/${LOCK_FILE_NAME}"
  BACKUP_ROOT="${SYSROOT}/var/backups/${BACKUP_DIR_NAME}"
  DEFAULT_LOG_FILE="${SYSROOT}/var/log/${LOG_FILE_NAME}"
}

init_logging() {
  if [[ -n "$OPT_LOG_FILE" ]]; then
    LOG_FILE="$OPT_LOG_FILE"
  elif [[ "$DRY_RUN" -eq 0 ]]; then
    LOG_FILE="$DEFAULT_LOG_FILE"
  else
    LOG_FILE=""
  fi
  if [[ -n "$LOG_FILE" ]]; then
    local log_dir
    log_dir=$(dirname -- "$LOG_FILE")
    mkdir -p -- "$log_dir" 2>/dev/null || die "Log-Verzeichnis kann nicht angelegt werden: $log_dir" 3
    if [[ ! -e "$LOG_FILE" ]]; then
      ( umask 027; : >"$LOG_FILE" ) 2>/dev/null || die "Logdatei kann nicht angelegt werden: $LOG_FILE" 3
    fi
    [[ -f "$LOG_FILE" && ! -L "$LOG_FILE" ]] || die "Logdatei ist keine reguläre Datei: $LOG_FILE" 3
    [[ -w "$LOG_FILE" ]] || die "Logdatei ist nicht beschreibbar: $LOG_FILE" 3
    chmod 0640 -- "$LOG_FILE" 2>/dev/null || true
  fi
  if [[ "$NO_COLOR" -eq 1 || -n "$NO_COLOR_ENV" || ! -t 1 || "${TERM:-dumb}" == "dumb" ]]; then
    USE_COLOR=0
  else
    USE_COLOR=1
  fi
}

# ---------------------------------------------------------------------------
# Preflight: OS, systemd, tools
# ---------------------------------------------------------------------------
print_docker_hint() {
  cat >&2 <<'EOF'
Docker/Container erkannt. Dieser Installer unterstützt ausschließlich native
Jellyfin-Installationen mit systemd.

Für Docker:
  * Das Plugin kann über dieselbe Jellyfin-REST-API installiert werden.
  * Die lokale Gesichtserkennung braucht ein abgeleitetes Image mit Python
    3.10-3.14, python3-venv und dem Face-Ziel; ein auf dem Host erzeugtes venv
    ist im Container nicht nutzbar (Interpreter/stdlib fehlen im offiziellen Image).
  * SMARTXRAY_FACE_HOME muss als Image-/Compose-Environment gesetzt und der
    Container neu erstellt werden (docker restart genügt nicht).
  * Die Details stehen in docs/Gesichter.md und deploy/README.md.
EOF
}

docker_container_detected() {
  command -v docker >/dev/null 2>&1 || return 1
  local out=""
  out=$(docker ps --format '{{.Names}} {{.Image}}' 2>/dev/null) || return 1
  [[ -n "$out" ]] || return 1
  grep -Eiq 'jellyfin' <<<"$out"
}

preflight_os() {
  [[ -r "$OS_RELEASE_FILE" ]] || die "$OS_RELEASE_FILE fehlt oder ist nicht lesbar; nur Ubuntu/Debian werden unterstützt." 3
  # shellcheck disable=SC1090
  . "$OS_RELEASE_FILE"
  local ids=" ${ID:-} ${ID_LIKE:-} "
  case "$ids" in
    *" ubuntu "*|*" debian "*) ;;
    *) die "Nur Ubuntu/Debian werden unterstützt (erkannt: ${PRETTY_NAME:-${ID:-unbekannt}})." 3 ;;
  esac
  if [[ "$TEST_MODE" -eq 0 && -f /.dockerenv ]]; then
    print_docker_hint
    die "Der Installer läuft in einem Container; bitte native systemd-Installation verwenden." 3
  fi
  local arch=""
  arch=$(uname -m 2>/dev/null || true)
  case "$arch" in
    x86_64|amd64|aarch64|arm64) ;;
    *) die "Nicht unterstützte Architektur: ${arch:-unbekannt}. Die gepinnten OpenCV-Pakete decken glibc-Linux auf x86_64 und AArch64 ab." 3 ;;
  esac
}

detect_service() {
  local requested="${OPT_SERVICE_NAME:-$DEFAULT_SERVICE_NAME}"
  requested="${requested%.service}"
  if [[ ! "$requested" =~ ^[A-Za-z0-9_.@-]+$ ]]; then
    die "Ungültiger Dienstname: $requested" 2
  fi
  SERVICE_NAME="$requested"
  UNIT="${SERVICE_NAME}.service"

  if ! command -v systemctl >/dev/null 2>&1; then
    if docker_container_detected; then
      print_docker_hint
      die "Docker erkannt, aber systemd/systemctl ist nicht verfügbar. Nur native systemd-Installationen werden unterstützt." 3
    fi
    die "systemctl nicht gefunden. Dieser Installer benötigt ein systemd-basiertes Ubuntu/Debian." 3
  fi

  if ! systemctl cat "$UNIT" >/dev/null 2>&1; then
    if docker_container_detected; then
      print_docker_hint
      die "Keine systemd-Unit '$UNIT' gefunden, aber ein Jellyfin-Docker-Container läuft. Docker wird von diesem Installer nicht unterstützt." 3
    fi
    die "systemd-Unit '$UNIT' nicht gefunden. Läuft Jellyfin nativ unter einem anderen Namen? Dann --service-name verwenden." 3
  fi

  if ! systemctl is-active --quiet "$UNIT" 2>/dev/null; then
    if docker_container_detected; then
      print_docker_hint
      die "systemd-Unit '$UNIT' ist nicht aktiv, aber ein Jellyfin-Container läuft. Docker wird nicht unterstützt." 3
    fi
    die "Der Dienst '$UNIT' ist nicht aktiv. Bitte zuerst starten (sudo systemctl start $UNIT) und erneut versuchen." 3
  fi
  info "systemd-Unit '$UNIT' ist vorhanden und aktiv."
}

require_tools() {
  local missing=()
  local tool
  for tool in mktemp flock sed grep awk tr head df date id mv cp rm mkdir chmod dirname basename sleep cat; do
    if ! command -v "$tool" >/dev/null 2>&1; then
      missing+=("$tool")
    fi
  done
  if [[ ${#missing[@]} -gt 0 ]]; then
    die "Erforderliche Werkzeuge fehlen: ${missing[*]}" 3
  fi
  if [[ "$SKIP_FACE" -eq 0 ]]; then
    if ! command -v runuser >/dev/null 2>&1 && ! command -v sudo >/dev/null 2>&1; then
      die "Weder 'runuser' noch 'sudo' gefunden; der Worker-Smoke-Test als Dienstbenutzer ist nicht möglich." 3
    fi
  fi
}

# ---------------------------------------------------------------------------
# Paths, service user, Python, Jellyfin URL
# ---------------------------------------------------------------------------
read_env_file_value() {
  local file="$1"
  local key="$2"
  local line value
  [[ -r "$file" ]] || return 1
  while IFS= read -r line; do
    line="${line#"${line%%[![:space:]]*}"}"
    [[ -z "$line" || "$line" == \#* ]] && continue
    line="${line#export }"
    if [[ "$line" == "$key="* ]]; then
      value="${line#*=}"
      value="${value%%[[:space:]]#*}"
      value="${value%"${value##*[![:space:]]}"}"
      value="${value#\"}"
      value="${value%\"}"
      value="${value#\'}"
      value="${value%\'}"
      printf '%s' "$value"
      return 0
    fi
  done <"$file"
  return 1
}

validate_face_home() {
  local target="${1%/}"
  if [[ -z "$target" || "$target" != /* || "$target" == "/" ]]; then
    die "Das Face-Ziel muss ein absoluter Pfad sein (nicht /): '$target'" 2
  fi
  case "$target" in
    *"/../"*|*"/.."|*"/./"*|*"/.") die "Das Face-Ziel darf keine '.'- oder '..'-Segmente enthalten: $target" 2 ;;
  esac
  if [[ ! "$target" =~ ^/[A-Za-z0-9._/@:+-]+$ ]]; then
    die "Das Face-Ziel enthält nicht unterstützte Zeichen (erlaubt sind Buchstaben, Ziffern und . _ / @ : + -): $target" 2
  fi
  FACE_HOME="$target"
}

resolve_paths() {
  local value=""
  if [[ -n "$OPT_DATA_DIR" ]]; then
    DATA_DIR="$OPT_DATA_DIR"
  else
    value=$(read_env_file_value "$DEFAULT_ENV_FILE" JELLYFIN_DATA_DIR || true)
    DATA_DIR="${value:-$DEFAULT_DATA_DIR}"
  fi
  if [[ -n "$OPT_CONFIG_DIR" ]]; then
    CONFIG_DIR="$OPT_CONFIG_DIR"
  else
    value=$(read_env_file_value "$DEFAULT_ENV_FILE" JELLYFIN_CONFIG_DIR || true)
    CONFIG_DIR="${value:-$DEFAULT_CONFIG_DIR}"
  fi
  DATA_DIR="${DATA_DIR%/}"
  CONFIG_DIR="${CONFIG_DIR%/}"
  [[ "$DATA_DIR" == /* ]] || die "Datenordner muss absolut sein: $DATA_DIR" 2
  [[ "$CONFIG_DIR" == /* ]] || die "Konfigurationsordner muss absolut sein: $CONFIG_DIR" 2
  PLUGINS_DIR="${DATA_DIR}/plugins"
  PLUGIN_CONFIGS_DIR="${PLUGINS_DIR}/configurations"
  DROPIN_DIR="${SYSTEMD_DIR}/${UNIT}.d"
  DROPIN_FILE="${DROPIN_DIR}/${DROPIN_NAME}"

  if [[ -n "$OPT_FACE_HOME" ]]; then
    validate_face_home "$OPT_FACE_HOME"
  else
    validate_face_home "$DEFAULT_FACE_TARGET"
  fi

  if [[ -n "$OPT_SERVICE_USER" ]]; then
    SERVICE_USER="$OPT_SERVICE_USER"
  else
    value=$(systemctl show -p User --value "$UNIT" 2>/dev/null || true)
    if [[ -z "$value" ]]; then
      value=$(systemctl show -p User "$UNIT" 2>/dev/null | sed -n 's/^User=//p' | head -n 1 || true)
    fi
    value=$(trim "$value")
    if [[ -z "$value" || "$value" == "-" ]]; then
      value="jellyfin"
    fi
    if [[ ! "$value" =~ ^[A-Za-z0-9_.-]+$ ]]; then
      die "Dienstbenutzer aus systemd-Unit ist ungültig: '$value' (--service-user verwenden)." 3
    fi
    SERVICE_USER="$value"
  fi

  info "Jellyfin-Dienst:   $UNIT"
  info "Dienstbenutzer:    $SERVICE_USER"
  info "Datenordner:       $DATA_DIR"
  info "Plugin-Ordner:     $PLUGINS_DIR"
  info "Face-Ziel:         $FACE_HOME"
}

find_supported_python() {
  local -a candidates=()
  local candidate ver
  if [[ -n "$OPT_PYTHON" ]]; then
    candidates=("$OPT_PYTHON")
  else
    candidates=(python3 /usr/bin/python3 python3.12 python3.13 python3.11 python3.10 python3.14)
  fi
  PYTHON_BIN=""
  PYTHON_VERSION=""
  PYTHON_NEEDS_VENV_BIN=""
  PYTHON_DETECTED_VERSION=""
  for candidate in "${candidates[@]}"; do
    command -v -- "$candidate" >/dev/null 2>&1 || continue
    if ver=$("$candidate" -c 'import sys; v=sys.version_info; print("%d.%d.%d" % v[:3]); sys.exit(0 if (3,10) <= v[:2] <= (3,14) else 1)' 2>/dev/null); then
      if "$candidate" -c 'import ensurepip, venv' >/dev/null 2>&1; then
        PYTHON_BIN="$candidate"
        PYTHON_VERSION="$ver"
        return 0
      fi
      PYTHON_DETECTED_VERSION="$ver"
      PYTHON_NEEDS_VENV_BIN="$candidate"
    fi
  done
  return 1
}

install_with_apt() {
  local -a packages=("$@")
  if [[ "$OPT_APT" == "no" ]]; then
    die "Fehlende Systempakete: ${packages[*]}. Automatische Installation ist deaktiviert (--apt no). Bitte manuell installieren: sudo apt-get update && sudo apt-get install -y ${packages[*]}" 3
  fi
  if [[ "$OPT_APT" == "ask" && "$ASSUME_YES" -eq 0 ]]; then
    if ! confirm "Fehlende Systempakete (${packages[*]}) per apt-get installieren?"; then
      die "Installation abgebrochen. Bitte zuerst manuell installieren: sudo apt-get update && sudo apt-get install -y ${packages[*]}" 3
    fi
  fi
  if [[ "$DRY_RUN" -eq 1 ]]; then
    info "Trockenlauf: würde 'apt-get install -y ${packages[*]}' ausführen."
    return 0
  fi
  if ! command -v apt-get >/dev/null 2>&1; then
    die "apt-get nicht gefunden. Bitte fehlende Pakete manuell installieren: ${packages[*]}" 3
  fi
  info "Installiere Systempakete: ${packages[*]} ..."
  DEBIAN_FRONTEND=noninteractive apt-get update -qq || die "apt-get update fehlgeschlagen. Bitte Paketquellen/Netz prüfen." 3
  DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends "${packages[@]}" || die "apt-get install (${packages[*]}) fehlgeschlagen." 3
}

ensure_python() {
  NO_PYTHON=""
  if find_supported_python; then
    info "Python: $PYTHON_VERSION ($PYTHON_BIN)"
    return 0
  fi
  if [[ -n "$PYTHON_NEEDS_VENV_BIN" ]]; then
    info "Python $PYTHON_DETECTED_VERSION gefunden, aber venv/ensurepip fehlt (Paket python3-venv)."
    install_with_apt python3-venv
    if [[ "$DRY_RUN" -eq 1 ]]; then
      NO_PYTHON=1
      return 0
    fi
    if find_supported_python; then
      info "Python: $PYTHON_VERSION ($PYTHON_BIN)"
      return 0
    fi
    die "Python $PYTHON_DETECTED_VERSION hat weiterhin kein venv/ensurepip. Bitte 'sudo apt-get install -y python3-venv' installieren (oder --python auf einen passenden Interpreter setzen)." 3
  fi

  if [[ -n "$OPT_PYTHON" ]]; then
    die "Der angegebene Python-Interpreter '$OPT_PYTHON' ist nicht nutzbar oder erfüllt nicht die Anforderungen (Python 3.10-3.14 mit venv/ensurepip)." 3
  fi
  local any_version=""
  if command -v python3 >/dev/null 2>&1; then
    any_version=$(python3 -c 'import sys; print("%d.%d" % sys.version_info[:2])' 2>/dev/null || true)
  fi
  if [[ -n "$any_version" ]]; then
    die "Gefundenes Python $any_version wird nicht unterstützt (erforderlich 3.10-3.14). Bitte Ubuntu 22.04 oder neuer verwenden bzw. --python auf 3.10-3.14 setzen." 3
  fi
  info "Kein Python 3 gefunden; python3 und python3-venv werden benötigt."
  install_with_apt python3 python3-venv
  if [[ "$DRY_RUN" -eq 1 ]]; then
    NO_PYTHON=1
    return 0
  fi
  if find_supported_python; then
    info "Python: $PYTHON_VERSION ($PYTHON_BIN)"
    return 0
  fi
  die "Python 3.10-3.14 mit venv/ensurepip konnte nicht eingerichtet werden. Bitte Python-Installation prüfen." 3
}

validate_jellyfin_url() {
  local url="$1"
  local scheme rest authority host
  if [[ ! "$url" =~ ^https?://[^/[:space:]]+(/[^[:space:]]*)?$ ]]; then
    return 1
  fi
  scheme="${url%%://*}"
  rest="${url#*://}"
  authority="${rest%%/*}"
  if [[ "$authority" == \[* ]]; then
    host="${authority%%]*}"
    host="${host#[}"
  else
    host="${authority%%:*}"
  fi
  if [[ "$scheme" == "http" ]]; then
    case "$host" in
      127.0.0.1|localhost|::1|127.*) ;;
      *) return 2 ;;
    esac
  fi
  return 0
}

compute_url_from_config() {
  local network_xml="${CONFIG_DIR}/network.xml"
  local port=""
  if [[ -r "$network_xml" ]]; then
    port=$(sed -n 's:.*<InternalHttpPort>\([0-9][0-9]*\)</InternalHttpPort>.*:\1:p' "$network_xml" 2>/dev/null | head -n 1 || true)
  fi
  port="${port:-8096}"
  printf 'http://127.0.0.1:%s' "$port"
}

probe_public_info() {
  api_call public-info
  if [[ "$API_RC" -ne 0 ]]; then return 1; fi
  local version
  version=$(api_get VERSION || true)
  [[ -n "$version" ]] || return 1
  SERVER_VERSION="$version"
  WIZARD_COMPLETED=$(api_get WIZARD_COMPLETED || true)
  return 0
}

detect_url() {
  local url="$OPT_JELLYFIN_URL"
  local rc=0
  if [[ -z "$url" ]]; then
    url=$(compute_url_from_config)
    info "Jellyfin-URL aus der Konfiguration abgeleitet: $url"
  fi
  url="${url%/}"
  rc=0
  validate_jellyfin_url "$url" || rc=$?
  if [[ "$rc" -eq 2 ]]; then
    die "Unverschlüsseltes HTTP ist nur für Loopback-Adressen erlaubt (Zugangsdaten!). Bitte https:// verwenden oder lokal http://127.0.0.1:<port>." 2
  elif [[ "$rc" -ne 0 ]]; then
    die "Ungültige Jellyfin-URL: $url (Beispiel: http://127.0.0.1:8096 oder https://jellyfin.example.org)." 2
  fi
  JELLYFIN_URL="$url"

  if [[ -z "${PYTHON_BIN:-}" ]]; then
    info "Jellyfin-URL: $JELLYFIN_URL (Trockenlauf ohne Python; keine API-Prüfung möglich)."
    return 0
  fi

  if probe_public_info; then
    info "Jellyfin erreichbar: $JELLYFIN_URL (Version $SERVER_VERSION)."
  else
    local first_error
    first_error=$(api_get ERROR || true)
    if [[ -z "$OPT_JELLYFIN_URL" && "$ASSUME_YES" -eq 0 ]] && tty_available; then
      warn "Jellyfin ist unter $JELLYFIN_URL nicht erreichbar ($(api_error_message "$first_error"))."
      prompt_line JELLYFIN_URL_PROMPT "Jellyfin-URL [http://127.0.0.1:8096]: "
      if [[ -n "$JELLYFIN_URL_PROMPT" ]]; then
        url="${JELLYFIN_URL_PROMPT%/}"
        rc=0
        validate_jellyfin_url "$url" || rc=$?
        if [[ "$rc" -eq 2 ]]; then
          die "Unverschlüsseltes HTTP ist nur für Loopback-Adressen erlaubt." 2
        elif [[ "$rc" -ne 0 ]]; then
          die "Ungültige Jellyfin-URL: $url" 2
        fi
        JELLYFIN_URL="$url"
      fi
      if probe_public_info; then
        info "Jellyfin erreichbar: $JELLYFIN_URL (Version $SERVER_VERSION)."
      else
        die "Jellyfin ist unter $JELLYFIN_URL nicht erreichbar. Bitte URL/Port prüfen (z. B. sudo systemctl status $UNIT) und --jellyfin-url angeben." 5
      fi
    else
      die "Jellyfin ist unter $JELLYFIN_URL nicht erreichbar ($(api_error_message "$first_error")). Bitte URL/Port prüfen und ggf. --jellyfin-url angeben." 5
    fi
  fi
  if [[ "$WIZARD_COMPLETED" != "1" ]]; then
    die "Die Jellyfin-Ersteinrichtung (Startup-Wizard) ist nicht abgeschlossen. Bitte zuerst im Browser einrichten und einen Admin-Benutzer anlegen." 3
  fi
}

# ---------------------------------------------------------------------------
# Admin login (credentials only from /dev/tty)
# ---------------------------------------------------------------------------
prompt_admin_credentials() {
  if ! tty_available; then
    die "Kein Terminal ($TTY_DEV) für die Admin-Anmeldung verfügbar. Bitte den Installer interaktiv in einer Shell ausführen (z. B. 'sudo bash deploy/install.sh')." 4
  fi
  printf '\n' >&2
  info "Admin-Anmeldung an Jellyfin (Zugangsdaten werden nicht protokolliert)."
  while :; do
    prompt_line ADMIN_USER "Jellyfin-Admin-Benutzername: "
    if [[ -n "$ADMIN_USER" ]]; then break; fi
    warn "Der Benutzername darf nicht leer sein."
  done
  while :; do
    prompt_secret ADMIN_PASSWORD "Jellyfin-Admin-Passwort (wird nicht angezeigt): "
    if [[ -n "$ADMIN_PASSWORD" ]]; then break; fi
    warn "Das Passwort darf nicht leer sein."
  done
}

login_admin() {
  # User name and password are passed through the child environment only
  # (SXR_ADMIN_USER / SXR_ADMIN_PASSWORD); no credential is a process argument.
  api_call login
  if [[ "$API_RC" -ne 0 ]]; then
    local code
    code=$(api_get ERROR || true)
    if [[ "$code" == "auth" ]]; then
      die "Admin-Anmeldung fehlgeschlagen. Benutzername/Passwort prüfen und sicherstellen, dass der Benutzer Administrator ist." 4
    fi
    die "Admin-Anmeldung fehlgeschlagen: $(api_error_message "$code")" 4
  fi
  local token
  token=$(api_get TOKEN || true)
  if [[ -z "$token" ]]; then
    die "Jellyfin lieferte kein Sitzungstoken." 4
  fi
  SESSION_TOKEN="$token"
  ok "Admin-Anmeldung erfolgreich."
}

ensure_session_retry() {
  local i=0
  local code=""
  while [[ $i -lt 15 ]]; do
    api_call plugins
    if [[ "$API_RC" -eq 0 ]]; then return 0; fi
    code=$(api_get ERROR || true)
    if [[ "$code" == "auth" ]]; then
      if [[ -z "${ADMIN_PASSWORD:-}" ]]; then return 1; fi
      info "Sitzung ist abgelaufen; melde erneut an ..."
      login_admin || return 1
      i=$((i + 1))
      continue
    fi
    i=$((i + 1))
    sleep 2
  done
  return 1
}

logout_session() {
  if [[ -n "${SESSION_TOKEN:-}" && -n "${PYTHON_BIN:-}" && -n "${HELPER_PATH:-}" && -f "${HELPER_PATH:-}" && -n "${JELLYFIN_URL:-}" ]]; then
    api_call logout || true
  fi
  SESSION_TOKEN=""
  ADMIN_PASSWORD=""
  ADMIN_USER=""
}

# ---------------------------------------------------------------------------
# TMDb key check (read-only, never prints value or file contents)
# ---------------------------------------------------------------------------
tmdb_check() {
  TMDB_KEY_FOUND=0
  local file="${PLUGIN_CONFIGS_DIR}/Jellyfin.Plugin.Tmdb.xml"
  if [[ -f "$file" && ! -L "$file" && -r "$file" ]]; then
    if head -c 1048576 -- "$file" 2>/dev/null \
      | tr -d '\r' \
      | tr '\n' ' ' \
      | grep -Eq '<TmdbApiKey>[[:space:]]*(<!\[CDATA\[[^]]+|[^<[:space:]])'; then
      TMDB_KEY_FOUND=1
    fi
  fi
}

print_tmdb_result() {
  local text="nein"
  if [[ "$TMDB_KEY_FOUND" -eq 1 ]]; then text="ja"; fi
  local line="TMDb-API-Schlüssel gefunden: ${text}"
  _log_file_write "INFO" "$line"
  printf '%s\n' "$line"
}

# ---------------------------------------------------------------------------
# Plugin repository / plugin installation / stale plugin folders
# ---------------------------------------------------------------------------
ensure_backup_dir() {
  if [[ -n "$BACKUP_DIR" ]]; then return 0; fi
  mkdir -p -- "$BACKUP_ROOT" || die "Backup-Verzeichnis kann nicht angelegt werden: $BACKUP_ROOT" 6
  chmod 0700 -- "$BACKUP_ROOT" 2>/dev/null || true
  BACKUP_DIR=$(mktemp -d "${BACKUP_ROOT}/$(date -u '+%Y%m%dT%H%M%SZ').XXXXXX") || die "Backup-Verzeichnis kann nicht angelegt werden." 6
  chmod 0700 -- "$BACKUP_DIR" 2>/dev/null || true
  BACKUP_USED=1
}

backup_existing_file() {
  local src="$1"
  local subdir="$2"
  ensure_backup_dir
  mkdir -p -- "${BACKUP_DIR}/${subdir}" || die "Backup-Unterordner kann nicht angelegt werden." 6
  cp -p -- "$src" "${BACKUP_DIR}/${subdir}/$(basename -- "$src")" || die "Vorhandene Datei konnte nicht gesichert werden: $src" 6
}

wait_for_plugin_dll() {
  local dir="$1"
  local i=0
  while [[ $i -lt 60 ]]; do
    if [[ -f "$dir/Jellyfin.Plugin.SmartXRay.dll" ]]; then return 0; fi
    sleep 1
    i=$((i + 1))
  done
  return 1
}

cleanup_stale_plugin_dirs() {
  local expected="$1"
  local dir base dest
  [[ -d "$PLUGINS_DIR" ]] || return 0
  for dir in "$PLUGINS_DIR"/*/; do
    [[ -d "$dir" ]] || continue
    dir="${dir%/}"
    if [[ "$dir" == "$expected" ]]; then continue; fi
    if [[ -L "$dir" ]]; then
      warn "Symbolischer Link im Plugin-Ordner wird nicht verändert: $(basename -- "$dir")"
      continue
    fi
    if [[ ! -f "$dir/Jellyfin.Plugin.SmartXRay.dll" ]]; then continue; fi
    ensure_backup_dir
    mkdir -p -- "${BACKUP_DIR}/plugins" || die "Backup-Unterordner für Plugin-Ordner kann nicht angelegt werden." 6
    base=$(basename -- "$dir")
    dest="${BACKUP_DIR}/plugins/${base}"
    if [[ -e "$dest" ]]; then dest="${dest}.$(date +%s)"; fi
    mv -- "$dir" "$dest" || die "Alter Plugin-Ordner konnte nicht gesichert werden: $dir" 6
    STALE_MOVED=1
    info "Alter Plugin-Ordner gesichert: $base -> $dest"
  done
}

find_plugin_dir() {
  PLUGIN_DIR_FOUND=""
  if [[ -n "${TARGET_PLUGIN_DIR:-}" && -f "$TARGET_PLUGIN_DIR/Jellyfin.Plugin.SmartXRay.dll" && -f "$TARGET_PLUGIN_DIR/face-worker/setup.sh" ]]; then
    PLUGIN_DIR_FOUND="$TARGET_PLUGIN_DIR"
    return 0
  fi
  local dir count=0 candidate=""
  if [[ -d "$PLUGINS_DIR" ]]; then
    for dir in "$PLUGINS_DIR"/*/; do
      [[ -d "$dir" ]] || continue
      dir="${dir%/}"
      if [[ -f "$dir/Jellyfin.Plugin.SmartXRay.dll" && -f "$dir/face-worker/setup.sh" ]]; then
        count=$((count + 1))
        candidate="$dir"
      fi
    done
    if [[ "$count" -gt 1 && -n "${INSTALLED_VERSION:-}" ]]; then
      for dir in "$PLUGINS_DIR"/*/; do
        [[ -d "$dir" ]] || continue
        dir="${dir%/}"
        if [[ "$(basename -- "$dir")" == *"_${INSTALLED_VERSION}" && -f "$dir/Jellyfin.Plugin.SmartXRay.dll" && -f "$dir/face-worker/setup.sh" ]]; then
          PLUGIN_DIR_FOUND="$dir"
          return 0
        fi
      done
    fi
  fi
  if [[ "$count" -eq 1 ]]; then
    PLUGIN_DIR_FOUND="$candidate"
    return 0
  fi
  if [[ "$count" -gt 1 ]]; then return 2; fi
  return 1
}

# ---------------------------------------------------------------------------
# Face worker (setup.sh from the installed plugin folder)
# ---------------------------------------------------------------------------
run_as_service() {
  local user="$SERVICE_USER"
  if [[ -z "$user" || "$user" == "root" || "$user" == "0" ]]; then
    ( cd / && "$@" )
    return $?
  fi
  if command -v runuser >/dev/null 2>&1; then
    ( cd / && runuser -u "$user" -- "$@" )
    return $?
  fi
  if command -v sudo >/dev/null 2>&1; then
    ( cd / && sudo -u "$user" -- "$@" )
    return $?
  fi
  return 1
}

service_user_can_read_face() {
  local model
  run_as_service sh -c 'test -x "$1"' sh "$VENV_PY" || return 1
  for model in "${MODEL_FILES[@]}"; do
    run_as_service sh -c 'test -r "$1"' sh "${FACE_HOME}/models/${model}" || return 1
  done
  return 0
}

setup_face() {
  step "Lokale Gesichtserkennung einrichten"
  local found=0
  find_plugin_dir || found=$?
  if [[ "$found" -eq 1 ]]; then
    die "Kein installiertes Smart-X-Ray-Plugin mit face-worker/setup.sh gefunden. Bitte das Plugin zuerst installieren (ohne --skip-plugin)." 7
  elif [[ "$found" -eq 2 ]]; then
    die "Mehrere Smart-X-Ray-Plugin-Ordner gefunden. Bitte zuerst bereinigen (nur eine Kopie derselben Plugin-ID), z. B. alte Ordner unter $PLUGINS_DIR sichern/entfernen." 7
  fi
  PLUGIN_DIR="$PLUGIN_DIR_FOUND"
  info "Plugin-Ordner: $PLUGIN_DIR"
  info "Face-Ziel:     $FACE_HOME"

  local rel
  for rel in face-worker/setup.sh face-worker/requirements.txt face-worker/worker.py; do
    if [[ ! -f "$PLUGIN_DIR/$rel" || -L "$PLUGIN_DIR/$rel" ]]; then
      die "Plugin-Datei fehlt oder ist kein reguläres File: $PLUGIN_DIR/$rel. Bitte aktuelle Smart-X-Ray-Version installieren." 7
    fi
  done
  if [[ -L "$FACE_HOME" ]]; then
    die "Das Face-Ziel darf kein symbolischer Link sein: $FACE_HOME" 7
  fi
  if [[ -e "$FACE_HOME" && ! -d "$FACE_HOME" ]]; then
    die "Das Face-Ziel existiert, ist aber kein Verzeichnis: $FACE_HOME" 7
  fi

  info "Führe face-worker/setup.sh aus dem installierten Plugin-Ordner aus ..."
  local rc=0
  # A non-zero exit of setup.sh is an expected, handled outcome here; suppress
  # the ERR trap for the duration of the call (set +e alone would not).
  trap - ERR
  if [[ -n "$LOG_FILE" ]]; then
    set +e
    ( cd "$PLUGIN_DIR" && PYTHON="$PYTHON_BIN" bash face-worker/setup.sh "$FACE_HOME" ) 2>&1 | tee -a "$LOG_FILE"
    rc=${PIPESTATUS[0]}
    set -e
  else
    set +e
    ( cd "$PLUGIN_DIR" && PYTHON="$PYTHON_BIN" bash face-worker/setup.sh "$FACE_HOME" )
    rc=$?
    set -e
  fi
  trap 'on_err "$LINENO"' ERR
  if [[ "$rc" -ne 0 ]]; then
    die "face-worker/setup.sh ist fehlgeschlagen (Exit $rc). Ursache: Python/Netz/Proxy/Plattenplatz/Rechte. Details oben bzw. in $LOG_FILE; Skript ggf. erneut ausführen." 7
  fi

  VENV_PY="${FACE_HOME}/venv/bin/python"
  if [[ ! -x "$VENV_PY" ]]; then
    die "Nach setup.sh fehlt der venv-Interpreter: $VENV_PY" 7
  fi
  local model
  for model in "${MODEL_FILES[@]}"; do
    if [[ ! -s "${FACE_HOME}/models/${model}" ]]; then
      die "Nach setup.sh fehlt das Modell: ${FACE_HOME}/models/${model}" 7
    fi
  done

  if ! service_user_can_read_face; then
    info "Passe Leserechte für den Dienstbenutzer an (chmod a+rx auf Face-Verzeichnisse, keine Besitzänderung) ..."
    chmod a+rx -- "$FACE_HOME" 2>/dev/null || true
    chmod a+rx -- "${FACE_HOME}/venv" 2>/dev/null || true
    chmod a+rx -- "${FACE_HOME}/models" 2>/dev/null || true
    for model in "${MODEL_FILES[@]}"; do
      chmod a+r -- "${FACE_HOME}/models/${model}" 2>/dev/null || true
    done
    local parent
    parent=$(dirname -- "$FACE_HOME")
    if [[ -d "$parent" && "$parent" != "/" ]]; then
      chmod a+rx -- "$parent" 2>/dev/null || true
    fi
    if ! service_user_can_read_face; then
      die "Der Dienstbenutzer '$SERVICE_USER' kann $FACE_HOME nicht lesen/ausführen. Bitte Verzeichnisrechte prüfen (z. B. chmod 755 $FACE_HOME) und erneut ausführen." 7
    fi
  fi
  ok "Rechte für Dienstbenutzer '$SERVICE_USER' auf $FACE_HOME geprüft."
  FACE_DONE=1
}

# ---------------------------------------------------------------------------
# systemd drop-in
# ---------------------------------------------------------------------------
dropin_content() {
  printf '%s\n' \
    '# Managed by the Smart X-Ray installer (deploy/install.sh).' \
    '# Remove this file to undo the SMARTXRAY_FACE_HOME setting.' \
    '[Service]' \
    "Environment=\"SMARTXRAY_FACE_HOME=${FACE_HOME}\""
}

check_dropin_conflicts() {
  local dir="$1"
  local file base
  if [[ -d "$dir" ]]; then
    for file in "$dir"/*.conf; do
      [[ -e "$file" ]] || continue
      base=$(basename -- "$file")
      if [[ "$base" == "$DROPIN_NAME" ]]; then continue; fi
      if grep -q 'SMARTXRAY_FACE_HOME' -- "$file" 2>/dev/null; then
        if [[ "$base" > "$DROPIN_NAME" ]]; then
          if [[ "$DRY_RUN" -eq 1 ]]; then
            warn "Drop-in-Konflikt: $base definiert SMARTXRAY_FACE_HOME und wird nach $DROPIN_NAME geladen; der reale Lauf würde abbrechen."
          else
            die "Die Drop-in-Datei $file definiert SMARTXRAY_FACE_HOME und wird nach $DROPIN_NAME geladen; sie würde den Installer-Wert überschreiben. Bitte diese Datei bereinigen und erneut ausführen." 8
          fi
        else
          warn "Die Drop-in-Datei $base definiert ebenfalls SMARTXRAY_FACE_HOME; $DROPIN_NAME überschreibt sie."
        fi
      fi
    done
  fi
  if [[ -f "$DEFAULT_ENV_FILE" ]] && grep -q '^[[:space:]]*SMARTXRAY_FACE_HOME=' -- "$DEFAULT_ENV_FILE" 2>/dev/null; then
    warn "$DEFAULT_ENV_FILE setzt SMARTXRAY_FACE_HOME; das Drop-in $DROPIN_NAME überschreibt diesen Wert."
  fi
}

current_env_value() {
  local out="" token
  out=$(systemctl show -p Environment --value "$UNIT" 2>/dev/null || true)
  if [[ -z "$out" ]]; then
    out=$(systemctl show -p Environment "$UNIT" 2>/dev/null || true)
    out="${out#Environment=}"
  fi
  out="${out//$'\n'/ }"
  for token in $out; do
    token="${token#\"}"
    token="${token%\"}"
    token="${token#\'}"
    token="${token%\'}"
    case "$token" in
      SMARTXRAY_FACE_HOME=*) printf '%s' "${token#SMARTXRAY_FACE_HOME=}"; return 0 ;;
    esac
  done
  return 1
}

configure_dropin() {
  step "SMARTXRAY_FACE_HOME für den Jellyfin-Dienst"
  local desired current="" current_trimmed=""
  desired=$(dropin_content)

  if [[ -e "$DROPIN_FILE" || -L "$DROPIN_FILE" ]]; then
    if [[ -L "$DROPIN_FILE" || ! -f "$DROPIN_FILE" ]]; then
      die "Drop-in-Pfad ist keine reguläre Datei: $DROPIN_FILE" 8
    fi
    current=$(cat -- "$DROPIN_FILE")
  fi
  current_trimmed=$(trim "$current")
  if [[ -e "$DROPIN_FILE" && "$current_trimmed" == "$(trim "$desired")" ]]; then
    DROPIN_CHANGED=0
    info "Drop-in unverändert: $DROPIN_FILE"
  else
    if [[ "$DRY_RUN" -eq 1 ]]; then
      if [[ -e "$DROPIN_FILE" ]]; then
        info "Trockenlauf: vorhandenes Drop-in $DROPIN_FILE würde (nach Backup) aktualisiert."
      else
        info "Trockenlauf: Drop-in $DROPIN_FILE würde geschrieben."
      fi
      DROPIN_CHANGED=1
    else
      if [[ -e "$DROPIN_FILE" ]]; then
        backup_existing_file "$DROPIN_FILE" "systemd"
        info "Vorhandenes Drop-in gesichert: $DROPIN_FILE"
      fi
      mkdir -p -- "$DROPIN_DIR" || die "Drop-in-Verzeichnis kann nicht angelegt werden: $DROPIN_DIR" 8
      chmod 0755 -- "$DROPIN_DIR" 2>/dev/null || true
      local tmp
      tmp=$(mktemp "${DROPIN_DIR}/.${DROPIN_NAME}.XXXXXX") || die "Temporäre Drop-in-Datei kann nicht angelegt werden." 8
      if ! printf '%s\n' "$desired" >"$tmp"; then
        rm -f -- "$tmp" 2>/dev/null || true
        die "Drop-in kann nicht geschrieben werden: $DROPIN_FILE" 8
      fi
      chmod 0644 -- "$tmp" 2>/dev/null || true
      if ! mv -f -- "$tmp" "$DROPIN_FILE"; then
        rm -f -- "$tmp" 2>/dev/null || true
        die "Drop-in kann nicht abgelegt werden: $DROPIN_FILE" 8
      fi
      DROPIN_CHANGED=1
      ok "Drop-in geschrieben: $DROPIN_FILE"
      systemctl daemon-reload || die "systemctl daemon-reload fehlgeschlagen." 8
      info "systemd-Konfiguration neu geladen."
    fi
  fi

  local current_env=""
  current_env=$(current_env_value || true)
  if [[ "$current_env" == "$FACE_HOME" ]]; then
    ENV_EFFECTIVE=1
    info "SMARTXRAY_FACE_HOME ist bereits wirksam."
  else
    ENV_EFFECTIVE=0
    PENDING_RESTART=1
    info "SMARTXRAY_FACE_HOME wird mit dem Neustart wirksam."
  fi
  if [[ "$DROPIN_CHANGED" -eq 0 && "$ENV_EFFECTIVE" -eq 0 && "$DRY_RUN" -eq 0 ]]; then
    # Drop-in existed but its value is not effective yet (e.g. written outside
    # this run). Make sure systemd re-reads the unit before the restart.
    systemctl daemon-reload || die "systemctl daemon-reload fehlgeschlagen." 8
  fi
}

# ---------------------------------------------------------------------------
# Restart and verification
# ---------------------------------------------------------------------------
restart_jellyfin() {
  info "Starte $UNIT neu (Wiedergaben werden unterbrochen) ..."
  systemctl restart "$UNIT" || die "systemctl restart $UNIT fehlgeschlagen. Details: journalctl -u $UNIT -n 120 --no-pager" 8
  RESTART_COUNT=$((RESTART_COUNT + 1))
  info "Warte auf Bereitschaft (maximal ${WAIT_SECONDS}s) ..."
  if ! wait_ready; then
    die "Jellyfin wurde nach dem Neustart nicht rechtzeitig bereit (${WAIT_SECONDS}s). Bitte prüfen: systemctl status $UNIT; journalctl -u $UNIT -n 150 --no-pager" 8
  fi
  ok "Jellyfin ist bereit (Version $SERVER_VERSION)."
}

wait_ready() {
  local start=$SECONDS
  local version=""
  while [[ $((SECONDS - start)) -lt "$WAIT_SECONDS" ]]; do
    if systemctl is-active --quiet "$UNIT" 2>/dev/null; then
      api_call public-info
      if [[ "$API_RC" -eq 0 ]]; then
        version=$(api_get VERSION || true)
        if [[ -n "$version" ]]; then
          SERVER_VERSION="$version"
          WIZARD_COMPLETED=$(api_get WIZARD_COMPLETED || true)
          return 0
        fi
      fi
    fi
    sleep 2
  done
  return 1
}

verify_plugin_active() {
  local i=0
  LAST_PLUGIN_VERSION=""
  LAST_PLUGIN_STATUS=""
  LAST_PLUGIN_ERROR=""
  while [[ $i -lt 20 ]]; do
    api_call plugins
    if [[ "$API_RC" -eq 0 ]]; then
      local installed version status
      installed=$(api_get INSTALLED || true)
      version=$(api_get VERSION || true)
      status=$(api_get STATUS || true)
      LAST_PLUGIN_VERSION="$version"
      LAST_PLUGIN_STATUS="$status"
      if [[ "$installed" == "1" && "$version" == "$TARGET_VERSION" && "$status" == "Active" ]]; then
        PLUGIN_VERIFIED=1
        ok "Plugin verifiziert: Smart X-Ray $version (Status Active)."
        return 0
      fi
    else
      LAST_PLUGIN_ERROR=$(api_get ERROR || true)
    fi
    i=$((i + 1))
    sleep 2
  done
  return 1
}

verify_face() {
  local env_value=""
  env_value=$(current_env_value || true)
  if [[ "$env_value" != "$FACE_HOME" ]]; then
    die "SMARTXRAY_FACE_HOME ist nach dem Neustart nicht wirksam (erwartet: $FACE_HOME). Prüfen: systemctl show -p Environment $UNIT; systemctl cat $UNIT" 8
  fi
  ok "SMARTXRAY_FACE_HOME ist im Jellyfin-Dienst wirksam."

  local admin_attempt=0 admin_code=""
  while [[ $admin_attempt -lt 6 ]]; do
    api_call admin
    if [[ "$API_RC" -eq 0 ]]; then break; fi
    admin_code=$(api_get ERROR || true)
    # A freshly restarted server may expose the plugin route a moment later.
    if [[ "$admin_code" == "server" || "$admin_code" == "not_found" ]]; then
      admin_attempt=$((admin_attempt + 1))
      sleep 2
      continue
    fi
    break
  done
  if [[ "$API_RC" -ne 0 ]]; then
    die "GET /SmartXRay/Admin fehlgeschlagen ($(api_error_message "$admin_code")). Ist das Plugin aktiv und der Benutzer Administrator? Log: journalctl -u $UNIT -n 150 --no-pager" 8
  fi
  local ready
  ready=$(api_get FACE_READY || true)
  if [[ "$ready" != "1" ]]; then
    die "Jellyfin meldet faceReady=false. Bitte prüfen: SMARTXRAY_FACE_HOME, Rechte auf $FACE_HOME (venv/bin/python und models), worker.py im Plugin-Ordner, Log: journalctl -u $UNIT -n 150 --no-pager" 8
  fi
  ok "Jellyfin meldet faceReady=true."

  if ! service_user_can_read_face; then
    die "Dienstbenutzer '$SERVICE_USER' kann $FACE_HOME nicht lesen/ausführen. Bitte Rechte prüfen." 8
  fi
  local payload='{"portraits":[],"frames":[],"threshold":0.55,"margin":0.1}'
  local expected='{"ok":true,"referenceCount":0,"frames":[]}'
  local smoke_out="" smoke_rc=0
  if smoke_out=$(run_as_service "$VENV_PY" -I -B -u "$PLUGIN_DIR/face-worker/worker.py" --models "${FACE_HOME}/models" --threads 1 --memory-mb 512 <<<"$payload" 2>/dev/null); then
    smoke_rc=0
  else
    smoke_rc=$?
  fi
  smoke_out=$(trim "$smoke_out")
  if [[ "$smoke_rc" -ne 0 || "$smoke_out" != "$expected" ]]; then
    die "Worker-Smoke-Test als Dienstbenutzer '$SERVICE_USER' fehlgeschlagen (Exit $smoke_rc). Ausgabe: ${smoke_out:-<leer>}. Bitte Python/OpenCV/Modelle/Rechte prüfen." 8
  fi
  ok "Worker-Smoke-Test als Dienstbenutzer '$SERVICE_USER' erfolgreich."
}

# ---------------------------------------------------------------------------
# Main install flow
# ---------------------------------------------------------------------------
run_install() {
  prompt_admin_credentials
  login_admin

  REPO_CHANGED=0
  REPO_RESTARTED=0
  TARGET_VERSION=""
  TARGET_ABI=""
  PACKAGE_NAME=""
  REPOSITORY_EFFECTIVE="$MANIFEST_URL"
  TARGET_PLUGIN_DIR=""
  PLUGIN_DIR=""
  INSTALLED=""
  INSTALLED_VERSION=""
  INSTALLED_STATUS=""
  INSTALLED_NAME=""
  NEED_INSTALL=0
  INSTALLED_NOW=0
  PLUGIN_ACTION="skip"
  STALE_MOVED=0
  DROPIN_CHANGED=0
  ENV_EFFECTIVE=0
  PENDING_RESTART=0
  RESTART_COUNT=0
  FACE_DONE=0
  PLUGIN_VERIFIED=0

  if [[ "$SKIP_PLUGIN" -eq 0 ]]; then
    step "Plugin-Repository und Smart X-Ray"
    if [[ "$NO_RESTART" -eq 1 ]]; then
      # Never modify the repository list when we are not allowed to load it:
      # check first (read-only) and abort before any POST.
      api_call ensure-repo --manifest-url "$MANIFEST_URL" --dry-run
      if [[ "$API_RC" -ne 0 ]]; then
        api_fail "Repository konnte nicht geprüft werden" 5
      fi
      if [[ "$(api_get CHANGED || printf '0')" == "1" ]]; then
        die "Die Smart-X-Ray-Repository-URL fehlt oder ist deaktiviert und müsste erst nach einem Jellyfin-Neustart geladen werden. Bitte --no-restart entfernen." 8
      fi
    fi
    api_call ensure-repo --manifest-url "$MANIFEST_URL"
    if [[ "$API_RC" -ne 0 ]]; then
      api_fail "Repository konnte nicht geprüft/ergänzt werden" 5
    fi
    REPO_CHANGED=$(api_get CHANGED || printf '0')
    REPOSITORY_EFFECTIVE=$(api_get REPO_URL || printf '%s' "$MANIFEST_URL")
    if [[ "$REPO_CHANGED" == "1" ]]; then
      ok "Plugin-Repository ergänzt/aktiviert: $REPOSITORY_EFFECTIVE"
      if [[ "$NO_RESTART" -eq 1 ]]; then
        die "Die neue Repository-URL wird von Jellyfin erst nach einem Neustart geladen. Bitte --no-restart entfernen." 8
      fi
      restart_jellyfin
      REPO_RESTARTED=1
      PENDING_RESTART=0
      if ! ensure_session_retry; then
        die "Jellyfin-Sitzung nach dem Neustart konnte nicht wiederhergestellt werden." 4
      fi
    else
      info "Plugin-Repository ist bereits eingerichtet."
    fi

    local -a catalog_args=(--manifest-url "$REPOSITORY_EFFECTIVE")
    if [[ -n "$OPT_PLUGIN_VERSION" ]]; then catalog_args+=(--version "$OPT_PLUGIN_VERSION"); fi
    api_call catalog "${catalog_args[@]}"
    if [[ "$API_RC" -ne 0 ]]; then api_fail "Plugin-Katalog konnte nicht gelesen werden" 5; fi
    local found
    found=$(api_get FOUND || printf '0')
    if [[ "$found" != "1" && "$REPO_RESTARTED" -eq 0 ]]; then
      info "Smart X-Ray ist noch nicht im Katalog; starte Jellyfin einmal neu und prüfe erneut ..."
      if [[ "$NO_RESTART" -eq 1 ]]; then
        die "Smart X-Ray ist erst nach einem Neustart im Katalog. Bitte --no-restart entfernen." 8
      fi
      restart_jellyfin
      REPO_RESTARTED=1
      PENDING_RESTART=0
      if ! ensure_session_retry; then
        die "Jellyfin-Sitzung nach dem Neustart konnte nicht wiederhergestellt werden." 4
      fi
      api_call catalog "${catalog_args[@]}"
      if [[ "$API_RC" -ne 0 ]]; then api_fail "Plugin-Katalog konnte nicht gelesen werden" 5; fi
      found=$(api_get FOUND || printf '0')
    fi
    if [[ "$found" != "1" ]]; then
      local reason
      reason=$(api_get REASON || true)
      die "Smart X-Ray ist im Plugin-Katalog nicht verfügbar (Grund: ${reason:-unbekannt}). Bitte prüfen: Jellyfin 12.4 vorausgesetzt; der Jellyfin-Prozess benötigt Zugriff auf raw.githubusercontent.com; Manifest-URL $MANIFEST_URL; ggf. --plugin-version prüfen." 6
    fi
    TARGET_VERSION=$(api_get VERSION || true)
    TARGET_ABI=$(api_get TARGET_ABI || true)
    PACKAGE_NAME=$(api_get PACKAGE_NAME || true)
    REPOSITORY_EFFECTIVE=$(api_get REPOSITORY_URL || printf '%s' "$REPOSITORY_EFFECTIVE")
    if [[ -z "$TARGET_VERSION" || -z "$PACKAGE_NAME" ]]; then
      die "Plugin-Katalog lieferte keine gültige Version/keinen Paketnamen." 6
    fi
    info "Katalog: Smart X-Ray ${TARGET_VERSION} (targetAbi ${TARGET_ABI:-unbekannt}) aus $REPOSITORY_EFFECTIVE"

    api_call plugins
    if [[ "$API_RC" -ne 0 ]]; then api_fail "Installierte Plugins konnten nicht gelesen werden" 6; fi
    INSTALLED=$(api_get INSTALLED || printf '0')
    INSTALLED_VERSION=$(api_get VERSION || true)
    INSTALLED_STATUS=$(api_get STATUS || true)
    INSTALLED_NAME=$(api_get PACKAGE_NAME || true)

    if [[ "$INSTALLED" == "1" && "$INSTALLED_VERSION" == "$TARGET_VERSION" && ( "$INSTALLED_STATUS" == "Active" || "$INSTALLED_STATUS" == "Restart" ) ]]; then
      NEED_INSTALL=0
      PLUGIN_ACTION="current"
      info "Smart X-Ray ${INSTALLED_VERSION} ist bereits installiert (Status: ${INSTALLED_STATUS}); keine Neuinstallation nötig."
      if [[ "$INSTALLED_STATUS" == "Restart" ]]; then PENDING_RESTART=1; fi
    elif [[ "$INSTALLED" == "1" && -z "$OPT_PLUGIN_VERSION" ]] && version_gt "$INSTALLED_VERSION" "$TARGET_VERSION"; then
      warn "Installierte Version $INSTALLED_VERSION ist neuer als die Katalogversion $TARGET_VERSION; es wird nicht automatisch heruntergestuft (--plugin-version $INSTALLED_VERSION erzwingt sie)."
      TARGET_VERSION="$INSTALLED_VERSION"
      if [[ -n "$INSTALLED_NAME" ]]; then PACKAGE_NAME="$INSTALLED_NAME"; fi
      NEED_INSTALL=0
      PLUGIN_ACTION="newer"
      if [[ "$INSTALLED_STATUS" != "Active" ]]; then PENDING_RESTART=1; fi
    else
      NEED_INSTALL=1
    fi

    if [[ "$NEED_INSTALL" -eq 1 ]]; then
      if [[ "$INSTALLED" == "1" ]]; then
        info "Installiere/aktualisiere Smart X-Ray ${TARGET_VERSION} über das Plugin-Repository (bisher: ${INSTALLED_VERSION:-unbekannt}, Status ${INSTALLED_STATUS:-unbekannt}) ..."
      else
        info "Installiere Smart X-Ray ${TARGET_VERSION} über das Plugin-Repository ..."
      fi
      api_call install --manifest-url "$REPOSITORY_EFFECTIVE" --version "$TARGET_VERSION"
      if [[ "$API_RC" -ne 0 ]]; then
        api_fail "Plugin-Installation fehlgeschlagen" 6
      fi
      INSTALLED_NOW=1
      PLUGIN_ACTION="installed"
      PENDING_RESTART=1
      local install_version
      install_version=$(api_get VERSION || true)
      if [[ -n "$install_version" && "$install_version" != "$TARGET_VERSION" ]]; then
        die "Jellyfin meldete eine abweichende Installationsversion (${install_version} statt ${TARGET_VERSION})." 6
      fi
      TARGET_PLUGIN_DIR="${PLUGINS_DIR}/${PACKAGE_NAME}_${TARGET_VERSION}"
      info "Installationsanfrage angenommen; warte auf die Plugin-Dateien ..."
      if ! wait_for_plugin_dll "$TARGET_PLUGIN_DIR"; then
        die "Plugin-Dateien wurden nicht unter $TARGET_PLUGIN_DIR abgelegt. Bitte Jellyfin-Log prüfen (journalctl -u $UNIT -n 150 --no-pager): Download, MD5-Prüfung, Schreibrechte." 6
      fi
      local rel
      for rel in face-worker/setup.sh face-worker/requirements.txt face-worker/worker.py; do
        if [[ ! -f "$TARGET_PLUGIN_DIR/$rel" ]]; then
          die "Das installierte Plugin-Paket enthält $rel nicht. Bitte aktuelle Version/Repository prüfen." 6
        fi
      done
      ok "Plugin-Dateien vorhanden: $TARGET_PLUGIN_DIR"
    fi

    TARGET_PLUGIN_DIR="${PLUGINS_DIR}/${PACKAGE_NAME}_${TARGET_VERSION}"
    if [[ -d "$TARGET_PLUGIN_DIR" && -f "$TARGET_PLUGIN_DIR/Jellyfin.Plugin.SmartXRay.dll" ]]; then
      cleanup_stale_plugin_dirs "$TARGET_PLUGIN_DIR"
      if [[ "$STALE_MOVED" -eq 1 ]]; then PENDING_RESTART=1; fi
    elif [[ "$INSTALLED" == "1" ]]; then
      warn "Vorhandenes Plugin liegt nicht im API-Zielordner ($TARGET_PLUGIN_DIR); es wird nicht automatisch bereinigt."
    fi
  else
    info "--skip-plugin: Repository und Plugin werden nicht verändert."
  fi

  if [[ "$SKIP_FACE" -eq 0 ]]; then
    setup_face
    configure_dropin
  else
    info "--skip-face: Gesichtserkennung wird nicht eingerichtet (kein setup.sh, kein Drop-in)."
  fi

  if [[ "$PENDING_RESTART" -eq 1 && "$NO_RESTART" -eq 0 ]]; then
    step "Jellyfin neu starten"
    restart_jellyfin
    if ! ensure_session_retry; then
      die "Jellyfin-Sitzung nach dem Neustart konnte nicht wiederhergestellt werden." 4
    fi
    PENDING_RESTART=0
  elif [[ "$PENDING_RESTART" -eq 1 ]]; then
    warn "Neustart ausstehend (--no-restart). Plugin/SMARTXRAY_FACE_HOME werden erst nach 'sudo systemctl restart $UNIT' wirksam."
  elif [[ "$RESTART_COUNT" -eq 0 ]]; then
    info "Kein Neustart erforderlich (keine wirksame Änderung)."
  fi

  if [[ "$PENDING_RESTART" -eq 0 ]]; then
    step "Verifikation"
    if [[ "$SKIP_PLUGIN" -eq 0 ]]; then
      if ! verify_plugin_active; then
        die "Plugin ist nach dem Neustart nicht aktiv (erwartet: Smart X-Ray ${TARGET_VERSION}, Status Active; erkannt: Version '${LAST_PLUGIN_VERSION:-?}', Status '${LAST_PLUGIN_STATUS:-?}', API-Fehler '${LAST_PLUGIN_ERROR:-?}'). Bitte prüfen: journalctl -u $UNIT -n 150 --no-pager; Jellyfin-Version 12.4; alte Plugin-Ordner; ABI." 8
      fi
    fi
    if [[ "$SKIP_FACE" -eq 0 ]]; then
      verify_face
    fi
  else
    warn "Verifikation übersprungen, weil der Neustart noch aussteht. Nach 'sudo systemctl restart $UNIT' erneut prüfen oder den Installer ohne --no-restart ausführen."
  fi

  finish_session
  tmdb_check
  print_summary
}

# ---------------------------------------------------------------------------
# Dry run (read-only planning)
# ---------------------------------------------------------------------------
run_dry_run() {
  step "Trockenlauf – es werden keine Änderungen vorgenommen"
  info "Kein apt, kein setup.sh, keine Schreibzugriffe auf Plugin-/Face-/systemd-Pfade, kein Neustart."
  if [[ -z "${PYTHON_BIN:-}" ]]; then
    info "Python ist nicht verfügbar; die API-Schritte würden zuerst python3/python3-venv per apt installieren. Ohne Python werden Repository/Plugin hier nicht geprüft."
    tmdb_check
    step "Zusammenfassung (Trockenlauf)"
    info "Jellyfin-URL: ${JELLYFIN_URL:-unbekannt}"
    info "Face-Ziel:   $FACE_HOME (setup.sh würde ausgeführt)"
    info "Drop-in:     ${SYSTEMD_DIR}/${UNIT}.d/${DROPIN_NAME} (würde geprüft/geschrieben)"
    printf '\n'
    print_tmdb_result
    return 0
  fi

  prompt_admin_credentials
  login_admin

  REPO_CHANGED=0
  TARGET_VERSION=""
  PACKAGE_NAME=""
  INSTALLED=""
  INSTALLED_VERSION=""
  INSTALLED_STATUS=""
  REPOSITORY_EFFECTIVE="$MANIFEST_URL"
  TARGET_PLUGIN_DIR=""
  PLUGIN_DIR=""
  local plan_install="unbekannt"
  local found="0"

  if [[ "$SKIP_PLUGIN" -eq 0 ]]; then
    api_call ensure-repo --manifest-url "$MANIFEST_URL" --dry-run
    if [[ "$API_RC" -ne 0 ]]; then api_fail "Repository-Planung fehlgeschlagen" 5; fi
    REPO_CHANGED=$(api_get CHANGED || printf '0')
    REPOSITORY_EFFECTIVE=$(api_get REPO_URL || printf '%s' "$MANIFEST_URL")
    if [[ "$REPO_CHANGED" == "1" ]]; then
      info "Repository: würde ergänzt/aktiviert ($REPOSITORY_EFFECTIVE); dafür wäre ein Neustart nötig."
    else
      info "Repository: bereits eingerichtet ($REPOSITORY_EFFECTIVE)."
    fi

    local -a catalog_args=(--manifest-url "$REPOSITORY_EFFECTIVE")
    if [[ -n "$OPT_PLUGIN_VERSION" ]]; then catalog_args+=(--version "$OPT_PLUGIN_VERSION"); fi
    api_call catalog "${catalog_args[@]}"
    if [[ "$API_RC" -ne 0 ]]; then api_fail "Plugin-Katalog konnte nicht gelesen werden" 5; fi
    found=$(api_get FOUND || printf '0')
    if [[ "$found" == "1" ]]; then
      TARGET_VERSION=$(api_get VERSION || true)
      PACKAGE_NAME=$(api_get PACKAGE_NAME || true)
      info "Katalog: Smart X-Ray ${TARGET_VERSION} (targetAbi $(api_get TARGET_ABI || true)) verfügbar."
    else
      info "Katalog: Smart X-Ray derzeit nicht verfügbar (Grund: $(api_get REASON || true)); nach einem Neustart würde erneut geprüft."
    fi

    api_call plugins
    if [[ "$API_RC" -ne 0 ]]; then api_fail "Installierte Plugins konnten nicht gelesen werden" 5; fi
    INSTALLED=$(api_get INSTALLED || printf '0')
    INSTALLED_VERSION=$(api_get VERSION || true)
    INSTALLED_STATUS=$(api_get STATUS || true)
    if [[ -n "$TARGET_VERSION" ]]; then
      if [[ "$INSTALLED" == "1" && "$INSTALLED_VERSION" == "$TARGET_VERSION" && ( "$INSTALLED_STATUS" == "Active" || "$INSTALLED_STATUS" == "Restart" ) ]]; then
        plan_install="keine Neuinstallation (bereits ${INSTALLED_VERSION}, Status ${INSTALLED_STATUS})"
      elif [[ "$INSTALLED" == "1" && -z "$OPT_PLUGIN_VERSION" ]] && version_gt "$INSTALLED_VERSION" "$TARGET_VERSION"; then
        plan_install="kein Downgrade (installiert ${INSTALLED_VERSION} > Katalog ${TARGET_VERSION})"
      elif [[ "$INSTALLED" == "1" ]]; then
        plan_install="Installation/Aktualisierung ${INSTALLED_VERSION} -> ${TARGET_VERSION} geplant"
      else
        plan_install="Installation von ${TARGET_VERSION} geplant"
      fi
    else
      plan_install="Installation geplant, sobald das Paket im Katalog erscheint"
    fi
    info "Plugin: $plan_install."
    if [[ -n "$TARGET_VERSION" && -n "$PACKAGE_NAME" ]]; then
      TARGET_PLUGIN_DIR="${PLUGINS_DIR}/${PACKAGE_NAME}_${TARGET_VERSION}"
    fi
  else
    info "--skip-plugin: Repository/Plugin würden nicht verändert."
  fi

  if [[ "$SKIP_FACE" -eq 0 ]]; then
    local found_dir=0
    find_plugin_dir || found_dir=$?
    if [[ "$found_dir" -eq 0 ]]; then
      PLUGIN_DIR="$PLUGIN_DIR_FOUND"
      info "Gesichtserkennung: würde '$PLUGIN_DIR/face-worker/setup.sh' mit Ziel $FACE_HOME ausführen."
    else
      info "Gesichtserkennung: würde nach der Plugin-Installation '$TARGET_PLUGIN_DIR/face-worker/setup.sh' mit Ziel $FACE_HOME ausführen."
    fi
    if [[ -f "$DROPIN_FILE" ]] && [[ "$(trim "$(cat -- "$DROPIN_FILE")")" == "$(trim "$(dropin_content)")" ]]; then
      info "Drop-in: $DROPIN_FILE ist unverändert."
    else
      info "Drop-in: $DROPIN_FILE würde geschrieben (bestehende Datei zuvor gesichert)."
    fi
    local env_now=""
    env_now=$(current_env_value || true)
    if [[ "$env_now" == "$FACE_HOME" ]]; then
      info "SMARTXRAY_FACE_HOME ist bereits wirksam."
    else
      info "SMARTXRAY_FACE_HOME ist noch nicht wirksam; ein Neustart wäre erforderlich."
    fi
  else
    info "--skip-face: kein setup.sh, kein Drop-in, keine faceReady-Prüfung."
  fi

  finish_session
  tmdb_check
  step "Zusammenfassung (Trockenlauf)"
  info "Jellyfin: ${JELLYFIN_URL} (Version ${SERVER_VERSION:-unbekannt})"
  if [[ "$SKIP_PLUGIN" -eq 0 ]]; then
    if [[ "$REPO_CHANGED" == "1" ]]; then info "Repository: würde ergänzt/aktiviert."; else info "Repository: bereits eingerichtet."; fi
    info "Plugin: $plan_install"
    info "Alte Plugin-Ordner: würden nach Backup nach ${BACKUP_ROOT} verschoben (sofern vorhanden)."
  else
    info "Plugin: unverändert (--skip-plugin)."
  fi
  if [[ "$SKIP_FACE" -eq 0 ]]; then
    info "Face-Umgebung: setup.sh würde ausgeführt; Ziel $FACE_HOME."
    info "Drop-in: ${DROPIN_FILE}"
  else
    info "Gesichtserkennung: nicht eingerichtet (--skip-face)."
  fi
  info "Neustart: nur falls Änderungen an Repository/Plugin/Drop-in/Environment nötig sind."
  printf '\nNächste Schritte (nach einem realen Lauf): Dashboard → Plugins → Smart X-Ray → Bibliothek freigeben, lokale Gesichtserkennung aktivieren, speichern, Statistik aktualisieren. Die Gesichtserkennung wird vom Installer nicht aktiviert.\n\n'
  print_tmdb_result
}

finish_session() {
  logout_session
}

print_summary() {
  step "Zusammenfassung"
  info "Jellyfin: ${JELLYFIN_URL} (Version ${SERVER_VERSION:-unbekannt})"
  if [[ "$SKIP_PLUGIN" -eq 0 ]]; then
    if [[ "$REPO_CHANGED" == "1" ]]; then
      info "Plugin-Repository: ergänzt/aktiviert (${REPOSITORY_EFFECTIVE})"
    else
      info "Plugin-Repository: bereits eingerichtet"
    fi
    case "$PLUGIN_ACTION" in
      installed)
        if [[ "$INSTALLED_NOW" -eq 1 ]]; then
          info "Plugin: Smart X-Ray ${TARGET_VERSION} installiert/aktualisiert (Status nach Neustart: ${LAST_PLUGIN_STATUS:-geprüft})"
        fi
        ;;
      current) info "Plugin: Smart X-Ray ${INSTALLED_VERSION} war bereits installiert (Status: ${INSTALLED_STATUS})" ;;
      newer) info "Plugin: installierte Version ${INSTALLED_VERSION} beibehalten (neuer als Katalog)" ;;
      *) info "Plugin: keine Aktion" ;;
    esac
    if [[ "$STALE_MOVED" -eq 1 ]]; then
      info "Alte Plugin-Ordner: gesichert und aus dem Plugin-Verzeichnis entfernt"
    else
      info "Alte Plugin-Ordner: keine gefunden"
    fi
  else
    info "Plugin/Repository: unverändert (--skip-plugin)"
  fi
  if [[ "$SKIP_FACE" -eq 0 ]]; then
    info "Face-Umgebung: ${FACE_HOME} (venv + Modelle vorhanden)"
    if [[ "$PENDING_RESTART" -eq 0 ]]; then
      info "Systemd-Drop-in: ${DROPIN_FILE} ($(if [[ "$DROPIN_CHANGED" -eq 1 ]]; then printf 'geschrieben'; else printf 'unverändert'; fi))"
      info "SMARTXRAY_FACE_HOME: wirksam; faceReady=true; Worker-Smoke als '${SERVICE_USER}' erfolgreich"
    else
      info "Systemd-Drop-in: ${DROPIN_FILE} (geschrieben/geprüft); Aktivierung nach Neustart ausstehend"
    fi
  else
    info "Gesichtserkennung: nicht eingerichtet (--skip-face)"
  fi
  if [[ "$PENDING_RESTART" -eq 1 ]]; then
    info "Neustart: ausstehend (--no-restart)"
  elif [[ "$RESTART_COUNT" -gt 0 ]]; then
    info "Neustart: erfolgt (${RESTART_COUNT}x)"
  else
    info "Neustart: nicht erforderlich"
  fi
  if [[ -n "$BACKUP_DIR" ]]; then
    info "Backup: ${BACKUP_DIR} (alte Plugin-Ordner und ggf. ersetztes Drop-in)"
  fi

  cat <<EOF

Nächste Schritte (manuell, nicht automatisch durch den Installer):
  1. Jellyfin-Dashboard öffnen: Plugins → Smart X-Ray.
     Bibliothek freigeben, "Lokale Gesichtserkennung aktivieren" anhaken,
     Einstellungen speichern und "Statistik aktualisieren" wählen.
     Die Gesichtserkennung wurde absichtlich NICHT automatisch aktiviert.
     Für den ersten Test "Bei fehlenden Trickplay-Bildern FFmpeg verwenden"
     ausgeschaltet lassen; danach bei Bedarf "Minute prüfen" verwenden.
  2. Optional: X-Ray-Schaltfläche im Webplayer einbinden (separater Schritt,
     siehe docs/Web.md / INSTALL.md). Der Installer ändert Jellyfin Web nicht.
  3. Bei Problemen: sudo journalctl -u ${UNIT} -n 150 --no-pager
     und: systemctl show ${UNIT} -p Environment
     Gespeicherte Daten (Cache/DB) und Plugin-Einstellungen wurden nicht verändert.
EOF
  printf '\n'
  print_tmdb_result
}

# ---------------------------------------------------------------------------
# Entry point
# ---------------------------------------------------------------------------
main() {
  parse_args "$@"
  setup_paths
  # Check root before opening a log in /var/log so a non-root invocation gets
  # the clear "must run as root" message instead of a permission error.
  require_root
  init_logging
  info "Smart X-Ray Installer ${SCRIPT_VERSION} (native Ubuntu/Debian, systemd)"
  if [[ -n "$LOG_FILE" ]]; then info "Logdatei: $LOG_FILE"; fi
  acquire_lock
  setup_workdir
  preflight_os
  detect_service
  require_tools
  resolve_paths
  if [[ "$SKIP_FACE" -eq 0 ]]; then
    # Fail before touching the repository/plugin if another drop-in would
    # override SMARTXRAY_FACE_HOME. In --dry-run this only warns.
    check_dropin_conflicts "$DROPIN_DIR"
  fi
  ensure_python
  detect_url
  if [[ "$DRY_RUN" -eq 1 ]]; then
    run_dry_run
  else
    run_install
  fi
}

trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
trap 'on_err "$LINENO"' ERR

main "$@"
