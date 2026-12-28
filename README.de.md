<p align="right"><a href="README.md">English</a> · <strong>Deutsch</strong></p>

<p align="center"><img src="logo.png" alt="Smart X-Ray Logo" width="330"></p>

# Smart X-Ray

Smart X-Ray ist ein eigenständiges, frühes Jellyfin-Plugin, das Besetzung, Rollen und belegte Stimmen für die aktuelle Szene anzeigt. Es arbeitet bedarfsgesteuert, ohne vollständigen Bibliotheksscan.

## Funktionen

- **Bedarfsgesteuerte Szenendaten.** Bestehende Zeitachsen aus Importen, Begleitdateien oder einem optionalen Katalog werden zuerst genutzt; andernfalls prüft der lokale Gesichtsabgleich ein 60-Sekunden-Fenster.
- **Lokal und sparsam.** Trickplay-Bilder werden bevorzugt; FFmpeg-Stichproben sind optional.
- **X-Ray-Panel.** Besetzung, Rollen und belegte Stimmen zur aktiven Tonspur; keine Spracherkennung.
- **Optionale Metadaten.** TMDB ergänzt fehlende Besetzung, Rollen und Porträts nur zur Anzeige.

<p align="center"><img src="docs/player.png" alt="X-Ray-Panel mit synthetischen Testdaten" width="800"></p>

## Unterstützte Apps

Das Plugin bietet eine Server-API und ein Jellyfin-Web-Playerskript (`src/Web/player.js`); nativen Client-Code enthält es nicht.

| App | Status | Hinweise |
| --- | --- | --- |
| Jellyfin Web 12.4 | Unterstützt, getestet | X-Ray benötigt `player.js`; Hover öffnet das Panel, Klick heftet es an. |
| Jellyfin Android | Ungetestet; nicht integriert | Die WebView-Nutzung würde ein angepasstes Web-Frontend und dessen HTML5-Player erfordern; native oder externe Player erhalten keine X-Ray-Schaltfläche. |
| Swiftfin | Nicht integriert | Keine Integration; der SwiftUI-Player braucht eine eigene Implementierung. |
| Streamyfin | Nicht integriert | Keine Integration; der React-Native-Player braucht eine eigene Implementierung. |
| Wholphin | Nicht integriert | Keine Android-TV-Integration und kein Test in diesem Repository. |
| Jellyfin Media Player | Ungetestet | Keine eigene Integration und kein Test dokumentiert. |
| Weitere TV-, Desktop-, Cast- und Drittanbieter-Apps | Nicht integriert; keine zugesicherte Unterstützung | Eigene Oberflächen können die authentifizierte API mit Medien-ID, Position und Tonspur nutzen. |

Getestet ist nur Jellyfin Web 12.4. Siehe [Webplayer und Clients](docs/Web.md).

## Installation

Vorausgesetzt werden Jellyfin Server **12.4.0** mit .NET 10 und Jellyfin Web **12.4**; Jellyfin 10.11 wird nicht unterstützt. Aktuelles Paket: **0.4.1.0** (Release-Kandidat, noch nicht veröffentlicht; siehe [Änderungsbericht 0.4.1.0](docs/Änderungsbericht-0.4.1.0.md)).

1. Im Jellyfin-Dashboard **Plugins → Repositories** öffnen, diese URL eintragen und speichern:

   ```text
   https://raw.githubusercontent.com/Sorogoro/SmartXRay/main/repository/manifest.json
   ```

2. Den Plugin-Katalog öffnen, **Smart X-Ray 0.4.1.0** (oder die neueste im Repository angebotene Version) installieren und Jellyfin neu starten. Falls die neue Quelle nicht erscheint, nach dem Hinzufügen neu starten.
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
6. **Stimmen folgen der Tonspur.** Original- und Synchronstimmen erscheinen zur aktiven Tonspur, wenn sie in importierten Szenendaten dokumentiert oder manuell erfasst wurden. Smart X-Ray erkennt keine Sprecher und leitet keine Stimmen aus Gesichtern, Rollen oder TMDB ab; ohne gemeldete Sprache erscheint keine Synchronstimme.

## Datenschutz, Grenzen und Rechte

