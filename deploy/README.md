[English](README.en.md) · **Deutsch** · [Zur Startseite](../README.de.md)

# Smart X-Ray 0.4.1.0 – Ein-Kommando-Installer (native Ubuntu/Debian, systemd)

**Status: Release-Kandidat 0.4.1.0, noch nicht veröffentlicht.** Das Installerskript ist gegenüber 0.4.0.0 unverändert; Paketname, Manifest und Tag beziehen sich auf den vorgesehenen Release-Stand. Ein Tag `v0.4.1.0` und ein Push sind nicht erfolgt.

`deploy/install.sh` installiert Smart X-Ray (Zielversion 0.4.1.0) auf einem **nativen**
Jellyfin-Server (Ubuntu/Debian, systemd) und richtet die optionale lokale
Gesichtserkennung ein. Das Skript ist gegenüber 0.3.0.0 unverändert und arbeitet
manifestbasiert:

1. Preflight: root, Debian/Ubuntu, systemd-Unit `jellyfin.service` vorhanden und
   aktiv, benötigte Werkzeuge, Python 3.10–3.14 mit venv/ensurepip (fehlende
   Pakete `python3`/`python3-venv` nur nach Bestätigung per apt), Jellyfin-URL
   (aus `network.xml`, sonst `http://127.0.0.1:8096`; Abfrage falls nicht
   erreichbar), Startup-Wizard abgeschlossen.
2. Admin-Anmeldung: **Der Benutzername wird sichtbar und das Passwort verdeckt
   (ohne Echo) interaktiv über `/dev/tty` gelesen**. Es gibt bewusst keine
   `--password`/`--api-key`/`--token`-Optionen. Der Login nutzt
   `POST /Users/AuthenticateByName` mit `MediaBrowser`-Header; das
   Sitzungstoken wird nur im Speicher gehalten und am Ende per
   `POST /Sessions/Logout` beendet.
3. Plugin-Repository: `GET /Repositories`, Ergänzen/Aktivieren der Manifest-URL
   `https://raw.githubusercontent.com/Sorogoro/SmartXRay/main/repository/manifest.json`
   (die **komplette** bestehende Liste bleibt erhalten), `POST /Repositories`
   nur bei Änderung. Danach ggf. ein Neustart, damit Jellyfin 12.4 die neue
   Quelle lädt; `GET /Packages`, Auswahl von **Smart X-Ray** anhand GUID
   `1ab62c65-6afb-488d-b0ba-72bba8a91f90` und kompatiblem `targetAbi`. Nach
   dem Release führt das Manifest **0.4.1.0 als aktuelle Version**;
   **0.4.0.0, 0.3.0.0 und 0.2.0.0 bleiben als ältere Versionen** erhalten. Der
   Installer wählt ohne `--plugin-version` die neueste kompatible Version aus
   dem Manifest. Solange der Kandidat nicht veröffentlicht ist, ist das die
   bisherige Version.
4. Installation über `POST /Packages/Installed/{name}?assemblyGuid=&version=&repositoryUrl=`
   (kein ZIP-Download durch das Skript, keine MD5-Prüfung im Skript – das
   erledigt Jellyfin). Danach werden alte Plugin-Ordner derselben GUID **nach
   Backup** aus `plugins/` verschoben, damit keine Doppelversion aktiv bleibt.
5. Gesichtserkennung: führt **`face-worker/setup.sh` aus dem installierten
   Plugin-Ordner** mit Ziel `/opt/smart-xray/face` aus (venv, gehashte Wheels,
   Modelle mit SHA-256, Worker-Smoke-Test). Es wird **nichts** aus `face-worker/`
   nach `/opt` kopiert; `worker.py` bleibt im Plugin-Ordner.
6. systemd: schreibt `/etc/systemd/system/jellyfin.service.d/smart-xray.conf`
   mit `Environment="SMARTXRAY_FACE_HOME=/opt/smart-xray/face"` (bestehende
   Datei wird gesichert, konkurrierende spätere Drop-ins werden erkannt),
   `daemon-reload`, Neustart, auf Bereitschaft warten.
