[English](Änderungsbericht-0.5.2.0.en.md) · **Deutsch** · [Zur Startseite](../README.de.md)

# Änderungsbericht Smart X-Ray 0.5.2.0

**Version:** 0.5.2.0 (Basis 0.5.1.0) · **Stand:** 28.12.2026 · **Status:** veröffentlicht

Dieser Bericht beschreibt die neue Position und die durchscheinende Glasoptik der Szenen-Anzeige im Player. Er ist eine technische Einordnung, **keine Rechtsberatung**.

> **Veröffentlichungsstand.** 0.5.2.0 ist auf `main` veröffentlicht und mit dem Tag `v0.5.2.0` markiert. Paket `SmartXRay-0.5.2.0.zip`, `manifest.json` und `SHA256SUMS` stehen im Repository-Verzeichnis bereit. Die konkreten MD5-/SHA-256-Werte stehen in `repository/manifest.json` und `repository/SHA256SUMS`, nicht in dieser Doku. **0.5.1.0, 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0 und 0.2.0.0 bleiben als Historie erhalten.**

## Kurzfassung

0.5.2.0 ist eine reine Oberflächenänderung am Player. Szenen-, Gesichts- und TMDB-Logik, API, Datenbank und Paketstruktur bleiben unverändert.

- **Sheet links unten.** Das Szenen-Sheet sitzt nicht mehr zentriert am unteren Rand, sondern links unten oberhalb der Steuerleiste. Es ist maximal 30 rem breit (zuvor 48 rem) und 40 vh hoch (zuvor 62 vh); auf schmalen Anzeigen bleibt es ein unteres Blatt über die volle Breite.
- **Kleiner und kompakter.** Die Karten sind 4,9–5,9 rem breit (zuvor 6,75–8,5 rem); Basis-Schrift, Innenabstände, Porträtflächen und die X-Ray-Liste im Sheet sind weiter verdichtet.
- **Durchscheinende Glasoptik.** Sheet und Hover-/Pin-Panel verwenden statt fast deckender dunkler Flächen einen halbtransparenten Verlauf mit `backdrop-filter` (Blur und leichte Sättigung). Die Karten haben keinen eigenen Kartenkörper mehr: Porträt, Name und Rolle stehen direkt auf der Glasfläche. Hover und aufgeklappte Karten erhalten nur eine dezente helle Fläche.
- **Lesbarkeit bleibt.** Ein dunkler Grundton, Blur und leichte Textschatten halten die Schrift auch über hellen Szenen lesbar. Die Tabs und die Schließen-Schaltfläche behalten mindestens 44 px Höhe; Fokusringe, Tastaturbedienung, horizontales Scrollen und `prefers-reduced-motion` bleiben erhalten.
- **TMDB-Attribution bleibt erhalten.** Das kompakte TMDB-Logo mit Info-Schaltfläche, der aufklappbare Pflichttext und der dauerhafte Hinweis in der Verwaltung unter **Quellen und Lizenzen** sind unverändert. Die transparente Optik entfernt keine Attribution.

## Ausgangslage

Die 0.5.1.0-Anzeige hatte das Szenen-Sheet zentriert unten platziert und die Karten bereits verkleinert. Die gewünschte Darstellung zeigt die Szenenanzeige jedoch am **linken unteren Rand** – dort, wo bei Prime Video die X-Ray-Einblendung erscheint – und deutlich kompakter sowie durchscheinend statt als solider dunkler Kasten.

Die Szenenanzeige wird bei geöffnetem Sheet weiterhin nur dann eingeblendet, wenn der Nutzer die OSD-Schaltfläche **Szene** wählt. Das Sheet ist wie bisher ein Overlay über dem Video und verändert keine Jellyfin-Web-Dateien.

## Änderungen im Einzelnen

### 1. Position und Größe

`src/Web/player.js` positioniert `#sxr-sheet` mit `left:max(.75rem,env(safe-area-inset-left))`, `right:auto` und `bottom:max(4.75rem,env(safe-area-inset-bottom))`. Dadurch liegt das Sheet links unten und oberhalb der OSD-Steuerleiste. Es ist auf `min(30rem,calc(100vw - 1.5rem))` verbreitert und auf `min(40vh,calc(100dvh - 5.75rem))` begrenzt. Die Kartenbreite ist `clamp(4.9rem,7.4vw,5.9rem)`; die Basis-Schriftgröße des Sheets beträgt `.82rem`.

