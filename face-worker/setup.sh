#!/bin/sh
# Smart X-Ray: local face worker setup.
#
# Creates a private Python environment and downloads the two pinned OpenCV Zoo
# models into the target directory. It never calls a global pip and never
# changes the Jellyfin configuration or service environment.
set -eu
umask 022

fail() {
    printf 'Fehler: %s\n' "$*" >&2
    exit 1
}

say() {
    printf '%s\n' "$*"
}

usage() {
    cat <<'EOF'
Verwendung: bash face-worker/setup.sh [ZIELVERZEICHNIS]

Legt im Zielverzeichnis eine private Python-venv und die beiden geprüften
Modelle fuer die lokale Gesichtserkennung an. Standardziel: /opt/smart-xray/face

Umgebungsvariable:
  PYTHON   Python-Interpreter 3.10 bis 3.14 (Standard: python3)
EOF
}

case "${1:-}" in
    -h|--help)
        usage
        exit 0
        ;;
esac
[ "$#" -le 1 ] || { usage >&2; exit 2; }

target=${1:-/opt/smart-xray/face}
case "$target" in
    /*|[A-Za-z]:[\\/]*) ;;
    *) fail "Das Zielverzeichnis muss absolut sein: $target" ;;
esac

here=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd) || fail "Skriptverzeichnis nicht lesbar."
worker="$here/worker.py"
requirements="$here/requirements.txt"
[ -f "$worker" ] || fail "worker.py fehlt neben setup.sh: $here"
[ -f "$requirements" ] || fail "requirements.txt fehlt neben setup.sh: $here"

for tool in sha256sum mktemp wc chmod mv; do
    command -v "$tool" >/dev/null 2>&1 || fail "Erforderliches Werkzeug fehlt: $tool"
done

python=${PYTHON:-python3}
command -v "$python" >/dev/null 2>&1 \
    || fail "Python nicht gefunden: $python. Python 3.10-3.14 installieren oder PYTHON=/pfad/zu/python3 setzen."
"$python" -c 'import sys; sys.exit(0 if (3,10) <= sys.version_info[:2] <= (3,14) else 1)' \
    || fail "Nicht unterstuetzte Python-Version. Erforderlich ist Python 3.10 bis 3.14."
say "Python: $("$python" --version 2>&1)"

if [ -L "$target" ]; then
    fail "Das Zielverzeichnis darf kein symbolischer Link sein: $target"
fi
if [ -e "$target" ] && [ ! -d "$target" ]; then
    fail "Das Ziel ist vorhanden, aber kein Verzeichnis: $target"
fi
mkdir -p -- "$target" || fail "Zielverzeichnis kann nicht angelegt werden: $target"
[ -w "$target" ] || fail "Zielverzeichnis ist nicht beschreibbar: $target"
models="$target/models"
mkdir -p -- "$models" || fail "Modellverzeichnis kann nicht angelegt werden: $models"

venv="$target/venv"
if [ -e "$venv" ] && [ ! -d "$venv" ]; then
    fail "Der venv-Pfad ist vorhanden, aber kein Verzeichnis: $venv"
fi
venv_py=""
if [ -x "$venv/bin/python" ]; then
    venv_py="$venv/bin/python"
elif [ -x "$venv/Scripts/python.exe" ]; then
    venv_py="$venv/Scripts/python.exe"
fi
if [ -z "$venv_py" ]; then
    if [ -e "$venv" ]; then
        fail "Vorhandene venv ist unvollstaendig oder plattformfremd: $venv. Verzeichnis entfernen und erneut ausfuehren."
    fi
    say "Erstelle Python-venv in $venv ..."
    "$python" -m venv "$venv" \
        || fail "venv konnte nicht erstellt werden. Auf Ubuntu/Debian python3-venv installieren."
    if [ -x "$venv/bin/python" ]; then
        venv_py="$venv/bin/python"
    elif [ -x "$venv/Scripts/python.exe" ]; then
        venv_py="$venv/Scripts/python.exe"
    else
        fail "venv wurde erstellt, enthaelt aber keinen Python-Interpreter: $venv"
    fi
else
    say "Verwende vorhandene venv: $venv"
fi

if ! venv_version=$("$venv_py" -c 'import sys; print("%d.%d.%d" % sys.version_info[:3]); sys.exit(0 if (3,10) <= sys.version_info[:2] <= (3,14) else 1)' 2>/dev/null); then
    fail "Die vorhandene venv verwendet Python $venv_version und wird nicht unterstuetzt (erforderlich 3.10 bis 3.14)."
fi
say "venv-Python: $venv_version"

"$venv_py" -m pip --version >/dev/null 2>&1 \
    || fail "pip fehlt in der venv. Python-Installation mit venv/ensurepip pruefen und die venv neu anlegen."
say "Installiere gehashte Python-Abhaengigkeiten ..."
"$venv_py" -m pip install --disable-pip-version-check --no-input --require-hashes \
    --only-binary=:all: -r "$requirements" \
    || fail "Installation der Python-Abhaengigkeiten fehlgeschlagen (Netzwerk, Proxy oder Plattform pruefen)."
"$venv_py" -m pip check >/dev/null \
    || fail "Die Abhaengigkeiten der venv sind inkonsistent (pip check)."

tmp=""
cleanup() {
    if [ -n "$tmp" ] && [ -e "$tmp" ]; then
        rm -f -- "$tmp" || true
    fi
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

# The repository stores the ONNX files through Git LFS. GitHub's raw host
# returns a short pointer file, so these media URLs are required. The commit is
# pinned and both the exact byte count and SHA-256 are checked before moving a
# download into place. A mismatch never leaves a partial model behind.
zoo_commit=48b10fa505aeb51fbd127fc60a5c660040e823b7
zoo_base="https://media.githubusercontent.com/media/opencv/opencv_zoo/$zoo_commit/models"

download_model() {
    name=$1
    expected_hash=$2
    expected_bytes=$3
    url=$4
    destination="$models/$name"

    if [ -e "$destination" ] || [ -L "$destination" ]; then
        [ -f "$destination" ] && [ ! -L "$destination" ] \
            || fail "Modellpfad ist keine regulaere Datei: $destination"
        record=$(sha256sum -- "$destination") || fail "Pruefsumme konnte nicht berechnet werden: $destination"
        actual_hash=${record%% *}
        if [ "$actual_hash" = "$expected_hash" ]; then
            say "Modell vorhanden und verifiziert: $name"
            return 0
        fi
        fail "Vorhandenes Modell hat eine falsche Pruefsumme: $destination. Datei entfernen und erneut ausfuehren."
    fi

    tmp=$(mktemp "$models/.$name.XXXXXX") || fail "Temporaere Datei konnte nicht angelegt werden: $models"
    say "Lade Modell: $name ($expected_bytes Bytes) ..."
    if ! "$venv_py" - "$url" "$tmp" "$expected_bytes" <<'PY'
import shutil
import sys
import urllib.request

url, destination, expected = sys.argv[1], sys.argv[2], int(sys.argv[3])
request = urllib.request.Request(url, headers={"User-Agent": "SmartXRay-setup/0.2"})
with urllib.request.urlopen(request, timeout=60) as response:
    length = response.headers.get("Content-Length")
    if length is not None and int(length) != expected:
        raise SystemExit("unexpected Content-Length %s" % length)
    with open(destination, "wb") as output:
        shutil.copyfileobj(response, output)
PY
    then
        fail "Download fehlgeschlagen: $url (Netzwerk, Proxy, TLS oder GitHub-LFS pruefen)."
    fi

    record=$(sha256sum -- "$tmp") || fail "Pruefsumme konnte nicht berechnet werden: $tmp"
    actual_hash=${record%% *}
    size=$(wc -c < "$tmp" | tr -d ' ') || fail "Groesse des Downloads konnte nicht gelesen werden: $tmp"
    if [ "$size" != "$expected_bytes" ]; then
        fail "Unerwartete Groesse fuer $name: $size statt $expected_bytes Bytes (LFS-Zeiger oder Fehlerseite?). Download verworfen."
    fi
    if [ "$actual_hash" != "$expected_hash" ]; then
        fail "SHA-256 fuer $name stimmt nicht (erwartet $expected_hash, erhalten $actual_hash). Download verworfen."
    fi
    chmod 0644 -- "$tmp" || fail "Rechte fuer das Modell konnten nicht gesetzt werden: $tmp"
    mv -f -- "$tmp" "$destination" || fail "Modell konnte nicht abgelegt werden: $destination"
    tmp=""
    say "Modell verifiziert: $name"
}

download_model face_detection_yunet_2023mar.onnx \
    8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4 \
    232589 \
    "$zoo_base/face_detection_yunet/face_detection_yunet_2023mar.onnx"
download_model face_recognition_sface_2021dec.onnx \
    0ba9fbfa01b5270c96627c4ef784da859931e02f04419c829e83484087c34e79 \
    38696353 \
    "$zoo_base/face_recognition_sface/face_recognition_sface_2021dec.onnx"

say "Pruefe Modelle und Worker ..."
payload='{"portraits":[],"frames":[],"threshold":0.55,"margin":0.1}'
expected='{"ok":true,"referenceCount":0,"frames":[]}'
if ! response=$(printf '%s\n' "$payload" | "$venv_py" -I -B -u "$worker" \
    --models "$models" --threads 1 --memory-mb 512); then
    fail "Worker-Smoke-Test fehlgeschlagen. Python-/OpenCV-Installation und Modelle pruefen."
fi
[ "$response" = "$expected" ] \
    || fail "Worker-Smoke-Test lieferte eine unerwartete Antwort: $response"

say ""
say "Einrichtung abgeschlossen."
say "Ziel: $target"
say "Modelle: $models (SHA-256 geprueft)"
say ""
say "Naechste Schritte:"
platform=$(uname -s 2>/dev/null || printf unknown)
case "$platform" in
    MINGW*|MSYS*|CYGWIN*)
        win_target=$target
        case "$target" in
            [A-Za-z]:[\\/]*) ;;
            *)
                if command -v cygpath >/dev/null 2>&1; then
                    win_target=$(cygpath -w "$target")
                fi
                ;;
        esac
        say "  1. SMARTXRAY_FACE_HOME fuer den Jellyfin-Dienst setzen, z. B. als Administrator:"
        say "       setx /M SMARTXRAY_FACE_HOME \"$win_target\""
        say "  2. Den Jellyfin-Dienst neu starten."
        ;;
    *)
        say "  1. SMARTXRAY_FACE_HOME fuer den Jellyfin-Dienst setzen, z. B.:"
        say "       sudo systemctl edit jellyfin"
        say "     Im Abschnitt [Service] eintragen:"
        say "       Environment=\"SMARTXRAY_FACE_HOME=$target\""
        say "  2. Konfiguration und Dienst neu laden:"
        say "       sudo systemctl daemon-reload"
        say "       sudo systemctl restart jellyfin"
        ;;
esac
say "  3. Im Dashboard unter Plugins -> Smart X-Ray die lokale Gesichtserkennung"
say "     aktivieren, speichern und 'Statistik aktualisieren' waehlen."
say "  4. Einen Film oder eine Episode ohne Zeitachse pruefen; Details in docs/Gesichter.md."
