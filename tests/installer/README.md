[English](README.en.md) · **Deutsch** · [Zur Startseite](../../README.de.md)

# Tests für `deploy/install.sh`

Diese Tests decken den Ein-Kommando-Installer für native Ubuntu/Debian-Server
(systemd) ab, soweit das ohne echte Ubuntu-VM/root möglich ist. Sie benötigen
**Node.js 20+** und **Git Bash** (Windows) bzw. `bash` (Linux/macOS). Für den
realen Jellyfin-Test zusätzlich die lokale Jellyfin-12.4-Instanz unter
`work/server/jellyfin/` und FFmpeg unter `work/ffmpeg/`.

## Ausführen

```bash
# Alles (Syntax + Helper-Mock + E2E-Sandbox + realer Jellyfin-API-Test)
node tests/installer/run-all.mjs

# Ohne reale Jellyfin-Instanz
node tests/installer/run-all.mjs --no-real

# Einzeln
node tests/installer/helper-mock.test.mjs
node tests/installer/e2e-sandbox.mjs
node tests/installer/api-real-jellyfin.mjs
```

Optionale Umgebungsvariablen:

| Variable | Bedeutung |
|---|---|
| `SXR_TEST_BASH` | Pfad zu bash (Default: Git-Bash unter Windows, sonst `bash`). |
| `SXR_TEST_PYTHON` | Python 3.10–3.14 mit `venv`/`ensurepip` (Default: `work/face-final-sh/venv/Scripts/python.exe` unter Windows, sonst `python3`). |
| `SXR_JELLYFIN_BIN` | Jellyfin-12.4-Binary (Default: `work/server/jellyfin/jellyfin.exe`). |
| `SXR_FFMPEG_BIN` | FFmpeg (Default: `work/ffmpeg/ffmpeg.exe`). |
| `SXR_SKIP_REAL_JELLYFIN=1` | Wie `--no-real`. |

Der reale Jellyfin-Test startet einen temporären Server in `os.tmpdir()`,
richtet einen Admin ein, lädt das Plugin über das öffentliche
Smart-X-Ray-Repository und beendet den Server wieder. Er braucht Netzwerk vom
Jellyfin-Prozess zu `raw.githubusercontent.com`. Fehlt das Binary, wird der Test
mit `REAL_JELLYFIN_TEST_SKIPPED` und Exit 0 übersprungen.

## Dateien

