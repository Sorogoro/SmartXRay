<p align="right"><a href="README.md">English</a> · <strong>Deutsch</strong></p>

<p align="center"><img src="logo.png" alt="Smart X-Ray Logo" width="330"></p>

# Smart X-Ray

Smart X-Ray ist ein eigenständiges, frühes Jellyfin-Plugin, das Besetzung, Rollen und belegte Stimmen für die aktuelle Szene anzeigt. Es arbeitet bedarfsgesteuert, ohne vollständigen Bibliotheksscan.

> **Veröffentlichungsstand.** **0.5.4.0** ist auf `main` veröffentlicht, mit Tag `v0.5.4.0` markiert und über das Plugin-Repository verfügbar. Das Paket enthält den In-Szene-Player-Tab, das erweiterte Charakter-/Stimmenmodell sowie die Behandlung maskierter Charaktere und Zwillinge; 0.5.2.0 verankert das Szenen-Sheet links unten und gibt Sheet, Karten und X-Ray-Panel eine durchscheinende Glasoptik; 0.5.3.0 behebt, dass Scrollen in den X-Ray-Listen die Videolautstärke ändern konnte; 0.5.4.0 hebt das Sheet weiter über die Steuerleiste (8 rem statt 4,75 rem). Siehe [Änderungsbericht 0.5.4.0](docs/Änderungsbericht-0.5.4.0.md) und [Anleitung zu In-Szene, Charakteren und Stimmen](docs/Szenen.md).

## Funktionen

- **Bedarfsgesteuerte Szenendaten.** Bestehende Zeitachsen aus Importen, Begleitdateien oder einem optionalen Katalog werden zuerst genutzt; andernfalls prüft der lokale Gesichtsabgleich ein 60-Sekunden-Fenster.
- **Lokal und sparsam.** Trickplay-Bilder werden bevorzugt; FFmpeg-Stichproben sind optional.
- **X-Ray-Panel.** Besetzung, Rollen und belegte Stimmen zur aktiven Tonspur; keine Spracherkennung.
- **In-Szene-Tab (0.5.0.0).** Ein im Player-Stil gehaltenes Sheet ergänzt den Tab **In dieser Szene** (englisch: *In scene*) mit horizontalen Darstellerkarten und einer X-Ray-Liste daneben. Das bisherige Hover- und Pin-Panel bleibt erhalten. Nur der HTML5-Player von Jellyfin Web 12.4 ist integriert und getestet.
- **Kompakte, durchscheinende Anzeige (0.5.2.0).** Das Szenen-Sheet liegt jetzt links unten über der Steuerleiste, ist 30 rem breit und maximal 40 vh hoch; die Karten sind mit 4,9–5,9 rem deutlich kleiner. Sheet, Karten und X-Ray-Panel nutzen statt solider dunkler Flächen eine transparente Glasoptik mit Blur; der Pflichttext bleibt aufklappbar und dauerhaft in der Verwaltung sichtbar.
- **Scrollen ohne Lautstärkewechsel (0.5.3.0).** Mausrad-Ereignisse über der X-Ray-Liste, dem Szenen-Sheet, dem Hover-Panel und dem Host-Panel bleiben in der Oberfläche. Die Listen scrollen weiterhin nativ; die Videolautstärke ändert sich dabei nicht mehr.
- **Mehr Abstand über der Steuerleiste (0.5.4.0).** Das Szenen-Sheet bleibt links, liegt aber 8 rem über dem unteren Rand (zuvor 4,75 rem), damit es nicht in die Steuerleiste oder den unteren Bildbereich hineinragt. Breite, Karten, Glasoptik und TMDB-Kennzeichnung bleiben unverändert.
- **Charakterbezogene Besetzung (0.5.0.0).** Charakter-IDs, Aliasse, mehrere Rollen pro Darsteller, mehrere Darsteller pro Rolle und ausdrückliche Zwilling-Gruppen. Maskierte/kostümierte Zuordnungen gelten ohne ausdrückliche Bestätigung als Schätzung.
- **Mehr Stimmdaten (0.5.0.0).** Mehrere Original- und Synchronstimmen pro Rolle und Sprache werden passend zur aktiven Tonspur angezeigt. Fehlende Sprecher bleiben leer; keine Stimme wird geraten oder automatisch abgerufen.
- **Optionale Metadaten.** TMDB ergänzt fehlende Besetzung, Rollen und Porträts nur zur Anzeige.

<p align="center"><img src="docs/player.png" alt="X-Ray-Panel mit synthetischen Testdaten" width="800"></p>

## Unterstützte Apps