7. Verifikation: `GET /Plugins` (Smart X-Ray **Active**, erwartete Version),
   `GET /SmartXRay/Admin` (`stats.faceReady == true`), Wirksamkeit von
   `SMARTXRAY_FACE_HOME` im Dienst, Lese-/Ausführrechte und ein echter
   Worker-Smoke-Test **als Dienstbenutzer** (`runuser -u jellyfin -- …`).
8. Read-only TMDb-Prüfung: liest ausschließlich
   `<PluginConfigurationsPath>/Jellyfin.Plugin.Tmdb.xml` und gibt am Ende nur
   `TMDb-API-Schlüssel gefunden: ja|nein` aus. Der Schlüsselwert und der
   Dateiinhalt werden **niemals** ausgegeben oder protokolliert; es wird nichts
   an der TMDb-Konfiguration geändert. Die TMDB-Anzeige und die optionale
   TMDB-Gesichtsreferenzquelle sind implementiert; der Installer setzt
   **keinen Schlüssel**, prüft keine `SMARTXRAY_TMDB_*`-Umgebungsvariablen
   (auch nicht `SMARTXRAY_TMDB_FACE_REFERENCES`) und aktiviert keine
   Referenzquelle.

**Gesichtserkennung, Referenzquellen und TMDB-Anzeige werden nicht automatisch
aktiviert.** Der Installer ändert keine Plugin-Einstellungen, keine
Bibliotheksfreigaben, keine Plugin-Datenbank und keinen Cache. Die Aktivierung
erfolgt danach manuell im Dashboard (siehe „Nächste Schritte“). Die
Datenbankmigration auf `face_reference_fetches`, `face_windows.ref_sources`,
`face_windows.diag` und `user_version=5` erledigt das Plugin beim Start; vor
einem Upgrade sichern.

## Installer herunterladen und ausführen

Der Tag `v0.4.1.0` ist für diesen Release-Kandidaten vorgesehen, aber noch
nicht veröffentlicht. Der Tag pinnt das Installerskript, nicht die
Paketversion: Manifest und ZIP werden aus `main` geladen; ohne
`--plugin-version` installiert der Installer die neueste kompatible Version.
Da das Skript unverändert ist, liefert der bisherige Tag `v0.4.0.0` bis zur
Veröffentlichung dieselbe Skriptfassung.

```bash
curl -fsSL -o /tmp/smartxray-install.sh \
  https://raw.githubusercontent.com/Sorogoro/SmartXRay/v0.4.1.0/deploy/install.sh
less /tmp/smartxray-install.sh
sudo bash /tmp/smartxray-install.sh --dry-run   # Trockenlauf (nur lesend)
sudo bash /tmp/smartxray-install.sh
```

Das Skript nicht direkt per Pipe an eine Shell übergeben. Für einen
reproduzierbaren Lauf `--plugin-version 0.4.1.0` setzen und die
ZIP-Prüfsumme prüfen. Ohne Root scheitert der Lauf mit Exit-Code 3. Der Installer ist als
**einzelne, in sich geschlossene Bash-Datei** gebaut (der Jellyfin-API-Helfer ist
als Python-Heredoc eingebettet); es müssen keine weiteren Dateien geladen
werden. `--help` zeigt alle Optionen.

## Voraussetzungen

- Ubuntu/Debian mit systemd, Jellyfin Server **12.4.x** nativ (Paket, Dienst
  `jellyfin.service`), abgeschlossener Startup-Wizard, Admin-Benutzer.
- Python 3.10–3.14 mit `python3-venv`/`ensurepip`; wird bei Bedarf nach
  Bestätigung per apt installiert (`--apt ask` Standard, `--apt yes`, `--apt no`).
  Ubuntu 22.04 (3.10) und 24.04 (3.12) passen; ältere Systeme mit Python <3.10
  werden abgelehnt.