Auf Anzeigen bis 34 rem Breite wird das Sheet weiterhin als unteres Blatt über die volle Breite dargestellt (maximal 70 vh hoch, Karten bis 6,1 rem). Bei sehr niedrigen Anzeigen greift die bestehende kompakte Variante mit kleineren Karten.

### 2. Durchscheinende Glasoptik

- `#sxr-sheet` nutzt `linear-gradient(140deg,rgba(10,16,24,.60),rgba(4,7,11,.38))` mit `backdrop-filter:blur(16px) saturate(1.25)` (samt `-webkit-`-Variante).
- `#sxr-panel` wurde auf denselben Stil mit `rgba(10,16,24,.62)` bis `rgba(4,7,11,.42)` angeglichen.
- `.sxr-card` hat `background:transparent` und keinen Rahmen mehr. Das Porträt (`.sxr-card-media`) behält abgerundete Ecken; Name, Rolle und Stimmen stehen ohne Kartenkasten auf der Glasfläche. Hover und `aria-expanded=true` zeigen eine schwache helle Fläche.
- `.sxr-card-detail` erhält nur eine dünne Trennlinie; die Kopfzeile, Kartentexte und die X-Ray-Liste bekommen zurückhaltende Textschatten für Kontrast auf hellen Bildinhalten.

Die Scroll-Snap-Karten, die Kapsel-Tabs, die Tastatursteuerung und die Fokusführung sind unverändert. Die Tabs und die Schließen-Schaltfläche bleiben mindestens 44 px hoch.

### 3. Tests

Die DOM-Tests prüfen zusätzlich die neue Verankerung links unten (ohne Zentrierung), den Abstand oberhalb der Steuerleiste, die Breite von 30 rem, die Höhe von 40 vh, die kleinere Kartenbreite, den transparenten Sheet- und Panel-Hintergrund, den Blur sowie den kartenlosen `.sxr-card`-Stil. Die Zahl der DOM-Tests bleibt 45.

## Tests und Nachweise

| Prüfung | Ergebnis |
|---|---|
| Webtests (jsdom) | **45/45 bestanden** |
| .NET-Gesamtsuite | **123/123 bestanden** (mit optionalen Fixtures) |
| Python-Face-Worker | **14/14 Offline-/Protokolltests bestanden** (unverändert; optionale Modellinferenztests nicht separat ausgeführt) |
| Installer-Prüfungen ohne echtes Jellyfin | **8/8 bestanden** (5× `bash -n`, 160 Helfer-Checks, 473 Sandbox-Checks; realer Jellyfin-Test nicht in diesem Lauf) |
| Solution-Build Release | **0 Fehler**, DLL-Version **0.5.2.0** |
| Visuelle Prüfung | Echtes CSS in Firefox mit 1600×900 über einem hellen Filmhintergrund: Sheet links unten oberhalb der Steuerleiste, durchscheinende Flächen, lesbare Texte; das X-Ray-Panel nutzt denselben Glasstil. Der aktualisierte Player wurde auf der produktiven Instanz im JS-Injector hinterlegt; ein erneuter Katalog-Installationslauf mit Serverneustart ist nicht dokumentiert. |

**Nicht geprüft / offen:**

- keine kalibrierte Genauigkeit für Gesichtserkennung, Masken oder Zwillinge;
- keine automatische Zuordnung maskierter Figuren aus Videobildern; die vorhandene Zeitachse von Spider-Man: Brand New Day führt Tom Holland an den untersuchten maskierten Stellen nicht;
- keine Änderung an Swiftfin, Jellyfin Android, Streamyfin, Wholphin oder Jellyfin Desktop;
- die durchscheinende Optik kann auf sehr hellen, unruhigen Szenen schwächer wirken als auf dunklen; Blur, dunkler Grundton und Textschatten mildern das, ersetzen aber keine individuelle Kontrastprüfung;
- keine rechtliche Prüfung der transparenten TMDB-Kennzeichnung; der Betreiber muss die Einhaltung der TMDB-Bedingungen für jeden eingesetzten Client prüfen.

## Veröffentlichung und Historie

Veröffentlicht mit Tag `v0.5.2.0`; Paket, Manifest und Prüfsummen liegen in [`repository/`](../repository/README.md). Die vorherigen Stände 0.5.1.0, 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0 und 0.2.0.0 bleiben im Manifest als Historie erhalten.
