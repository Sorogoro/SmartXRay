<p align="right"><a href="README.md">English</a> · <strong>Deutsch</strong></p>

<p align="center"><img src="logo.png" alt="Smart X-Ray Logo" width="330"></p>

# Smart X-Ray

Smart X-Ray ist ein eigenständiges, frühes Jellyfin-Plugin, das Besetzung, Rollen und belegte Stimmen bedarfsgesteuert anzeigt. Es arbeitet ohne vollständigen Bibliotheksscan.

## Funktionen

- **Bedarfsgesteuerte Szenenerkennung.** Importe, Begleitdateien oder ein optionaler Katalog liefern ungeprüfte Szenendaten. Ohne sie prüft der lokale Gesichtsabgleich nur ein angefordertes 60-Sekunden-Fenster.
- **Lokal und sparsam.** Vorhandene Trickplay-Bilder werden bevorzugt; FFmpeg-Stichproben sind optional.
- **X-Ray-Panel.** Beim Überfahren oder Klicken erscheinen Besetzung, Rollen und Stimmen zur aktiven Tonspur. Gesichter in den Stichproben werden verarbeitet; nur Besetzungskandidaten werden benannt. Original- und Synchronstimmen stammen aus Szenendaten oder manuellen Korrekturen, nicht aus Spracherkennung.
- **Optionale Metadaten.** TMDB ergänzt fehlende Besetzung, Rollen und Porträts nur zur Anzeige, ohne Szenenzeiten oder Stimmen.

<p align="center"><img src="docs/player.png" alt="X-Ray-Panel mit synthetischen Testdaten" width="800"></p>

## Kompatibilität und Installation

Aktuelle Version 0.4.0.0 erfordert Jellyfin Server 12.4.0 (.NET 10) und Jellyfin Web 12.4; Jellyfin 10.11 wird nicht unterstützt.

1. Das [Plugin-Repository](https://raw.githubusercontent.com/Sorogoro/SmartXRay/main/repository/manifest.json) unter **Plugins → Repositories** hinzufügen.
2. Smart X-Ray installieren und Jellyfin neu starten.
3. Bibliotheken prüfen (standardmäßig sind alle enthalten) und Funktionen unter **Plugins → Smart X-Ray** aktivieren; externer Abruf, lokale Analyse, Gesichtsabgleich und TMDB sind anfangs aus.
4. `src/Web/player.js` in Jellyfin Web oder über den JavaScript Injector einbinden. Gesichtserkennung braucht einen Python-Worker und Modelle.

Manuell: [INSTALL.md](INSTALL.md). Ubuntu/Debian: [deploy/README.md](deploy/README.md); vorher prüfen und `--dry-run` verwenden.

## Datenschutz, Grenzen und Rechte

Werte sind Ähnlichkeiten, keine Wahrscheinlichkeiten; die Treffergenauigkeit bei kommerziellen Inhalten ist nicht belegt. Referenzbilder sind personenbezogene Daten, möglicherweise biometrische Daten besonderer Kategorien. Jellyfin- und Altbestandsporträts sind standardmäßig Referenzen; ihre Herkunft ist nicht verifiziert. Uploads erfordern eine Rechtebestätigung. Referenzbilder, geprüfte Fenster und Treffer werden gespeichert; Fenster werden nicht automatisch gelöscht. TMDB-Anzeige ist standardmäßig aus und benötigt einen serverseitigen Schlüssel; die [Bedingungen](https://www.themoviedb.org/api-terms-of-use) untersagen ML-/KI-Nutzung. TMDB-Gesichtsreferenzen sind standardmäßig aus und erfordern eine selbstbestätigte schriftliche Freigabe und `SMARTXRAY_TMDB_FACE_REFERENCES=1`. Jellyfin kann Personenbilder extern abrufen.

## Dokumentation

Anleitungen: [Installation](INSTALL.md), [Gesichtserkennung](docs/Gesichter.md), [TMDB](docs/TMDB.md), [Webplayer](docs/Web.md), [API](docs/API.md), [Plugin-Repository](repository/README.md) (deutsch).

## Lizenz und Herkunft

Code und eigene Grafiken stehen unter GPL-3.0-only; siehe [LICENSE](LICENSE). Gesichtsmodelle: YuNet (MIT), SFace (Apache-2.0) aus dem OpenCV Zoo. Bildrechte Dritter bleiben unberührt. Eigenständige Implementierung, inspiriert vom Referenzporträt-Ansatz von [jobinlawrance/jellyfin-xray](https://github.com/jobinlawrance/jellyfin-xray/tree/10faf6c87192189620ccaa2fff72ac4cd1fecdea). Smart X-Ray ist nicht mit Jellyfin, Amazon oder TMDB verbunden und wird von ihnen nicht unterstützt.

> This program uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.
