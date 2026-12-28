[English](Änderungsbericht-0.5.1.0.en.md) · **Deutsch** · [Zur Startseite](../README.de.md)

# Änderungsbericht Smart X-Ray 0.5.1.0

**Version:** 0.5.1.0 (Basis 0.5.0.0) · **Stand:** 28.12.2026 · **Status:** veröffentlicht

Dieser Bericht beschreibt die kompakte Player-Darstellung und die kompakte TMDB-Attribution. Er ist eine technische Einordnung, **keine Rechtsberatung**. Rechte an Bildern, Stimmen, Metadaten und die datenschutzrechtliche Bewertung bleiben Aufgabe des Betreibers.

> **Veröffentlichungsstand.** 0.5.1.0 ist auf `main` veröffentlicht und mit dem Tag `v0.5.1.0` markiert. Paket `SmartXRay-0.5.1.0.zip`, `manifest.json` und `SHA256SUMS` stehen im Repository-Verzeichnis bereit. Die konkreten MD5-/SHA-256-Werte stehen in `repository/manifest.json` und `repository/SHA256SUMS`, nicht in dieser Doku. **0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0 und 0.2.0.0 bleiben als Historie erhalten.**

## Kurzfassung

0.5.1.0 ist eine Nachbesserung der Oberfläche. Die Szenen- und Gesichtserkennungslogik bleibt unverändert.

- **Kompakteres Player-Sheet.** Das Sheet **In dieser Szene** ist maximal 48 rem breit und 62 vh hoch (zuvor 66 rem und 78 vh). Die Karten sind mit 6,75–8,5 rem deutlich schmaler (zuvor bis 12,5 rem), Porträts, Abstände, Schrift und Kartenkörper sind entsprechend reduziert. Die Kapsel-Tabs und die Schließen-Schaltfläche behalten mindestens 44 px Höhe.
- **Kompacteres X-Ray-Panel.** Das Hover-/Pin-Panel ist 19 rem breit (zuvor 21,75 rem); Listenzeilen, Porträts und Textabstände sind kleiner. Die X-Ray-Liste im Sheet ist ebenfalls kompakter.
- **TMDB-Text kompakt.** Bei `tmdb: true` erscheint im Player nur noch das unveränderte TMDB-Logo mit einer Info-Schaltfläche. Der englische Pflichttext und der deutsche Hinweis sind über diese Schaltfläche aufklappbar. Der vollständige Pflichttext bleibt dauerhaft in der Verwaltung unter **Quellen und Lizenzen** sichtbar. Die Attribution wird nicht entfernt; die kompakte Darstellung ist keine rechtliche Freigabe.
- **Keine neuen Netzwerk- oder Analysewege.** Es werden keine zusätzlichen Daten abgerufen, gespeichert oder übertragen. Datenbank, Szenen, Gesichtserkennung, Referenzen und API-Verträge bleiben unverändert.

## Ausgangslage

Die Player-Erweiterung aus 0.5.0.0 zeigte das Sheet sehr breit und mit großen Karten; bei längerem TMDB-Hinweis nahm der Text im Panel und in der X-Ray-Liste mehrere Zeilen ein. Im laufenden Jellyfin-Betrieb mit einer importierten Szenen-Zeitachse fiel außerdem auf, dass das Sheet bzw. Panel an maskierten Aufnahmen keine szenengenaue Zuordnung anzeigte. Die Ursache dafür liegt nicht in der Größe der Oberfläche:

- Für **Spider-Man: Brand New Day** existiert eine importierte Szenen-Zeitachse. Sie enthält unter anderem Tom Holland mit der Charakter-ID `x0` und die Rolle „Peter Parker / Spider-Man“.
- Die Zeitachse ordnet an den geprüften maskierten Stellen (10:55, 11:36 und 12:33) keine Person zu; an anderen Stellen zeigt sie dagegen Szenen, zum Beispiel Jon Bernthal von 11:43 bis 11:45.
- Eine vorhandene Zeitachse hat Vorrang. Der lokale Gesichtsabgleich wird für diesen Titel deshalb nicht ausgeführt. Selbst ohne Zeitachse kann die Gesichtserkennung keinen Darsteller aus einem Kostüm oder einer Vollmaske ableiten; sie ist eine Gesichts- und Anwesenheitsschätzung. Die 0.5.0.0-Charaktererweiterung kann maskierte Zuordnungen anzeigen, wenn sie in den Szenendaten belegt sind. Sie erzeugt sie nicht aus einem Videobild.
- Die im Test vorübergehend auf 50 % gesenkte Mindestzuverlässigkeit brachte an der maskierten Stelle ebenfalls keine Zuordnung und wurde anschließend auf den Ausgangswert 85 % zurückgesetzt.