| Datei | Zweck |
|---|---|
| `helpers.mjs` | Pfad-/Python-/Bash-Erkennung, Extraktion des eingebetteten Python-Helfers (`SXR_PY_HELPER`-Heredoc), Mock-Start, Key-Value-Parser. |
| `mock_jellyfin.mjs` | Konfigurierbarer Mock der von `install.sh` genutzten Jellyfin-12.4-Endpunkte (`/System/Info/Public`, `/Users/AuthenticateByName`, `/Sessions/Logout`, `/Repositories`, `/Packages`, `/Packages/Installed/{name}`, `/Plugins`, `/SmartXRay/Admin`). Erstellt beim Install ein Plugin-Verzeichnis mit **fake** `face-worker/setup.sh`, die ein fake venv/Modelle anlegt und die erwartete Smoke-Antwort liefert. |
| `stubs/systemctl` | Bildet `cat`, `is-active`, `show -p User`, `show -p Environment`, `daemon-reload`, `restart` nach; `Environment` wird wie bei systemd erst nach einem `restart` wirksam (Snapshot in `effective-env`). |
| `stubs/runuser` | Führt `runuser -u USER -- CMD` ohne echten Benutzerwechsel aus und protokolliert den Aufruf. |
| `stubs/flock` | Lock-Stub (Sandbox-Tests laufen sequenziell). |
| `stubs/docker` | Liefert bei `docker ps` einen Jellyfin-Container, wenn `SXR_TEST_STATE/docker-running` existiert. |
| `helper-mock.test.mjs` | Testet den eingebetteten API-Helfer gegen den Mock (Login, Repository-Merge inkl. Erhalt bestehender Einträge, Deaktiviert-Reaktivierung, Trailing-Slash-URL, Zielversion/ABI, Dry-Run, Installations-Query, Status vor/nach Neustart, faceReady, Logout, Fehlerfälle). 160 Prüfungen. |
| `e2e-sandbox.mjs` | Führt `deploy/install.sh` komplett in einer Sandbox aus (Systempfade via `SXR_INSTALLER_TEST_ROOT`, TTY-Fixture via `SXR_INSTALLER_TTY`, gestubbte Systembefehle, Mock-Jellyfin). Prüft u. a.: Repository-Merge, Installationsanfrage, Ausführung des installierten `setup.sh`, Drop-in-Inhalt, zwei Neustarts beim Erstlauf, `faceReady`/Worker-Smoke als Dienstbenutzer, Altordner-Backup, Passwort-/Token-Leaks, Logrechte, Idempotenz beim zweiten Lauf (kein POST, kein Neustart, kein neues Backup), Trockenlauf ohne Schreibtests, TMDb ja/nein ohne Wertausgabe, falsches Passwort (Exit 4), Docker-Abbruch (Exit 3), `--skip-face`, Drop-in-Konflikt (Exit 8, vor jedem API-Aufruf), `--no-restart` mit fehlender Repository-URL (Exit 8, ohne POST), ungültiges `--python` (Exit 3), `--help`/`--version`, die Ablehnung von `--password`/`--api-key` sowie dass der Installer **keine** Einstellungen per API ändert (kein POST an `/SmartXRay` oder `/Plugins/...`). 473 Prüfungen. |
| `api-real-jellyfin.mjs` | Startet echtes Jellyfin 12.4, richtet den Admin ein und ruft den **eingebetteten Helfer** direkt auf: `public-info`, Login (falsch/richtig), `ensure-repo` (inkl. Erhalt von „Jellyfin Stable“, zweiter Aufruf ohne Änderung), Neustart, `catalog`, `install`, Warten auf `plugins/Smart X-Ray_0.5.2.0` mit `face-worker/setup.sh`, Neustart, `plugins` (Active 0.5.2.0), `admin` (faceReady=false ohne Face-Umgebung), Logout. 75 Prüfungen. Die Versionserwartung wurde für 0.5.2.0 angepasst; der Lauf ohne echtes Jellyfin war für 0.5.2.0 erfolgreich (8/8). Ein Lauf gegen eine echte Jellyfin-Instanz mit veröffentlichtem 0.5.2.0-Repository-Paket ist nicht dokumentiert. |
| `run-all.mjs` | Führt alles sequenziell aus und fasst zusammen. |

## Was die Sandbox-Tests genau absichern

- **Orchestrierung in Bash:** Argumente, Root-/Test-Erkennung, Lock, Temp-Handling,
  Konfigurations-/URL-Erkennung aus `/etc/default/jellyfin` + `network.xml`,
  Python-Erkennung, TTY-Eingabe (eine geöffnete Datei, sequenzielle Zeilen),
  API-Aufrufe über den eingebetteten Helfer, Fehlerbehandlung/Exit-Codes,
  Drop-in-Vergleich/Backup/`daemon-reload`, Neustartlogik, Verifikation,
  TMDb-Check, Zusammenfassung.
- **Idempotenz:** Zweiter Lauf installiert nicht neu, schreibt kein Drop-in um,
  startet nicht neu, legt kein Backup an; `setup.sh` darf erneut laufen.
- **Sicherheit:** Passwort und Session-Token tauchen weder in stdout/stderr
  noch im Log noch in irgendeiner Datei der Sandbox auf; das TMDb-Schlüssel-
  Geheimnis bleibt ausschließlich in seiner Fixture-XML und erscheint nur als
  ja/nein; `--password`/`--api-key` werden abgelehnt und nicht echoed.
- **Trockenlauf:** Keine POSTs an `/Repositories` oder `/Packages/Installed`,
  kein Neustart, kein Backup, Drop-in und TMDb-XML unverändert, Standard-Log
  wird nicht geschrieben.
- **Abbruchfälle:** falsches Passwort (4), Docker (3), fehlende/ungültige
  Argumente (2).

