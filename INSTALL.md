# Smart X-Ray 0.2.0 auf Ubuntu installieren

**Zielversion ist Jellyfin Server 12.4.0 mit Jellyfin Web 12.4 und .NET 10.** Für Jellyfin 10.11 ist das Paket ungeeignet. Das Plugin nutzt die vom Server mitgelieferten Bibliotheken für SQLite. Für die Installation ist kein SDK nötig. Die lokale Bildanalyse für den Szenenabgleich benötigt Jellyfins FFmpeg und ist standardmäßig aus. Die optionale lokale Gesichtserkennung benötigt einen getrennt eingerichteten Python-Worker mit OpenCV und zwei Modelldateien; sie ist ebenfalls standardmäßig aus. Die vollständige Einrichtung beschreibt [Gesichter.md](docs/Gesichter.md).

Die Schritte gelten für die [native Paketinstallation](https://jellyfin.org/docs/general/server/plugins/#manual) mit dem Benutzer `jellyfin` und dem Standardverzeichnis `/var/lib/jellyfin/plugins`. Bei einem abweichenden Datenverzeichnis den tatsächlich konfigurierten Pfad verwenden. Für die Installation einen Zeitpunkt ohne laufende Wiedergaben wählen.

## Server

1. Im Verzeichnis mit dem Installationsarchiv die Prüfsumme mit der mitgelieferten `SHA256SUMS` vergleichen. Für die Kontrolle der ZIP-Datei reicht die zugehörige Zeile. Serverversion über das Dashboard oder `dpkg-query -W jellyfin-server` prüfen. Das Archiv enthält genau einen Plugin-Ordner.
2. Als normaler Benutzer entpacken und den vollständigen Ordner installieren. Das Beispiel bricht bei einem bereits installierten Ziel ab. Bei einem Update die alte Plugin-Version vorher außerhalb des Plugin-Verzeichnisses sichern. Nur eine Kopie derselben Plugin-ID im Plugin-Verzeichnis belassen.
3. Jellyfin neu starten. Ab dem Neustart steht die Verwaltungsseite zur Verfügung.

```bash
(
  set -eu
  pkg=SmartXRay-0.2.0.0-jf12.4.zip
  grep -F "  $pkg" SHA256SUMS | sha256sum --check -
  staging=$(mktemp -d)
  unzip -q "$pkg" -d "$staging"
  plugin=SmartXRay_0.2.0.0
  target=/var/lib/jellyfin/plugins
  test -f "$staging/$plugin/Jellyfin.Plugin.SmartXRay.dll"
  sudo test ! -e "$target/$plugin"
  sudo cp -R "$staging/$plugin" "$target/"
  sudo chown -R jellyfin:jellyfin "$target/$plugin"
  sudo systemctl restart jellyfin
  sudo systemctl is-active jellyfin
  printf 'Entpacktes Paket für die Webinstallation in %s\n' "$staging/$plugin"
)
```

Im Dashboard unter **Plugins → Smart X-Ray** den Status prüfen. Falls das Plugin fehlt, die Meldungen mit `sudo journalctl -u jellyfin -n 150 --no-pager` prüfen. Insbesondere auf die geladene Version, Schreibrechte des Dienstkontos für den Datenordner und doppelte Plugin-Ordner achten. Für ein Update aus 0.1.0.0 den alten Ordner `SmartXRay_0.1.0.0` vor dem Neustart aus `plugins` entfernen oder außerhalb sichern; die lokale Datenbank bleibt im Datenordner erhalten und wird beim Start ergänzt.

## Player und erster Test

Für den Button ist [der separate Webschritt](docs/Web.md#webplayer-unter-ubuntu-aktivieren) nötig. Dazu in den ausgegebenen entpackten Ordner oder in das Stammverzeichnis der Quellen wechseln. Das Skript `src/Web/player.js` gehört zu beiden Archiven. Der Jellyfin-Dienst selbst schreibt keine Dateien im Webverzeichnis. Nach einer Aktualisierung von Jellyfin Web die Einbindung prüfen.

Das Plugin startet ohne Vollscan. Anfangs gelten alle Bibliotheken mit den jeweiligen Jellyfin-Rechten. Nebenliegende Szenendateien werden gelesen. **Externer Abruf, lokale Bildanalyse und lokale Gesichtserkennung sind ausgeschaltet.** Bibliotheken, Quellen und Limits lassen sich in der Verwaltung einschränken. Optionalen Szenenkatalog erst nach Festlegung der Datenfreigabe einrichten. Die Anleitung dafür befindet sich als `docs/Dienst.md` im Quellpaket.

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

Die lokale Gesichtserkennung ist unabhängig von Szenenimport und Bildabgleich und wird nur für Titel ohne vorhandene Szenendaten verwendet. Sie ordnet bereits in Jellyfin geführte Darsteller anhand lokaler Porträts zu; unbekannte Personen werden nicht erkannt. Für die Einrichtung auf dem Server liegen `face-worker/setup.sh`, `face-worker/setup.ps1`, `face-worker/requirements.txt` und `face-worker/worker.py` im Installationsordner; `setup.sh` ist für Linux und `setup.ps1` für Windows vorgesehen. Das Skript richtet unter einem getrennten Zielverzeichnis eine Python-Umgebung samt geprüften Modellen ein; diese Dateien gehören nicht in das Plugin-Verzeichnis. Anschließend `SMARTXRAY_FACE_HOME` für den Jellyfin-Dienst setzen, im Dashboard die Bibliotheksfreigabe und **Lokale Gesichtserkennung aktivieren** wählen und die Einrichtung mit **Statistik aktualisieren** prüfen. Schritt-für-Schritt-Anleitung, Rechte, Datenschutz, Speicherbedarf und Rückbau: [Gesichter.md](docs/Gesichter.md).

Ohne eingerichtetes Hilfsprogramm meldet die Verwaltungsseite **Einrichtung fehlt**; das Plugin bleibt vollständig nutzbar. Die Gesichtserkennung startet keinen Bibliotheksscan. Sie prüft nur ein angefordertes 60-Sekunden-Fenster, bevorzugt vorhandene Trickplay-Bilder und nutzt Jellyfins FFmpeg nur bei ausdrücklich aktivierter Option und fehlenden oder unzureichenden Vorschauen.

## Betrieb und Rückbau

- Der Cache liegt im Datenpfad des Servers unter `smart-xray/cache.db`, häufig `/var/lib/jellyfin/data/smart-xray/cache.db`. Das Verzeichnis enthält auch lokale Korrekturen, optionale Charakterbilder und optionale lokale Personenporträts. Es ist kein reines Wegwerfverzeichnis. Für ein konsistentes Backup bei gestopptem Server das gesamte Verzeichnis und die zugehörige Plugin-XML unter `plugins/configurations` sichern. Schreibrechte auf das Dienstkonto begrenzen.
- Für kleine Systeme zunächst einen Decoderthread, 256 MiB FFmpeg-Budget, 60 % aktive Zeit, CPU und aktivierte Stream-Drosselung wählen. Für die Gesichtserkennung sind standardmäßig 512 MiB Budget und eine Mindestähnlichkeit von 0,55 vorgesehen; während einer Wiedergabe läuft der Worker mit einem Thread. Bei GPU-Betrieb den Zugriff des Dienstkontos auf das freigegebene Gerät prüfen. Die Datenbank gehört auf ein lokales Dateisystem. Die Filmdateien dürfen schreibgeschützt sein.
- Zum Deaktivieren die Einstellungen im Dashboard ausschalten. Ausstehende Gesichtsfenster werden beim Abschalten der Gesichtserkennung verworfen; bereits gespeicherte Schätzungen werden bei deaktivierter Funktion nicht angezeigt. Die separate Python-Umgebung und die Modelle liegen außerhalb des Plugin- und Datenordners und müssen beim Rückbau zusätzlich entfernt werden. Zum Entfernen die Webeinbindung rückgängig machen, Jellyfin stoppen, den installierten Ordner aus `plugins` heraus verschieben und Jellyfin erneut starten. Daten und manuelle Korrekturen bleiben erhalten. Optional hinterlegte Token in der Dienstkonfiguration entfernen und beim Anbieter widerrufen.

Der Server- und Webtest erfolgte unter Windows mit Jellyfin 12.4, Testmedien, synthetischen Gesichtsbildern und dem lokalen Worker. Die Ubuntu-Kommandos sind für die native Paketstruktur geschrieben. Ein nativer Ubuntu- und GPU-Lauf steht noch aus. Die Gesichtserkennung mit realen Filmen und kommerziellen Inhalten wurde nicht auf Genauigkeit geprüft.