Eine automatische, verlässliche Zuordnung „Maske → Darsteller“ ist daher in 0.5.1.0 nicht enthalten. Dafür braucht es entweder eine Szenen-Zeitachse, die die maskierte Figur ausdrücklich führt, oder eine manuelle Zuordnung. Das ist eine fachliche Grenze, kein Darstellungsfehler der Oberfläche.

## Änderungen im Einzelnen

### 1. Player-Sheet und Panel

`src/Web/player.js` wurde in den CSS-Regeln für `#sxr-sheet`, `.sxr-cards`, `.sxr-card*`, `#sxr-panel` und die Listen angepasst. Die funktionale Logik (Laden, Tabs, Fokus, Hover, Tastatur, Race-Schutz) bleibt unverändert. Die Karten bleiben scroll-snap-fähig, die Touch-Ziele der Tabs und Schließen-Schaltflächen bleiben mindestens 44 px hoch, und die Jellyfin-Theme-Variablen mit ihren bisherigen Fallbacks bleiben erhalten.

### 2. TMDB-Attribution

Die Player-Kennzeichnung ist jetzt ein kompaktes `div.sxr-note.sxr-tmdb-note` mit Logo-Link und einer Info-Schaltfläche (`aria-expanded`, `aria-controls`). Die Detailtexte sind standardmäßig `hidden` und werden per Klick ein- und ausgeklappt. Die Verwaltung unter **Quellen und Lizenzen** bleibt unverändert und zeigt den vollständigen Pflichttext dauerhaft. Die Dokumentation in [TMDB.md](TMDB.md) und [Web.md](Web.md) beschreibt diese Darstellung und nennt ausdrücklich das verbleibende Attributionsrisiko für Player und Drittclients.

Bei der Browserprüfung nach der Installation fiel eine CSS-Spezifitätskollision auf: Die allgemeine Regel `#sxr-panel img` streckte das neue kleine TMDB-Logo auf die gesamte Panelgröße. Die spezifischere Regel für `.sxr-tmdb-logo` in Panel, Sheet und Host-Panel behebt das; eine zusätzliche DOM-Testzusicherung prüft diese Regel.

### 3. Tests

Die DOM-Tests prüfen die kompakte Größe des Sheets, die kleinere Kartenbreite und das kompaktere Panel. Die TMDB-Tests prüfen, dass die lange Meldung standardmäßig unsichtbar ist, die Info-Schaltfläche sie aufklappt, der Pflichttext mit `lang="en"` erhalten bleibt und die Kennzeichnung weiterhin nur bei `tmdb: true` erscheint. Die Zahl der DOM-Tests bleibt 45.

## Tests und Nachweise

| Prüfung | Ergebnis |
|---|---|
| Webtests (jsdom) | **45/45 bestanden** |
| .NET-Gesamtsuite | **123/123 bestanden** (mit optionalen Fixtures) |
| Python-Face-Worker | **14/14 Offline-/Protokolltests bestanden** (unverändert; optionale Modellinferenztests nicht separat ausgeführt) |
| Installer-Prüfungen ohne echtes Jellyfin | **8/8 bestanden** (5× `bash -n`, 160 Helfer-Checks, 473 Sandbox-Checks; realer Jellyfin-Test nicht in diesem Lauf) |
| Solution-Build Release | **0 Fehler** |
| Echter Browser | Das kompakte Sheet und das kompakte Panel wurden nach der Installation in Jellyfin Web 12.4 mit echtem Video geprüft; die TMDB-Kennzeichnung ist ohne Langtext sichtbar. Das Aufklapp-Verhalten ist durch die DOM-Tests abgesichert. |

**Nicht geprüft / offen:**

- keine kalibrierte Genauigkeit für Gesichtserkennung, Masken oder Zwillinge;
- keine automatische Zuordnung maskierter Figuren aus Videobildern; die vorhandene Zeitachse von Spider-Man: Brand New Day führt Tom Holland an den untersuchten maskierten Stellen nicht;
- keine Änderung an Swiftfin, Jellyfin Android, Streamyfin, Wholphin oder Jellyfin Desktop;
- keine rechtliche Prüfung der kompakten TMDB-Attribution; der Betreiber muss die Einhaltung der TMDB-Bedingungen für jeden eingesetzten Client prüfen.

## Veröffentlichung und Historie

Veröffentlicht mit Tag `v0.5.1.0`; Paket, Manifest und Prüfsummen liegen in [`repository/`](../repository/README.md). Die vorherigen Stände 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0 und 0.2.0.0 bleiben im Manifest als Historie erhalten.