Der Mock prüft keine echten ZIP-Inhalte und keine MD5-Werte; die Installation
wird als HTTP-Anfrage mit `assemblyGuid`, `version`, `repositoryUrl` und
URL-codiertem Namen geprüft. Das echte Jellyfin übernimmt Download, MD5-Prüfung
und Entpacken (im realen Test nachgewiesen).

## Testgrenzen (bewusst offen)

Diese Umgebung ist Windows mit Git Bash. **Nicht** ausgeführt bzw. nicht
abgedeckt:

1. **Echter Ubuntu-/systemd-Lauf als root:** `systemctl cat/is-active/show/restart`,
   `daemon-reload`, `runuser`, echte Drop-in-Wirkung und echter Dienstneustart
   sind gestubbt. Ein Lauf auf Ubuntu 22.04 und 24.04 mit dem echten
   `jellyfin-server`-Paket steht aus.
2. **Echtes `face-worker/setup.sh` unter Linux:** Wheel-Installation,
   Modell-Downloads (SHA-256) und venv-Erstellung mit dem echten Skript wurden
   hier nicht durchlaufen; die Sandbox nutzt ein fake `setup.sh`, der reale
   API-Test installiert zwar das echte Paket, führt `setup.sh` aber nicht aus
   (der Testhost hat keine Linux-venv). Der reale Jellyfin-Test bestätigt nur,
   dass `face-worker/setup.sh` im installierten Paket vorhanden ist.
3. **Rechteprüfung/Worker-Smoke als `jellyfin`:** `runuser` ist gestubbt; die
   echten Rechte (root-erzeugtes venv, 0755/0644, `runuser -u jellyfin`) und
   der echte OpenCV-Import/Modell-Smoke unter Linux sind nicht geprüft.
4. **Konfliktfälle mit echten Drop-ins/`/etc/default/jellyfin`:** Die Logik ist
   implementiert, aber nur die Standardfälle (leeres Drop-in-Verzeichnis,
   vorhandenes gleichlautendes Drop-in, TMDb-XML) sind getestet.
5. **`--skip-plugin`, `--no-restart`, `--plugin-version` (Downgrade/Pin),
   Neuinstallation einer vorhandenen manuellen Plugin-Version, Konflikt-Drop-in,
   abgebrochener Lauf (SIGINT), parallele Läufe** sind nicht als eigene
   Szenarien getestet (teils codeseitig vorhanden).
6. **ShellCheck/shfmt** waren in dieser Umgebung nicht installiert; geprüft
   wurde `bash -n` für Installer und Stubs.
7. **Docker:** Nur der Abbruch mit Anleitung ist getestet; der Docker-Weg
   (abgeleitetes Image) ist nicht Teil von v1.
8. **Echte `runuser`-/`sudo`-Umgebung:** `sudo`-Fallback nicht getestet.

Für künftige Veröffentlichungen sollten die Punkte 1–3 auf einer Ubuntu-VM
(22.04/24.04) nachgeholt und die Ergebnisse in `deploy/README.md`/`INSTALL.md`
ergänzt werden.

## Hinweise für Anpassungen

- Der eingebettete Python-Helfer steht in `deploy/install.sh` zwischen
  `cat >"$dest" <<'SXR_PY_HELPER'` und der Zeile `SXR_PY_HELPER`. Der Marker
  darf nicht umbenannt werden, sonst schlägt die Extraktion in `helpers.mjs` fehl.
- Die Test-only-Umgebungsvariablen `SXR_INSTALLER_TEST_ROOT` und
  `SXR_INSTALLER_TTY` sind ausschließlich für diese Tests gedacht. Ohne
  `SXR_INSTALLER_TEST_ROOT` verlangt der Installer root und verwendet die echten
  Systempfade; `SXR_INSTALLER_TTY` wird nur im Testmodus beachtet.
- Neue API-Felder: Der Helfer liest JSON-Felder tolerant über beide
  Schreibweisen (`field()`); der Mock soll die reale Jellyfin-12.4-Form
  abbilden (Standardobjekte PascalCase, `PackageInfo`/`VersionInfo`
  kleingeschrieben, Plugin-`/SmartXRay/Admin` camelCase).
