# Smart X-Ray 0.3.0.0 auf Ubuntu installieren

**Zielversion ist Jellyfin Server 12.4.0 mit Jellyfin Web 12.4 und .NET 10.** Für Jellyfin 10.11 ist das Paket ungeeignet. Das Plugin nutzt die vom Server mitgelieferten Bibliotheken für SQLite. Für die Installation ist kein SDK nötig. Die lokale Bildanalyse für den Szenenabgleich benötigt Jellyfins FFmpeg und ist standardmäßig aus. Die optionale lokale Gesichtserkennung benötigt einen getrennt eingerichteten Python-Worker mit OpenCV und zwei Modelldateien; sie ist ebenfalls standardmäßig aus. Die vollständige Einrichtung steht in [Gesichter.md](docs/Gesichter.md). Die optionale TMDB-Anzeige ist standardmäßig aus, benötigt einen serverseitigen Schlüssel und liefert nur Besetzung und Porträts; siehe [TMDB.md](docs/TMDB.md).

Die Schritte gelten für die [native Paketinstallation](https://jellyfin.org/docs/general/server/plugins/#manual) mit dem Benutzer `jellyfin` und dem Standardverzeichnis `/var/lib/jellyfin/plugins`. Bei einem abweichenden Datenverzeichnis den tatsächlich konfigurierten Pfad verwenden. Für die Installation einen Zeitpunkt ohne laufende Wiedergaben wählen.

## Ein-Kommando-Installer (native Ubuntu/Debian, systemd)

Für einen nativen Jellyfin-Server mit systemd kann [`deploy/install.sh`](deploy/install.sh) die Installation übernehmen. Der Installer ergänzt das Plugin-Repository, installiert oder aktualisiert Smart X-Ray über die Jellyfin-API, sichert alte Plugin-Ordner, richtet den Gesichts-Worker unter `/opt/smart-xray/face` ein, setzt `SMARTXRAY_FACE_HOME` per systemd-Drop-in, startet Jellyfin neu und prüft Status, Version, `faceReady` und einen Worker-Smoke-Test. Er aktiviert die Gesichtserkennung **nicht**, ändert keine Plugin-Einstellungen und setzt **keinen TMDB-Schlüssel**. Docker/Container werden abgelehnt.

Voraussetzungen, Optionen wie `--dry-run`, Rückbau und Testgrenzen stehen in [deploy/README.md](deploy/README.md). Der Installer liest den Admin-Benutzernamen sichtbar und das Passwort verdeckt (ohne Echo) über `/dev/tty`; es gibt keine Passwort-, Token- oder Schlüsselargumente.

Nach Veröffentlichung des Release-Tags `v0.3.0.0`:

```bash
curl -fsSL https://raw.githubusercontent.com/Sorogoro/SmartXRay/v0.3.0.0/deploy/install.sh | sudo bash
```

Die URL setzt den Tag `v0.3.0.0` voraus. Wer das Skript vor der Ausführung prüfen möchte, lädt es herunter, sieht es durch und startet zuerst `sudo bash /tmp/smartxray-install.sh --dry-run`; die Befehle stehen in [deploy/README.md](deploy/README.md#ein-befehl).

## Manuelle Installation aus dem Repository-Paket

Das aktuelle Paket `SmartXRay-0.3.0.0.zip` liegt im Jellyfin-Plugin-Repository neben `manifest.json`, `SHA256SUMS` und der bisherigen Version 0.2.0.0. Die Dateien liegen an der Archivwurzel; das ZIP enthält keinen übergeordneten Plugin-Ordner. Lade ZIP und `SHA256SUMS` aus dem Repository-Verzeichnis herunter und prüfe die SHA-256-Summe. Die MD5-Prüfsumme im Manifest verwendet Jellyfin bei der Installation über den Plugin-Katalog.

1. Serverversion über das Dashboard oder `dpkg-query -W jellyfin-server` prüfen. Das ZIP herunterladen und die SHA-256-Summe prüfen.
2. Als normaler Benutzer entpacken und den Inhalt in den Plugin-Ordner `Smart X-Ray_0.3.0.0` kopieren. Bei einem Update alte Plugin-Ordner vorher außerhalb von `plugins` sichern. Nur eine Kopie derselben Plugin-ID im Plugin-Verzeichnis belassen.
3. Jellyfin neu starten. Ab dem Neustart steht die Verwaltungsseite zur Verfügung.

```bash
(
  set -eu
  pkg=SmartXRay-0.3.0.0.zip
  grep -F "  $pkg" SHA256SUMS | sha256sum --check -
  staging=$(mktemp -d)
  unzip -q "$pkg" -d "$staging"
  test -f "$staging/Jellyfin.Plugin.SmartXRay.dll"
  plugin="Smart X-Ray_0.3.0.0"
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

Im Dashboard unter **Plugins → Smart X-Ray** den Status prüfen. Falls das Plugin fehlt, die Meldungen mit `sudo journalctl -u jellyfin -n 150 --no-pager` prüfen. Insbesondere auf die geladene Version, Schreibrechte des Dienstkontos für den Datenordner und doppelte Plugin-Ordner achten. Für ein Update von 0.2.0.0 alte Plugin-Ordner (z. B. `Smart X-Ray_0.2.0.0`) vor dem Neustart aus `plugins` entfernen oder außerhalb sichern. Die lokale Datenbank bleibt im Datenordner erhalten und wird beim Start additiv ergänzt (`face_windows` und `tmdb_cache`).

## Player und erster Test

Für das X-Ray-Panel ist ein separater Webschritt nötig. Entweder `src/Web/player.js` als `smart-xray.js` neben `index.html` einbinden wie in [Web.md](docs/Web.md#webplayer-unter-ubuntu-aktivieren) beschrieben, oder das Skript in der Instanz über den [JavaScript Injector](docs/Web.md#javascript-injector) laden. Der Jellyfin-Dienst selbst schreibt keine Dateien im Webverzeichnis. Nach einer Aktualisierung von Jellyfin Web oder von Smart X-Ray die Einbindung prüfen.

Das Plugin startet ohne Vollscan. Anfangs gelten alle Bibliotheken mit den jeweiligen Jellyfin-Rechten. Nebenliegende Szenendateien werden gelesen. **Externer Abruf, lokale Bildanalyse, lokale Gesichtserkennung und TMDB-Anzeige sind ausgeschaltet.** Bibliotheken, Quellen und Limits lassen sich in der Verwaltung einschränken. Den optionalen Szenenkatalog erst nach Festlegung der Datenfreigabe einrichten; die Anleitung steht in [Dienst.md](docs/Dienst.md).

Für einen Funktionstest lässt sich ein künstlicher 40-Sekunden-Clip mit stiller, deutsch markierter Tonspur erstellen. Die Beispielrollen sind vollständig fiktiv. Die Dateien in einen eigenen Testordner einer freigegebenen Filmbibliothek kopieren. Keine bestehende Videodatei überschreiben.

```bash
demo=$(mktemp -d)
/usr/lib/jellyfin-ffmpeg/ffmpeg -v error -f lavfi -i testsrc2=s=640x360:r=12:d=40 \
  -f lavfi -i anullsrc=d=40 -metadata:s:a:0 language=deu \
  -c:v libx264 -threads 1 -c:a aac "$demo/Film.mp4"
cp examples/Film.smartxray.json "$demo/Film.smartxray.json"
printf 'Beide Dateien in %s\n' "$demo"
```

Nach dem normalen Jellyfin-Bibliotheksscan den Clip im Webplayer öffnen. Den ersten asynchronen Import einige Sekunden abwarten. Bei 5 Sekunden ist Mira mit Original- und deutscher Synchronstimme sichtbar. Bei 10 Sekunden kommt Kai dazu. Bei 20 Sekunden steht „Allgemeine Besetzung“. Fehlen bei einem echten Film Belege für eine Szene, bleibt dieser Hinweis korrekt.

## Optionale Gesichtserkennung

Die lokale Gesichtserkennung ist unabhängig von Szenenimport, Bildabgleich und TMDB und wird nur für Titel ohne vorhandene Szenendaten verwendet. Sie ordnet bereits in Jellyfin geführte Darsteller anhand lokaler Porträts zu; unbekannte Personen werden nicht erkannt. TMDB-Porträts und -Credits werden nicht als Gesichtsreferenz verwendet.

Für die Einrichtung auf dem Server liegen `face-worker/setup.sh`, `face-worker/setup.ps1`, `face-worker/requirements.txt` und `face-worker/worker.py` im Installationsordner; `setup.sh` ist für Linux und `setup.ps1` für Windows vorgesehen. Das Skript richtet unter einem getrennten Zielverzeichnis eine Python-Umgebung samt geprüften Modellen ein; diese Dateien gehören nicht in das Plugin-Verzeichnis. Anschließend `SMARTXRAY_FACE_HOME` für den Jellyfin-Dienst setzen, im Dashboard die Bibliotheksfreigabe und **Lokale Gesichtserkennung aktivieren** wählen und die Einrichtung mit **Statistik aktualisieren** prüfen. Schritt-für-Schritt-Anleitung, Rechte, Datenschutz, Speicherbedarf und Rückbau: [Gesichter.md](docs/Gesichter.md).

Ohne eingerichtetes Hilfsprogramm meldet die Verwaltungsseite **Einrichtung fehlt**; das Plugin bleibt vollständig nutzbar. Die Gesichtserkennung startet keinen Bibliotheksscan. Sie prüft nur ein angefordertes 60-Sekunden-Fenster, bevorzugt vorhandene Trickplay-Bilder und nutzt Jellyfins FFmpeg nur bei ausdrücklich aktivierter Option und fehlenden oder unzureichenden Vorschauen.

## Optionale TMDB-Anzeige (nur Anzeige)

Die TMDB-Anzeige ergänzt für Filme und Episoden fehlende Personen und Porträts. Sie ist standardmäßig aus, liefert keine Szenenzeiten und keine Gesichtsreferenzen und wird nicht für die Gesichtserkennung verwendet. Die [TMDB-API-Bedingungen](https://www.themoviedb.org/api-terms-of-use) untersagen eine Nutzung im Zusammenhang mit ML/KI; außerdem gelten Attributionspflichten, eine Cache-Grenze von sechs Monaten und besondere Regeln für kommerzielle Nutzung. Einzelheiten: [TMDB.md](docs/TMDB.md).

Der Schlüssel wird in dieser Reihenfolge serverseitig aufgelöst:

1. Umgebungsvariable `SMARTXRAY_TMDB_TOKEN` (TMDB-v4-Bearer-Token),
2. Umgebungsvariable `SMARTXRAY_TMDB_KEY` (TMDB-v3-API-Schlüssel, 32 Hexzeichen),
3. Feld `TmdbApiKey` in `<PluginConfigurationsPath>/Jellyfin.Plugin.Tmdb.xml` (32 Hexzeichen).

Ein fest eingebauter Fallback-Schlüssel des Jellyfin-TMDB-Plugins wird nicht verwendet. Der Schlüssel erscheint nicht in den Plugin-Einstellungen, API-Antworten oder Logs. Der Installer setzt keinen Schlüssel; seine read-only Prüfung der Jellyfin-TMDB-XML ist kein Ersatz für die Konfiguration. Die TMDb-Konfigurationsseite in Jellyfin 12.4.0 bietet kein Schlüsselfeld; setze den Schlüssel in diesem Fall über `SMARTXRAY_TMDB_KEY` in der Dienstumgebung. Die konkreten Schritte stehen in [TMDB.md](docs/TMDB.md) im Abschnitt „Schlüssel auf einem nativen Ubuntu-/systemd-Server setzen“. Nach dem Setzen einer Umgebungsvariablen Jellyfin neu starten. Anschließend im Dashboard **TMDB-Besetzung und -Porträts ergänzen (nur Anzeige)** aktivieren, speichern und **Statistik aktualisieren**. Der Status zeigt **Aus**, **Bereit**, **Schlüssel fehlt** oder **ungültig**; **Bereit** ist kein Live-Test.

TMDB nutzt die vorhandenen Hintergrundjobs für geöffnete oder gespielte Titel; es gibt keinen Vollscan und keine eigene Warteschlange. Credits werden 30 Tage ohne neuen Abruf verwendet; bei Fehlern bleibt ein gültiger Stand bis zur harten Grenze von 180 Tagen nutzbar. 404/leere Antworten werden 24 Stunden negativ gespeichert, 401/403 sperren die Schlüsselquelle 24 Stunden. Cache und Porträts liegen unter `<DataPath>/smart-xray/` und gehören in die Sicherung. Details zu Fristen, Fehlern, Bildroute, Attribution und Rückbau stehen in [TMDB.md](docs/TMDB.md).

## Betrieb und Rückbau

- Der Cache liegt im Datenpfad des Servers unter `smart-xray/cache.db`, häufig `/var/lib/jellyfin/data/smart-xray/cache.db`. Das Verzeichnis enthält auch lokale Korrekturen, optionale Charakterbilder, optionale lokale Personenporträts für die Gesichtserkennung sowie den TMDB-Cache und TMDB-Porträts unter `smart-xray/tmdb/portraits/`. Es ist kein reines Wegwerfverzeichnis. Für ein konsistentes Backup bei gestopptem Server das gesamte Verzeichnis und die zugehörige Plugin-XML unter `plugins/configurations` sichern. Schreibrechte auf das Dienstkonto begrenzen.
- Für kleine Systeme zunächst einen Decoderthread, 256 MiB FFmpeg-Budget, 60 % aktive Zeit, CPU und aktivierte Stream-Drosselung wählen. Für die Gesichtserkennung sind standardmäßig 512 MiB Budget und eine Mindestähnlichkeit von 0,55 vorgesehen; während einer Wiedergabe läuft der Worker mit einem Thread. Bei GPU-Betrieb den Zugriff des Dienstkontos auf das freigegebene Gerät prüfen. Die Datenbank gehört auf ein lokales Dateisystem. Die Filmdateien dürfen schreibgeschützt sein.
- Zum Deaktivieren die Einstellungen im Dashboard ausschalten. Ausstehende Gesichtsfenster werden beim Abschalten der Gesichtserkennung verworfen; bereits gespeicherte Schätzungen werden bei deaktivierter Funktion nicht angezeigt. Die TMDB-Anzeige stoppt neue Abrufe und blendet Zusatzeinträge aus; der Cache bleibt bis zur Bereinigung oder manuellen Löschung erhalten. Die separate Python-Umgebung und die Modelle liegen außerhalb des Plugin- und Datenordners und müssen beim Rückbau zusätzlich entfernt werden. Zum Entfernen die Webeinbindung bzw. den Injector-Eintrag rückgängig machen, Jellyfin stoppen, den installierten Ordner aus `plugins` heraus verschieben und Jellyfin erneut starten. Daten und manuelle Korrekturen bleiben erhalten. Optional hinterlegte Token in der Dienstkonfiguration entfernen und beim Anbieter widerrufen.
- Der Installer sichert alte Plugin-Ordner vor dem Verschieben; sein Backup-Verzeichnis, die Rückbau-Schritte und die Optionen stehen in [deploy/README.md](deploy/README.md).

Der Server- und Webtest erfolgte unter Windows mit Jellyfin 12.4, Testmedien, synthetischen Gesichtsbildern und dem lokalen Worker. Die 30 TMDB-Tests verwenden einen Fake-HTTP-Handler; ein Live-Lauf gegen TMDB mit echtem Schlüssel ist nicht Teil der automatisierten Tests. Die Ubuntu-Kommandos sind für die native Paketstruktur geschrieben. Ein nativer Ubuntu-/systemd-Lauf des Installers, ein Hardwarebeschleunigungslauf und die Gesichtserkennung mit realen Filmen und kommerziellen Inhalten wurden nicht auf Genauigkeit geprüft. Weitere Testzahlen und -grenzen stehen in der [README](README.md#build-und-tests).
