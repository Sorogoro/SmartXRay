[English](README.en.md) · **Deutsch** · [Zur Startseite](../README.de.md)

# Jellyfin-Plugin-Repository

Dieser Ordner stellt das Smart-X-Ray-Plugin als Jellyfin-Plugin-Repository bereit. Die eigentliche Quellcode-Entwicklung liegt im übrigen Repository; hier liegen die für Jellyfin 12.4 bereitgestellten Artefakte.

**Aktueller Stand:** **Release-Kandidat 0.4.1.0, noch nicht veröffentlicht.** `manifest.json`, `SHA256SUMS` und `SmartXRay-0.4.1.0.zip` wurden lokal gebaut; das lokale Manifest führt **0.4.1.0 als aktuelle Version**. Ein Tag `v0.4.1.0`, ein Push und eine Veröffentlichung sind zum Redaktionsschluss nicht erfolgt; **0.4.0.0, 0.3.0.0 und 0.2.0.0 bleiben als Historie** erhalten. Der bisherige Tag `v0.4.0.0` markiert den vorherigen Stand.

## In Jellyfin hinzufügen

1. Als Administrator im Jellyfin-Dashboard **Plugins → Repositories** öffnen.
2. Als Repository-URL eintragen:

   `https://raw.githubusercontent.com/Sorogoro/SmartXRay/main/repository/manifest.json`

3. Speichern und im Plugin-Katalog nach **Smart X-Ray** suchen.
4. Nach dem Push und Release **Smart X-Ray 0.4.1.0** installieren und Jellyfin anschließend neu starten, falls das Dashboard dazu auffordert. Bis dahin bietet der öffentliche Katalog die bisherige Version an; das lokale Manifest führt 0.4.1.0 bereits.

Die URL zeigt auf das Manifest dieses Repositorys. Ein Git-Repository-Link oder ein Commit-Link funktioniert in Jellyfin nicht; Jellyfin erwartet die JSON-Manifestdatei.

Hinweis: In Jellyfin 12.4 kann es nötig sein, den Server nach dem Hinzufügen oder Ändern der Repository-URL einmal neu zu starten, bevor der Plugin-Katalog die neue Quelle lädt. Nach der eigentlichen Plugin-Installation ist ein Neustart zum Aktivieren des Plugins erforderlich. Die Repository-Installation wurde mit einer frischen Jellyfin-12.4.0-Instanz für 0.4.0.0 geprüft (Manifest geladen, ZIP mit der MD5-Prüfsumme geprüft, entpackt und das Plugin nach dem Neustart als **Active** geladen). Für 0.4.1.0 wurden Paket, Manifest und Prüfsummen lokal gebaut; ein gesonderter finaler Katalogtest und eine Veröffentlichung sind nicht dokumentiert. Die konkreten Prüfsummen stehen in `manifest.json` und `SHA256SUMS`; diese Anleitung erfindet keine.

Das lokale Manifest führt **0.4.1.0 als aktuelle Version**; nach dem Push gilt das auch öffentlich. **0.4.0.0, 0.3.0.0 und 0.2.0.0 bleiben als ältere Versionen** erhalten. Jellyfin wählt anhand von Version und Ziel-ABI.

Die englischen Anleitungen liegen im Quell-Repository; das Plugin-ZIP enthält die deutschen Fassungen.

## Inhalt

- `manifest.json` – Jellyfin-Plugin-Katalog mit Plugin-ID, Versionen, Ziel-ABI `12.4.0.0`, Download-URLs und MD5-Prüfsummen. Das lokale Manifest führt **0.4.1.0** als aktuelle Version; 0.4.0.0, 0.3.0.0 und 0.2.0.0 sind die bisherigen Versionen. Veröffentlicht ist der Kandidat damit nicht.
- `SmartXRay-0.4.1.0.zip` – Paket des Release-Kandidaten (DLL, `meta.json`, Icon, Webplayer-Skript, Doku und Python-Worker); es wurde lokal gebaut und ist noch nicht veröffentlicht. Die DLL liegt für den Jellyfin-Installer direkt an der Archivwurzel.
- `SmartXRay-0.4.0.0.zip`, `SmartXRay-0.3.0.0.zip`, `SmartXRay-0.2.0.0.zip` – bisherige Versionen für die Historie, sofern im Manifest angeboten.
- `SHA256SUMS` – zusätzliche SHA-256-Prüfsummen für die hier liegenden Dateien.

Die Bildmarke liegt im Repository-Stamm in zwei Fassungen: `icon.png` (quadratisch, 1024 × 1024) und `logo.png` (16:9, 1024 × 576). `logo.png` wird in der GitHub-README, als Jellyfin-Bitmap im Paket und in `imageUrl` verwendet. Beide zeigen dasselbe Motiv; die 16:9-Fassung berücksichtigt den Zuschnitt, mit dem Jellyfin Plugin-Bilder darstellt.

**Gesichtserkennung.** Sie ist optional und standardmäßig aus. Das Plugin-Paket enthält den Worker und die Einrichtungsskripte, aber keine Python-Umgebung und keine Modelle. Seit 0.4.0.0 nutzt sie Referenzbilder aus mehreren Quellen: standardmäßig Jellyfin-Porträts und den Altbestand (Herkunft nicht verifiziert, abschaltbar), dazu Admin-Uploads mit Rechtebestätigung sowie – nur bei ausdrücklicher schriftlicher Sondervereinbarung außerhalb der Standard-API-Bedingungen und gesetztem `SMARTXRAY_TMDB_FACE_REFERENCES=1` – TMDB-Porträts; die Umgebungsvariable ist Selbstauskunft, die Software prüft die Vereinbarung nicht. Pro Identität werden bis zu 8 Referenzen gespeichert, pro Analyse bis zu 64 Referenzbilder von bis zu 64 Schauspielern genutzt. Seit 0.4.1.0 merkt sich der Dienst Abrufversuche je Person, rotiert leere Galerien aus der 16er-Auswahl, fährt Teilabrufe nach einem Cooldown auf und bereinigt abgelaufene TMDB-Referenzen beim Start und im Hintergrund. TMDB-Zusatzpersonen werden nur bei aktiver TMDB-Anzeige und vollständig offenem Face-Gate zu Kandidaten. Die Einrichtung steht in [docs/Gesichter.md](../docs/Gesichter.md) im Quellordner bzw. in `docs/Gesichter.md` im installierten Plugin-Ordner; die englische Fassung steht in [docs/Gesichter.en.md](../docs/Gesichter.en.md).

