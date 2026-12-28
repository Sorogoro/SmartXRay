# Jellyfin-Plugin-Repository

Dieser Ordner stellt das Smart-X-Ray-Plugin als Jellyfin-Plugin-Repository bereit. Die eigentliche Quellcode-Entwicklung liegt im übrigen Repository; hier liegen nur die für Jellyfin 12.4 veröffentlichten Artefakte.

## In Jellyfin hinzufügen

1. Als Administrator im Jellyfin-Dashboard **Plugins → Repositories** öffnen.
2. Als Repository-URL eintragen:

   `https://raw.githubusercontent.com/Sorogoro/SmartXRay/main/repository/manifest.json`

3. Speichern und im Plugin-Katalog nach **Smart X-Ray** suchen.
4. **Smart X-Ray 0.2.0.0** installieren und Jellyfin anschließend neu starten, falls das Dashboard dazu auffordert.

Die URL zeigt auf das Manifest dieses Repositorys. Ein Git-Repository-Link oder ein Commit-Link funktioniert in Jellyfin nicht; Jellyfin erwartet die JSON-Manifestdatei.

Hinweis: In Jellyfin 12.4 kann es nötig sein, den Server nach dem Hinzufügen oder Ändern der Repository-URL einmal neu zu starten, bevor der Plugin-Katalog die neue Quelle lädt. Nach der eigentlichen Plugin-Installation ist ein Neustart zum Aktivieren des Plugins erforderlich. Die Installation wurde mit einer frischen Jellyfin-12.4.0-Instanz geprüft: Das Manifest wurde geladen, das ZIP mit der MD5-Prüfsumme geprüft, entpackt und das Plugin nach dem Neustart als **Smart X-Ray 0.2.0.0 · Active** geladen.

## Inhalt

- `manifest.json` – Jellyfin-Plugin-Katalog mit Plugin-ID, Version, Ziel-ABI `12.4.0.0`, Download-URL und MD5-Prüfsumme.
- `SmartXRay-0.2.0.0.zip` – installierbares Plugin-Paket mit DLL, `meta.json`, Icon, Webplayer-Skript, Doku und Python-Worker. Die DLL liegt für den Jellyfin-Installer direkt an der Archivwurzel.
- `SHA256SUMS` – zusätzliche SHA-256-Prüfsummen für die hier liegenden Dateien.

Die Bildmarke liegt im Repository-Stamm in zwei Fassungen: `icon.png` (quadratisch, 1024 × 1024) wird im GitHub-README angezeigt, `logo.png` (16:9, 1024 × 576) ist die Jellyfin-Bitmap im Paket und in `imageUrl`. Beide zeigen dasselbe Motiv; die 16:9-Fassung berücksichtigt den Zuschnitt, mit dem Jellyfin Plugin-Bilder darstellt.

Die Gesichtserkennung ist optional. Das Plugin-Paket enthält den Worker und die Einrichtungsskripte, aber keine Python-Umgebung und keine Modelle. Die Einrichtung steht in `docs/Gesichter.md` im installierten Plugin-Ordner bzw. im Quellordner des Repositorys.

## Aktualisieren

Für eine neue Version:

1. Plugin-Release bauen und die feste Version in `Directory.Build.props` sowie die Plugin-DLL prüfen.
2. Ein neues Paket `SmartXRay-<Version>.zip` mit DLL, `meta.json`, `logo.png` und den Begleitdateien an der Archivwurzel erzeugen. Das `meta.json` muss Version und `targetAbi` passend enthalten.
3. Einen neuen Eintrag in `manifest.json` unter `versions` anlegen; `checksum` ist die MD5-Summe des ZIPs. Jellyfin unterstützt an dieser Stelle nur MD5.
4. Paket, Manifest, Icon und Prüfsummen aktualisieren und gemeinsam committen.

Die MD5-Prüfsumme im Manifest ist die von Jellyfin erzwungene Integritätsprüfung. Die zusätzlichen SHA-256-Werte in `SHA256SUMS` dienen der unabhängigen Kontrolle.