- Netzwerk: der Jellyfin-Prozess muss `raw.githubusercontent.com` erreichen
  (Manifest + Plugin-ZIP); `setup.sh` lädt Wheels von PyPI und die Modelle von
  `media.githubusercontent.com` (ein Proxy aus der Aufrufumgebung wird
  respektiert; bei `sudo` ggf. `sudo -E` verwenden oder den Proxy in der
  Dienstumgebung setzen). Der Installer selbst spricht nur mit dem lokalen
  Jellyfin. Für die optionale TMDB-Anzeige muss der Jellyfin-Prozess zusätzlich
  `api.themoviedb.org` und `image.tmdb.org` erreichen; der Installer prüft das
  nicht und setzt weder TMDB-Schlüssel noch `SMARTXRAY_TMDB_FACE_REFERENCES`.
- Freier Platz für venv/Wheels/Modelle (Richtwert mindestens ~1 GiB), ca.
  512 MiB Worker-Budget im Betrieb (siehe `docs/Gesichter.md`).
- Ausreichende Rechte: root; der Jellyfin-Dienstbenutzer (Standard `jellyfin`)
  muss das Face-Ziel lesen/ausführen können.
- **Kein Docker**: Docker/Container werden erkannt und mit Anleitung abgelehnt
  (Exit-Code 3). Die Gesichtserkennung braucht dort ein abgeleitetes Image mit
  Python; ein Host-venv ist im Container nicht nutzbar, und
  `SMARTXRAY_FACE_HOME` erfordert ein Neuerstellen des Containers.

## Optionen

| Option | Bedeutung |
|---|---|
| `--dry-run` | Nur lesende Prüfungen und Planausgabe; kein apt, kein setup.sh, kein Drop-in, kein Neustart, kein Log-Schreiben (außer `--log-file`). Admin-Login wird für die API-Prüfungen benötigt. |
| `--jellyfin-url URL` | Basis-URL; Standard aus `<config>/network.xml` (`InternalHttpPort`) bzw. `http://127.0.0.1:8096`. `http://` nur für Loopback; sonst `https://`. |
| `--service-name NAME` | systemd-Dienstname (Standard `jellyfin`). |
| `--service-user NAME` | Dienstbenutzer; Standard aus `systemctl show -p User`, sonst `jellyfin`. |
| `--data-dir DIR` | Jellyfin-Datenordner; Standard `JELLYFIN_DATA_DIR` aus `/etc/default/jellyfin`, sonst `/var/lib/jellyfin`. Plugins: `<DIR>/plugins`. |
| `--config-dir DIR` | Jellyfin-Konfigordner; Standard `JELLYFIN_CONFIG_DIR` bzw. `/etc/jellyfin`. |
| `--face-home DIR` | Ziel für venv/Modelle (Standard `/opt/smart-xray/face`; absolut, keine Leer-/Sonderzeichen, kein Symlink). |
| `--python PATH` | Python 3.10–3.14 (Standard `python3`). |
| `--plugin-version VERSION` | Version fest vorgeben; Standard: neueste kompatible aus dem Repository (mit dem Release 0.4.1.0; 0.4.0.0, 0.3.0.0 und 0.2.0.0 bleiben als Historie im Manifest). |
| `--apt ask\|yes\|no` | Fehlende Pakete installieren: fragen (Standard), ja, nein. |
| `--yes` | Keine Rückfragen (apt bei Bedarf); das Admin-Passwort wird weiterhin über `/dev/tty` abgefragt. |
| `--skip-face` | Nur Plugin installieren; kein setup.sh, kein Drop-in, keine faceReady-/Smoke-Prüfung. |
| `--skip-plugin` | Repository/Plugin nicht anfassen; nur setup.sh/Drop-in/Neustart mit vorhandenem Plugin. |
| `--no-restart` | Kein Neustart; Änderungen werden erst nach manuellem Neustart wirksam, die Verifikation entfällt (Warnung). Fehlt die Repository-URL, bricht der Lauf vor jedem POST mit Exit 8 ab. |
| `--wait SECONDS` | Maximale Wartezeit auf Jellyfin-Bereitschaft nach einem Neustart (Standard 300; 30–3600). Bei großen Bibliotheken/Migrationen ggf. erhöhen. |
| `--log-file PATH` | Logdatei (Standard `/var/log/smart-xray-installer.log`, Modus 0640; im Trockenlauf nur auf expliziten Wunsch). |
| `--no-color` | Keine Farben. |
| `-h`, `--help`, `--version` | Hilfe / Version. |