Das Plugin bietet eine Server-API und ein Jellyfin-Web-Playerskript (`src/Web/player.js`); nativen Client-Code enthält es nicht.

| App | Status | Hinweise |
| --- | --- | --- |
| Jellyfin Web 12.4 | Unterstützt, getestet | Benötigt `player.js`; Hover öffnet das Panel, Klick heftet es an. Version 0.5.0.0 ergänzt OSD-Schaltfläche und Player-Sheet mit Kapsel-Tabs; 0.5.1.0 verdichtet Sheet und Panel; 0.5.2.0 verankert das Sheet links unten und macht Sheet und Panel durchscheinend; 0.5.3.0 kapselt Wheel-Ereignisse, damit Listen-Scrollen die Lautstärke nicht ändert; 0.5.4.0 hebt das Sheet weiter über die Steuerleiste. Der Standard-Player von 12.4 hat keine Info-/Chapters-/Queue-Tab-Leiste. |
| Jellyfin Android | Ungetestet; nicht integriert | Standard ist der native ExoPlayer; der Modus „Web player“ mit HTML5 ist nur eine Option. Native und externe Player erhalten keine X-Ray-Einblendung und bräuchten App-Code. |
| Swiftfin | Nicht integriert | Der SwiftUI-Player besitzt bereits Supplement-Tabs **Info / Chapters / Queue**. Ein zusätzlicher Tab „In scene“ wäre eine Änderung an Swiftfin (PR/Fork), keine Server-Plugin-Injektion. Ungetestet. |
| Streamyfin | Nicht integriert | Der React-Native-Player nutzt getrennte Overlays/Sheets, nicht diese Tab-Leiste. Braucht eine eigene App-Implementierung. |
| Wholphin | Nicht integriert | Android-TV-App mit getrennten Chapters- und Queue-Overlays; keine Integration und kein Test in diesem Repository. |
| Jellyfin Desktop (früher Jellyfin Media Player) | Ungetestet; nicht integriert | Qt WebEngine plus libmpv. Der MPV-Pfad bietet kein HTML5-`<video>`; das aktuelle Web-Skript greift dort nicht. |
| Weitere TV-, Desktop-, Cast- und Drittanbieter-Apps | Nicht integriert; keine zugesicherte Unterstützung | Eigene Oberflächen können die authentifizierte API mit Medien-ID, Position und Tonspur nutzen. |

Getestet ist nur Jellyfin Web 12.4. Die Trias Info/Chapters/Queue ist nur bei Swiftfin belegt; keiner der geprüften Upstream-Clients enthält bereits einen Tab „In scene“. Siehe [Webplayer und Clients](docs/Web.md) und [In-Szene-Integration](docs/Szenen.md).

## Installation

Vorausgesetzt werden Jellyfin Server **12.4.0** mit .NET 10 und Jellyfin Web **12.4**; Jellyfin 10.11 wird nicht unterstützt. Aktuelles veröffentlichtes Paket: **0.5.4.0**; siehe [Änderungsbericht 0.5.4.0](docs/Änderungsbericht-0.5.4.0.md). **0.5.3.0, 0.5.2.0, 0.5.1.0, 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0 und 0.2.0.0 bleiben als Historie verfügbar.**

1. Im Jellyfin-Dashboard **Plugins → Repositories** öffnen, diese URL eintragen und speichern:

   ```text
   https://raw.githubusercontent.com/Sorogoro/SmartXRay/main/repository/manifest.json
   ```

2. Den Plugin-Katalog öffnen, **Smart X-Ray 0.5.4.0** (oder die neueste im Repository angebotene Version) installieren und Jellyfin neu starten. Falls die neue Quelle nicht erscheint, nach dem Hinzufügen neu starten.
3. **Plugins → Smart X-Ray** öffnen, die Bibliotheken prüfen (standardmäßig sind alle enthalten), Funktionen aktivieren und speichern. Externer Abruf, lokale Bildanalyse, Gesichtsabgleich und TMDB sind anfangs aus.
4. Das Panel in Jellyfin Web einbinden: `src/Web/player.js` aus dem installierten Plugin-Verzeichnis als `smart-xray.js` in das Jellyfin-Web-Verzeichnis kopieren und `<script defer src="smart-xray.js"></script>` vor `</body>` einfügen; alternativ über den separaten JavaScript Injector laden. Das Plugin verändert Jellyfin Web nicht selbst.
5. Die optionale Gesichtserkennung braucht eine getrennt eingerichtete Python-Umgebung und Modelle; das Paket enthält die Worker-Skripte, aber keine Python-Umgebung und keine Modelle. Siehe [Gesichtserkennung](docs/Gesichter.md).