Werte sind Ähnlichkeiten, keine Wahrscheinlichkeiten; die Treffergenauigkeit bei kommerziellen Inhalten ist nicht belegt. Referenzbilder sind personenbezogene Daten, möglicherweise biometrische Daten besonderer Kategorien. Jellyfin- und Altbestandsporträts sind standardmäßig Referenzquellen mit nicht verifizierter Herkunft; das Öffnen eines Titels in der Verwaltung kann sie abrufen und kopieren, auch wenn der Gesichtsabgleich aus ist. Uploads erfordern eine Rechtebestätigung. Referenzbilder, geprüfte Fenster und Treffer werden gespeichert; Fenster laufen nicht automatisch ab. Die TMDB-Anzeige ist standardmäßig aus und benötigt einen serverseitigen Schlüssel. Die [Bedingungen](https://www.themoviedb.org/api-terms-of-use) untersagen ML-/KI-Nutzung einschließlich Training und sehen dafür keine Standardfreigabe vor. TMDB-Gesichtsreferenzen sind optional und nur bei ausdrücklicher schriftlicher Sondervereinbarung außerhalb der Standard-API-Bedingungen zulässig; die Software prüft sie nicht, und `SMARTXRAY_TMDB_FACE_REFERENCES=1` ist nur eine Selbstauskunft. TMDB-Porträts können auch indirekt über Jellyfin-Bilder, den Altbestand oder Admin-Uploads in den lokalen Abgleich gelangen; die Gates erfassen diesen Weg nicht. TMDB-Referenzen laufen nach 150 Tagen ab und werden beim Start und im Hintergrund entfernt; werden dabei Referenzen entfernt, werden alle abgeschlossenen Gesichtsfenster verworfen. TMDB-Zusatzpersonen werden nur bei aktiver TMDB-Anzeige und vollständig offenem Face-Gate zu Kandidaten; beim Abschalten der Anzeige werden abgeschlossene Fenster mit `tm-`-Treffern verworfen.

## Dokumentation

Jede Anleitung hat oben einen Sprachwechsel.

| Bereich | Anleitungen |
| --- | --- |
| Einrichtung | [Manuelle Installation](INSTALL.md) · [Installer für Ubuntu/Debian](deploy/README.md) · [Plugin-Repository](repository/README.md) |
| Clients und Nutzung | [Webplayer und Clients](docs/Web.md) · [Gesichtserkennung](docs/Gesichter.md) · [TMDB](docs/TMDB.md) · [Andere Schnittfassungen](docs/Analyse.md) · [Szenenkatalog](docs/Dienst.md) |
| Referenz | [API](docs/API.md) · [Architektur](docs/Architektur.md) · [Messwerte](docs/Benchmarks.md) · [Vergleich](docs/Vergleich.md) |
| Projekt | [Quellanalyse](docs/Bestand.md) · [Änderungsbericht 0.4.1.0](docs/Änderungsbericht-0.4.1.0.md) · [Änderungsbericht 0.4.0.0](docs/Änderungsbericht-0.4.0.0.md) · [Installer-Tests](tests/installer/README.md) |

## Lizenz und Herkunft

Copyright © 2026 Smart-X-Ray-Mitwirkende. Code und eigene Grafiken stehen unter GPL-3.0-only; siehe [LICENSE](LICENSE). Gesichtsmodelle: YuNet (MIT), SFace (Apache-2.0) aus dem OpenCV Zoo. Bildrechte Dritter bleiben unberührt. Smart X-Ray greift Ideen von [jobinlawrance/jellyfin-xray](https://github.com/jobinlawrance/jellyfin-xray/tree/10faf6c87192189620ccaa2fff72ac4cd1fecdea) auf, insbesondere den Ansatz für Referenzporträts; Herkunft und Abgrenzung stehen in der [Quellanalyse](docs/Bestand.md), im [Änderungsbericht 0.4.0.0](docs/Änderungsbericht-0.4.0.0.md) und im [Änderungsbericht 0.4.1.0](docs/Änderungsbericht-0.4.1.0.md). Smart X-Ray ist nicht mit Jellyfin, Amazon oder TMDB verbunden und wird von ihnen nicht unterstützt.

> This program uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.