`--password`, `--api-key` und `--token` werden **abgelehnt** (Exit-Code 2).

Exit-Codes: `0` ok · `2` Verwendung · `3` Vorprüfung/nicht unterstützt ·
`4` Authentifizierung · `5` Netzwerk/API · `6` Plugin · `7` Gesichtserkennung ·
`8` Neustart/Verifikation.

## Sicherheit und Datenschutz

- **Keine Zugangsdaten in Argumenten, Logs oder Dateien.** Benutzername und
  Passwort kommen ausschließlich interaktiv von `/dev/tty`; das Passwort wird
  ohne Echo gelesen (der Benutzername wird zur Kontrolle sichtbar eingegeben).
  Beide werden nur der jeweiligen Python-Hilfsprozess-Umgebung mitgegeben
  (nicht der Kommandozeile), nie geloggt und nie auf Platte geschrieben. Das
  Sitzungstoken wird nur im Speicher gehalten (kurzlebig als Umgebungsvariable
  des Hilfsprozesses für API-Aufrufe) und am Ende abgemeldet. `set -x` wird
  nicht verwendet; Fehlermeldungen enthalten keine Header/Bodies.
- **Trennung von Geheimnissen:** Der Log enthält nur Schritte, Versionen,
  Statuswerte und Pfade; Passwort, Token und TMDb-Schlüsselwert nie.
- **Transport:** HTTP nur für Loopback-Adressen; für entfernte Jellyfin-URLs
  ist HTTPS Pflicht (Zertifikatsprüfung aktiv, keine `--insecure`-Option).
- **Root:** Root-Prüfung; Drop-in 0644 (root), Backup-Verzeichnis 0700,
  Logdatei 0640, temporäres Arbeitsverzeichnis 0700, eingebetteter Helfer 0600.
  Es wird **kein** `chown -R` auf venv/Modelle oder Systempfade ausgeführt; nur
  bei Bedarf `chmod a+rx` auf das Face-Ziel und seinen direkten Elternordner.
- **TMDb:** Nur lesender Check auf ein nichtleeres `<TmdbApiKey>`-Element im
  Jellyfin-TMDb-Plugin-XML; `SMARTXRAY_TMDB_TOKEN`/`SMARTXRAY_TMDB_KEY` und
  `SMARTXRAY_TMDB_FACE_REFERENCES` werden nicht geprüft und nicht gesetzt.
  Keine Wertausgabe, kein Loggen der Datei, keine Änderung. Ausgabe
  ausschließlich `TMDb-API-Schlüssel gefunden: ja|nein`.
- **Daten:** Plugin-Datenbank/Cache (`<DataPath>/smart-xray`, einschließlich
  `tmdb_cache`, TMDB-Porträts, `references/` und `face_references`),
  Porträt-Cache und Plugin-XML werden weder verändert noch gelöscht. Alte
  Plugin-Ordner werden nur verschoben (Backup), nie gelöscht. Es gibt in v1
  kein automatisches Uninstall; Rückbau ist unten beschrieben.
- **Gesichtserkennung, Referenzquellen und TMDB-Anzeige werden nicht aktiviert**,
  keine Bibliotheksfreigabe gesetzt, keine Einstellungen der
  Plugin-Administration verändert (auch nicht per API).
- **Konfliktbehandlung:** Ein anderes Drop-in, das `SMARTXRAY_FACE_HOME` setzt
  und lexikografisch nach `smart-xray.conf` geladen wird, führt zum Abbruch
  (Exit 8), damit der Wert nicht unbemerkt überschrieben wird. Früher geladene
  Drop-ins und `/etc/default/jellyfin` werden gemeldet; das Installer-Drop-in
  gewinnt. Eine vorhandene `smart-xray.conf` mit anderem Inhalt wird vor dem
  Ersetzen gesichert.