Die Plugin-Oberfläche ist derzeit auf Deutsch. Die Anleitungen nennen die Beschriftungen auf Deutsch; die englischen Fassungen ergänzen englische Erläuterungen.

Manuelle Installation und Upgrades: [INSTALL.md](INSTALL.md). Optionaler Installer für natives Ubuntu/Debian: [deploy/README.md](deploy/README.md); herunterladen und prüfen, zuerst `--dry-run` ausführen und niemals per Pipe an eine Shell übergeben. Er lehnt Docker ab, richtet den Gesichts-Worker ein und aktiviert keine Gesichtserkennung und keine TMDB-Funktionen.

## Wie es funktioniert

1. **Szenendaten zuerst.** Bestehende Zeitachsen aus Importen, `.smartxray.json`-Begleitdateien oder einem optionalen Katalog werden zuerst genutzt; importierte Inhalte sind nicht verifiziert.
2. **Lokale Analyse nur bei Bedarf.** Ohne Szenendaten prüft der Gesichtsabgleich ein angefordertes 60-Sekunden-Fenster, ausgelöst durch Wiedergabeereignisse oder **Minute prüfen** in der Verwaltung. Titel mit Szenendaten werden übersprungen; ein Bibliotheksscan läuft nicht.
3. **Trickplay zuerst.** Vorhandene Trickplay-Bilder werden genutzt; neue Vorschauen entstehen nicht. Ein Treffer braucht zwei Beobachtungen im Abstand von 0,5–12 s; Kachelintervalle über 12 s werden deshalb übersprungen. FFmpeg-Stichproben sind optional, wenn Vorschauen fehlen oder unzureichend sind.
4. **Schätzungen.** Gesichtstreffer sind als **Geschätzt** markiert und in der API `estimated: true`; Werte sind Kosinus-Ähnlichkeiten, keine Wahrscheinlichkeiten, und die Genauigkeit bei kommerziellen Inhalten ist nicht belegt. Nur Besetzungskandidaten werden benannt; Gesichter in den Stichproben werden verarbeitet.
5. **Optionale TMDB.** TMDB ergänzt fehlende Besetzung, Rollen und Porträts nur zur Anzeige; es liefert keine Szenenzeiten oder Stimmen. TMDB-Gesichtsreferenzen sind getrennt und optional.
6. **Stimmen folgen der Tonspur.** Original- und Synchronstimmen erscheinen zur aktiven Tonspur, wenn sie in importierten Szenendaten dokumentiert oder manuell erfasst wurden. Mehrere Sprecher pro Rolle und Sprache bleiben erhalten. Smart X-Ray erkennt keine Sprecher und leitet keine Stimmen aus Gesichtern, Rollen oder TMDB ab; es ruft auch keine Stimmdatenbank automatisch ab. Ohne gemeldete Sprache erscheint keine Synchronstimme.
7. **Charaktere, Masken und Zwillinge (0.5.0.0).** Importierte `characters` und Felder der Rollen unterscheiden Charaktere, Darsteller und Zwillinge, ohne ähnliche Gesichter zusammenzuführen. Ein Kostüm oder eine Maske beweist keinen Darsteller; eine unbestätigte maskierte Zuordnung wird als `assignmentCertainty: "estimated"` ausgeliefert. Ein Gesichtstreffer darf keine einzelne Rolle erzwingen, wenn ein Darsteller mehreren unterschiedlichen Charakteren zugeordnet ist.

## Datenschutz, Grenzen und Rechte