**TMDB.** Die optionale TMDB-Anzeige ist standardmäßig aus. Sie ergänzt ausschließlich Anzeige-Besetzung und Porträts, liefert keine Szenenzeiten und verwendet Anzeige-Porträts nie als Gesichtsreferenz. Die TMDB-Gesichtsreferenzquelle ist ein getrennter, standardmäßig ausgeschalteter Weg. Die TMDB-API-Bedingungen untersagen in §1.C die ML-/KI-Nutzung und sehen dafür keine Standardfreigabe vor; eine Nutzung ist nur bei ausdrücklicher schriftlicher Sondervereinbarung außerhalb der Standard-API-Bedingungen zulässig. Die Software prüft sie nicht; `SMARTXRAY_TMDB_FACE_REFERENCES=1` ist eine Selbstauskunft. §1.C untersagt auch Ableitungen; die Behandlung von Embeddings und Ausschnitten ist unklar. Indirekt über Jellyfin-Bilder, Altbestand oder Admin-Uploads gelangte TMDB-Inhalte erfassen die Gates nicht; das ist keine Umgehung, bleibt aber ein Rechterisiko. Bei Widerruf oder unklarer Herkunft sind alle Referenzen samt Dateien und Sicherungen zu löschen, nicht nur `source='tmdb'`. API-Clients, die TMDB-Daten anzeigen, müssen Logo und Pflichttext selbst dauerhaft sichtbar einbinden; die dauerhaft sichtbare Attribution ist derzeit nur im Admin-Bereich umgesetzt (Risiko). Der Betreiber benötigt einen eigenen Schlüssel und trägt Attributions- und Nutzungspflichten; Einzelheiten stehen in [docs/TMDB.md](../docs/TMDB.md) bzw. in `docs/TMDB.md` im installierten Plugin-Ordner und in der [englischen Fassung](../docs/TMDB.en.md). Das Dashboard führt unter **Quellen und Lizenzen** (Sources and licenses) das TMDB-Logo und den Pflichttext; bei TMDB-Inhalten zeigt der Player Logo und Pflichttext.

## Installer

Für native Ubuntu/Debian-Installationen mit systemd steht [`deploy/install.sh`](../deploy/install.sh) bereit. Der Installer ergänzt dieses Repository, installiert die aktuelle Version über die Jellyfin-API, richtet die optionale Gesichtserkennung ein und prüft den Dienst. Er aktiviert weder Gesichtserkennung noch Referenzquellen, setzt keinen TMDB-Schlüssel und setzt nicht `SMARTXRAY_TMDB_FACE_REFERENCES`.

Der Tag `v0.4.1.0` ist für diesen Release-Kandidaten vorgesehen, aber noch nicht veröffentlicht. Das Installerskript ist gegenüber 0.4.0.0 unverändert; bis zur Veröffentlichung des Tags ist die geprüfte Fassung aus dem Kandidaten-Quellstand oder dem bisherigen Tag `v0.4.0.0` verwendbar. Nach dem Release:

```bash
curl -fsSL -o /tmp/smartxray-install.sh \
  https://raw.githubusercontent.com/Sorogoro/SmartXRay/v0.4.1.0/deploy/install.sh
less /tmp/smartxray-install.sh
sudo bash /tmp/smartxray-install.sh --dry-run
sudo bash /tmp/smartxray-install.sh
```

Der Tag pinnt das Installerskript; die Plugin-Version kommt aus dem Manifest. Für einen Versions-Pin `--plugin-version 0.4.1.0` setzen. Optionen, Rückbau und Testgrenzen stehen in [`deploy/README.md`](../deploy/README.md). Der Installer ist gegenüber 0.3.0.0 unverändert und wählt ohne Pin die neueste kompatible Version aus dem Manifest. Er ist die Alternative zur manuellen Auswahl im Jellyfin-Plugin-Katalog; beide Wege installieren dasselbe Repository-Paket.

## Aktualisieren

Für eine neue Version:

1. Plugin-Release bauen und die feste Version in `Directory.Build.props` sowie die Plugin-DLL prüfen.
2. Ein neues Paket `SmartXRay-<Version>.zip` mit DLL, `meta.json`, `logo.png` und den Begleitdateien an der Archivwurzel erzeugen. Das `meta.json` muss Version und `targetAbi` passend enthalten.
3. Einen neuen Eintrag in `manifest.json` unter `versions` anlegen; `checksum` ist die MD5-Summe des ZIPs. Jellyfin unterstützt an dieser Stelle nur MD5. Ältere Einträge können als Historie erhalten bleiben; maßgeblich ist die aktuelle Version.
4. Paket, Manifest, Icon und Prüfsummen aktualisieren und gemeinsam committen.

Die MD5-Prüfsumme im Manifest ist die von Jellyfin erzwungene Integritätsprüfung. Die zusätzlichen SHA-256-Werte in `SHA256SUMS` dienen der unabhängigen Kontrolle.