## Idempotenz

- Repository: `GET /Repositories`, `POST` nur wenn die Manifest-URL fehlt oder
  deaktiviert ist; bestehende Einträge bleiben unverändert erhalten.
- Plugin: ist die Zielversion bereits `Active` oder `Restart`, wird nicht neu
  installiert. Eine neuere installierte Version wird ohne `--plugin-version`
  nicht heruntergestuft. Ein zweiter Lauf ermittelt die Version erneut aus dem
  Katalog und stellt die Idempotenz über Version/Status sicher.
- Drop-in: Inhalt wird verglichen; nur bei Abweichung wird (nach Backup)
  geschrieben und `daemon-reload` ausgeführt.
- Neustart: nur wenn Plugin installiert/aktiviert, Altordner verschoben oder
  `SMARTXRAY_FACE_HOME` noch nicht wirksam ist. Ein zweiter Lauf ohne
  Änderungen startet Jellyfin **nicht** neu.
- `setup.sh` wird bei jedem Lauf (ohne `--skip-face`) erneut ausgeführt; es ist
  projektseitig idempotent (Modelle werden per SHA-256 übersprungen, venv
  wiederverwendet, Wheels neu geprüft). Ein kaputtes vorhandenes venv/Modell
  wird von `setup.sh` abgelehnt (kein automatisches Löschen).
- Lock (`/run/lock/smartxray-installer.lock` via `flock -n`) verhindert
  parallele Läufe; `--dry-run` nimmt keinen Lock und schreibt nicht.

## Backup, Rückbau

- Backup-Verzeichnis: `/var/backups/smart-xray-installer/<UTC-Zeitstempel>.XXXXXX/`
  mit `plugins/<alter Ordner>` und ggf. `systemd/smart-xray.conf` (vorherige
  Datei). Der Pfad wird am Ende ausgegeben (nur wenn ein Backup entstand).
- Rückbau (manuell):
  1. Im Dashboard die Gesichtserkennung deaktivieren.
  2. `sudo rm /etc/systemd/system/jellyfin.service.d/smart-xray.conf`
     (nur diese vom Installer verwaltete Datei), `sudo systemctl daemon-reload`,
     `sudo systemctl restart jellyfin`.
  3. Alte Plugin-Ordner bei Bedarf aus dem Backup zurückspielen (vorherige
     Version), oder das Plugin im Dashboard deaktivieren/entfernen.
  4. `/opt/smart-xray/face` nur entfernen, wenn die Gesichtserkennung dauerhaft
     weg soll. Plugin-Datenbank und Korrekturen unter
     `<DataPath>/smart-xray` bleiben absichtlich erhalten.
- Kein automatisches Entfernen von Daten, Porträts oder Plugin-XML.

## Nächste Schritte nach der Installation (manuell)

1. Jellyfin-Dashboard → **Plugins → Smart X-Ray**: Bibliothek freigeben,
   **Lokale Gesichtserkennung aktivieren**, speichern, **Statistik aktualisieren**
   (bei Gesichtserkennung muss **Eingerichtet** erscheinen).
2. **Referenzquellen prüfen.** Im Bereich **Lokale Gesichtserkennung** ist
   **Jellyfin-Porträts und Altbestand als Referenzen verwenden** standardmäßig
   an. Die Herkunft ist nicht verifiziert; Jellyfin-Bilder und Altbestand
   können auch TMDB-Inhalt sein. Wer die Rechte nicht klären kann, wählt die
   Quelle ab und nutzt nur eigene Uploads. Im Werkzeugbereich zeigt
   **Gesichtsreferenzen** je Schauspieler Quellen, Rechte, Ablauf und fehlende
   Gründe. Eigene Bilder lassen sich dort nur mit Rechtebestätigung hochladen
   (JPEG/PNG/WebP, max. 8 MiB, höchstens 8 Referenzen pro Identität inklusive
   Jellyfin-/Altbestandskopien). Löschen ist für Operator- und TMDB-Referenzen
   möglich; Jellyfin-/Altbestandskopien sind schreibgeschützt und werden nur
   einmalig übernommen. Wird eine Quelle deaktiviert, entfernt der Start abgeschlossene Fenster
   mit Treffern, die auf ihr beruhen oder keine Herkunftsangabe besitzen; die
   Herkunft wird nur als Quellenlabel je Akteur gespeichert.