Werte sind Ähnlichkeiten, keine Wahrscheinlichkeiten; die Treffergenauigkeit bei kommerziellen Inhalten ist nicht belegt. Referenzbilder sind personenbezogene Daten, möglicherweise biometrische Daten besonderer Kategorien. Jellyfin- und Altbestandsporträts sind standardmäßig Referenzquellen mit nicht verifizierter Herkunft; das Öffnen eines Titels in der Verwaltung kann sie abrufen und kopieren, auch wenn der Gesichtsabgleich aus ist. Uploads erfordern eine Rechtebestätigung. Referenzbilder, geprüfte Fenster und Treffer werden gespeichert; Fenster laufen nicht automatisch ab. Die TMDB-Anzeige ist standardmäßig aus und benötigt einen serverseitigen Schlüssel. Die [Bedingungen](https://www.themoviedb.org/api-terms-of-use) untersagen ML-/KI-Nutzung einschließlich Training und sehen dafür keine Standardfreigabe vor. TMDB-Gesichtsreferenzen sind optional und nur bei ausdrücklicher schriftlicher Sondervereinbarung außerhalb der Standard-API-Bedingungen zulässig; die Software prüft sie nicht, und `SMARTXRAY_TMDB_FACE_REFERENCES=1` ist nur eine Selbstauskunft. TMDB-Porträts können auch indirekt über Jellyfin-Bilder, den Altbestand oder Admin-Uploads in den lokalen Abgleich gelangen; die Gates erfassen diesen Weg nicht. TMDB-Referenzen laufen nach 150 Tagen ab und werden beim Start und im Hintergrund entfernt; werden dabei Referenzen entfernt, werden alle abgeschlossenen Gesichtsfenster verworfen. TMDB-Zusatzpersonen werden nur bei aktiver TMDB-Anzeige und vollständig offenem Face-Gate zu Kandidaten; beim Abschalten der Anzeige werden abgeschlossene Fenster mit `tm-`-Treffern verworfen.

Die Charakter- und Stimmerweiterung in 0.5.0.0 führt keinen Bibliotheksscan und keine neue ausgehende Übertragung ein. Videos, Charakterbilder, Gesichtsreferenzen und Embeddings bleiben lokal. Charakterbilder sind Anzeigebilder, keine biometrischen Referenzen, und werden nicht automatisch an die Gesichtserkennung übergeben. Synchron-/Originalsprecher und alternative Charakternamen müssen aus zulässigen, dokumentierten Importen oder manuellen Zuordnungen stammen; das Plugin prüft diese Angaben nicht und füllt fehlende Sprecher nicht durch Raten. Eine Zwilling-Marge von 0,15 ist eine Sicherheitsregel für lokale Schätzungen, keine Garantie für korrekte Zwilling-Erkennung.

## Dokumentation

Jede Anleitung hat oben einen Sprachwechsel.

| Bereich | Anleitungen |
| --- | --- |
| Einrichtung | [Manuelle Installation](INSTALL.md) · [Installer für Ubuntu/Debian](deploy/README.md) · [Plugin-Repository](repository/README.md) |
| Clients und Nutzung | [In-Szene-Tab, Charaktere und Stimmen](docs/Szenen.md) · [Webplayer und Clients](docs/Web.md) · [Gesichtserkennung](docs/Gesichter.md) · [TMDB](docs/TMDB.md) · [Andere Schnittfassungen](docs/Analyse.md) · [Szenenkatalog](docs/Dienst.md) |
| Referenz | [API](docs/API.md) · [Architektur](docs/Architektur.md) · [Messwerte](docs/Benchmarks.md) · [Vergleich](docs/Vergleich.md) |
| Projekt | [Quellanalyse](docs/Bestand.md) · [Änderungsbericht 0.5.4.0](docs/Änderungsbericht-0.5.4.0.md) · [Änderungsbericht 0.5.3.0](docs/Änderungsbericht-0.5.3.0.md) · [Änderungsbericht 0.5.2.0](docs/Änderungsbericht-0.5.2.0.md) · [Änderungsbericht 0.5.1.0](docs/Änderungsbericht-0.5.1.0.md) · [Änderungsbericht 0.5.0.0](docs/Änderungsbericht-0.5.0.0.md) · [Änderungsbericht 0.4.1.0](docs/Änderungsbericht-0.4.1.0.md) · [Änderungsbericht 0.4.0.0](docs/Änderungsbericht-0.4.0.0.md) · [Installer-Tests](tests/installer/README.md) |

## Lizenz und Herkunft

Copyright © 2026 Smart-X-Ray-Mitwirkende. Code und eigene Grafiken stehen unter GPL-3.0-only; siehe [LICENSE](LICENSE). Gesichtsmodelle: YuNet (MIT), SFace (Apache-2.0) aus dem OpenCV Zoo. Bildrechte Dritter bleiben unberührt. Smart X-Ray greift Ideen von [jobinlawrance/jellyfin-xray](https://github.com/jobinlawrance/jellyfin-xray/tree/10faf6c87192189620ccaa2fff72ac4cd1fecdea) auf, insbesondere den Ansatz für Referenzporträts; Herkunft und Abgrenzung stehen in der [Quellanalyse](docs/Bestand.md), im [Änderungsbericht 0.4.0.0](docs/Änderungsbericht-0.4.0.0.md), im [Änderungsbericht 0.4.1.0](docs/Änderungsbericht-0.4.1.0.md) und im [Änderungsbericht 0.5.0.0](docs/Änderungsbericht-0.5.0.0.md). Smart X-Ray ist nicht mit Jellyfin, Amazon oder TMDB verbunden und wird von ihnen nicht unterstützt.

> This program uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.