3. Zuerst **Bei fehlenden Trickplay-Bildern FFmpeg verwenden** ausgeschaltet
   lassen; für einen Test **Minute prüfen** oder Wiedergabe nutzen. Nach
   Referenzänderungen werden alle Gesichtsfenster verworfen; **Gesichtsergebnisse
   verwerfen** leert die Fenster, nicht die Referenzen. Trickplay-Kacheln mit
   Intervall über 12 s werden für die Bestätigung nicht verwendet; ohne FFmpeg
   kann ein solches Fenster ohne Treffer enden. Die Verwaltung fasst den
   Gesichtsabgleich zusammen und nennt Befund (z. B. „Treffer bestätigt“,
   „zu wenige verwertbare Beobachtungen“) sowie nutzbare Referenzbilder, damit
   fehlende Treffer nach Referenzqualität, Bildmaterial und Beleglage
   unterscheidbar sind.
4. Optional X-Ray-Schaltfläche im Webplayer einbinden – separater Schritt,
   siehe `docs/Web.md`; der Installer ändert Jellyfin Web nicht.
5. TMDB-Anzeige: standardmäßig aus. Der Installer setzt weder
   `SMARTXRAY_TMDB_TOKEN`/`SMARTXRAY_TMDB_KEY` noch einen Schlüssel im
   Jellyfin-TMDb-Plugin-XML und aktiviert die Funktion nicht; seine read-only
   Prüfung meldet nur, ob das XML bereits einen nichtleeren `TmdbApiKey`
   enthält. Schlüsselquelle nach [docs/TMDB.md](../docs/TMDB.md) setzen,
   Jellyfin bei Umgebungsvariablen neu starten, dann im Dashboard
   **TMDB-Besetzung und -Porträts ergänzen (nur Anzeige)** aktivieren und
   speichern. Die TMDB-API-Bedingungen (u. a. keine ML-/KI-Nutzung und keine
   Standardfreigabe dafür, Attribution, Cache-Grenze, kommerzielle Nutzung) trägt
   der Betreiber. Dashboard und Player zeigen die TMDB-Attribution; die
   dauerhaft sichtbare Attribution ist derzeit nur im Admin-Bereich umgesetzt.
   API-Clients, die TMDB-Daten anzeigen, müssen Logo und Pflichttext selbst
   dauerhaft sichtbar einbinden; das bleibt ein Risiko für Player und
   Drittclients.
6. **TMDB-Gesichtsreferenzen nur nach ausdrücklicher schriftlicher
   Sondervereinbarung.** Zusätzlich zur Anzeige kann TMDB als Referenzquelle
   genutzt werden, wenn eine ausdrückliche schriftliche Sondervereinbarung mit
   TMDB außerhalb der Standard-API-Bedingungen für den biometrischen Abgleich
   vorliegt. Die Software prüft sie nicht; die Umgebungsvariable ist nur
   Selbstauskunft. Dann `SMARTXRAY_TMDB_FACE_REFERENCES=1` in der
   Dienstumgebung setzen, Jellyfin neu starten, im Dashboard **TMDB-Porträts
   zusätzlich als Referenzen verwenden (Standard: aus)** aktivieren und im
   Bereich **Gesichtsreferenzen** **TMDB-Referenzen laden** wählen (max. 16
   Kandidaten je Aufruf, max. 6 Bilder je Person, 150 Tage; 60 s Gesamtbudget
   je Aufruf, 30 s je Person). Die Antwort nennt `contacted`, `waiting` und
   `retryAfterSeconds`; leere Galerien warten 24 h, unvollständige Downloads 1 h
   und werden danach aufgefahren. Ohne vollständige Voraussetzungen bleibt die
   Quelle wirkungslos (409, kein HTTP); der Installer setzt die Variable nicht.
   Bei Widerruf oder unklarer Herkunft müssen alle Referenzen samt Dateien und
   Sicherungen gelöscht werden, nicht nur `source='tmdb'`. Siehe
   [docs/Gesichter.md](../docs/Gesichter.md) und [docs/TMDB.md](../docs/TMDB.md).

## Fehlerbehebung

- `sudo journalctl -u jellyfin -n 150 --no-pager`, `systemctl status jellyfin`.
- `systemctl cat jellyfin` prüfen und die Wirkung von `SMARTXRAY_FACE_HOME` im Dashboard kontrollieren; keine vollständige Dienstumgebung mit Schlüsselwerten ausgeben.
- Rechte: `sudo -u jellyfin test -x /opt/smart-xray/face/venv/bin/python` und
  `test -r /opt/smart-xray/face/models/face_detection_yunet_2023mar.onnx`.
- Repository/Installation: Jellyfin 12.4 vorausgesetzt; der **Jellyfin-Prozess**
  (nicht nur die Shell) muss GitHub erreichen; bei Proxy `HTTPS_PROXY` für den
  Dienst setzen. Manifest-URL auf Gültigkeit prüfen.
- Wenn `faceReady` trotz erfolgreichem Lauf `false` ist: Drop-in/Dienst-Env
  prüfen, neu starten, `face-worker/setup.sh` aus dem installierten Plugin-Ordner
  erneut ausführen; Log auf Fehlerart prüfen (Worker-Inhalt wird bewusst nicht
  protokolliert).

## Tests

Siehe [`tests/installer/README.md`](../tests/installer/README.md). Kurz:

```bash
node tests/installer/run-all.mjs            # Syntax, Helper-Mock, E2E-Sandbox, realer Jellyfin-API-Test
node tests/installer/run-all.mjs --no-real  # ohne lokale Jellyfin-12.4-Instanz
```

Das Installer-Skript ist für 0.4.1.0 unverändert. Die genannten Testzahlen
stammen aus dem Lauf für 0.4.0.0; für den Release-Kandidaten 0.4.1.0 ist kein
erneuter Installer-Testlauf dokumentiert. Stand des Laufs **ohne echten
Jellyfin**: **8/8 Checks**, API-Helfer-Mock mit **160**
Prüfungen, Bash-Sandbox mit **473** Prüfungen und **5× `bash -n`**. Die Tests
umfassen Bash-Syntax, den eingebetteten API-Helfer gegen einen Mock, die
komplette Bash-Orchestrierung in einer Git-Bash-Sandbox mit gestubbten
Systembefehlen (u. a. Idempotenz, Dry-Run, falsches Passwort, Docker-Abbruch,
`--skip-face`, Drop-in-Konflikt, `--no-restart`-Abbruch vor
Repository-Änderung, ungültiges `--python`, TMDb-Nein/Ja ohne Wertausgabe).
**Ein realer Installer-Test gegen das Repository ist für 0.4.1.0 nicht
dokumentiert**; die Versionserwartung im realen Test wurde auf 0.4.1.0
umgestellt und setzt ein veröffentlichtes Repository-Paket voraus;
die Testbeschreibung und der letzte Lauf stehen in
[`tests/installer/README.md`](../tests/installer/README.md).

**Nicht getestet:** ein echter Ubuntu-/systemd-Lauf als root mit echtem
Jellyfin-Paket, echtem `setup.sh` (Wheel-/Modelldownload, venv unter Linux),
`runuser`/Rechteprüfung auf Linux, echter `systemctl`-Drop-in und Neustart.
Diese Grenzen sind in `tests/installer/README.md` aufgeführt und sollten für
künftige Veröffentlichungen auf einer Ubuntu-VM (22.04/24.04) nachgeholt werden.
Docker ist nicht Teil von v1.
