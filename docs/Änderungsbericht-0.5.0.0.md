[English](Änderungsbericht-0.5.0.0.en.md) · **Deutsch** · [Zur Startseite](../README.de.md)

# Änderungsbericht Smart X-Ray 0.5.0.0

**Version:** 0.5.0.0 (Basis 0.4.1.0) · **Stand:** 28.12.2026 · **Status:** veröffentlicht

Dieser Bericht beschreibt die Erweiterung um den In-Szene-Tab, Charakter- und Stimmdaten, maskierte Zuordnungen sowie Mehrfachrollen und Zwillinge. Er ist eine technische und organisatorische Einordnung, **keine Rechtsberatung**. Rechte an Bildern, Stimmen, Metadaten und die datenschutzrechtliche Bewertung bleiben Aufgabe des Betreibers.

> **Veröffentlichungsstand.** 0.5.0.0 ist auf `main` veröffentlicht und mit dem Tag `v0.5.0.0` markiert. Paket `SmartXRay-0.5.0.0.zip`, `manifest.json` und `SHA256SUMS` stehen im Repository-Verzeichnis bereit. Die konkreten MD5-/SHA-256-Werte stehen in `repository/manifest.json` und `repository/SHA256SUMS`, nicht in dieser Doku. **0.4.1.0, 0.4.0.0, 0.3.0.0 und 0.2.0.0 bleiben als Historie erhalten.**

## Kurzfassung

0.5.0.0 erweitert die reine X-Ray-Liste um eine szennennahe Player-Darstellung und ein ausdrückliches Charaktermodell:

- **In-Szene-Tab im Player.** Ein HTML5-Player-Sheet für Jellyfin Web 12.4 ergänzt die Kapsel-Tabs **In dieser Szene** (horizontale Darstellerkarten) und **X-Ray** (bisherige Liste). Das bisherige Hover-/Pin-Panel bleibt erhalten. Jellyfin Web 12.4 hat keine eingebaute Info-/Chapters-/Queue-Tab-Leiste; ein generischer Host-Adapter kann eine vorhandene `role="tablist"` nutzen.
- **Charaktere statt bloßer Rollenlabels.** Optionale `characters` und Felder an den Rollen führen Charakter-ID, kanonischen Namen, Aliasse, Maskierung, Zwilling-Gruppe und Bild. Der Rollenschlüssel bleibt die Szenen-ID; ältere `smart-xray/1`-Dokumente bleiben gültig.
- **Mehrfachrollen und mehrere Besetzungen.** Ein Darsteller kann mehrere unterschiedliche Charaktere spielen (gleiche `actorId`, verschiedene `characterId`/Schlüssel); ein Charakter kann von mehreren Darstellern gespielt werden (gleiche `characterId`, verschiedene `actorId`/Schlüssel). Zwillinge bleiben getrennte Charaktere und Darsteller.
- **Masken und Schätzungen.** Eine maskierte oder vollständig kostümierte Zuordnung ohne ausdrückliche Bestätigung wird als `assignmentCertainty: "estimated"` ausgeliefert. Ein Kostüm beweist keinen Darsteller. Die Gesichtserkennung leitet keine Charakterzuordnung aus einem Kostüm ab.
- **Sichere Gesichtssicherheit.** Ein Darsteller mit mehreren unterschiedlichen Charakteren wird durch Gesichtstreffer keiner Rolle zugeordnet; die allgemeine Besetzung bleibt. Für zwei Darsteller derselben belegten Zwilling-Gruppe gilt eine strengere Marge von 0,15 statt 0,10. Das ist eine Sicherheitsregel, keine Genauigkeitsgarantie.
- **Mehrsprachige Stimmen.** Mehrere Original- und Synchronstimmen pro Rolle und Sprache werden belegt angezeigt. Die aktive Tonspur wählt den Synchronplatz; Originalstimmen bleiben immer sichtbar. Fehlende Sprecher bleiben leer. Es gibt keine automatische externe Stimmdatenbank und keine Ableitung aus TMDB, Rollennamen oder Gesichtern.
- **Manuelle Zuordnungen.** Die Verwaltung enthält **Charaktere und Zuordnungen**; die API bietet `GET/POST/DELETE /SmartXRay/Items/{itemId}/Cast`. Überschreibungen sind additiv, werden bei Rollenidentitäts- oder Fassungswechsel entfernt und ändern die Szenenzeitachse nicht.
- **Datenbank-Migration.** Additiv auf `PRAGMA user_version=6` mit der neuen Tabelle `cast_edits`. Bestehende Tabellen und Daten bleiben erhalten.

## Ausgangslage

Der 0.4.1.0-Stand zeigte Besetzung, Rollen und belegte Stimmen in einer einzigen Hover-/Pin-Liste. Für die damalige Anforderung fehlten:

1. ein zusätzlicher Player-Bereich mit horizontalen Darstellerkarten und automatischer Aktualisierung an der Wiedergabeposition;
2. ein Charaktermodell mit Rollen-IDs, Alternativnamen und eindeutiger Zuordnung mehrerer Darsteller oder mehrerer Rollen;
3. eine erkennbare Unterscheidung zwischen belegten und geschätzten Zuordnungen, insbesondere bei Masken und Kostümen;
4. eine Behandlung ähnlicher Gesichter bei Zwillingen, die keine Zusammenführung oder erzwungene Rolle erzeugt;
5. mehrere Original-/Synchronstimmen pro Rolle und Sprache, ohne fehlende Sprecher zu raten.

## Änderungen im Einzelnen

### 1. Player-Erweiterung

`src/Web/player.js` ergänzt neben X-Ray eine OSD-Schaltfläche **Szene** (zugänglicher Name **In dieser Szene**). Sie öffnet ein Player-Sheet mit den Tabs **In dieser Szene** und **X-Ray**. Die Szenenansicht ist eine horizontale, scroll-snap-fähige Kartenreihe mit Porträt (Charakterbild, Jellyfin-Personenbild oder Initialen), Schauspielername, Rollenname, Alternativnamen, Stimmen, Sprach-Badges und Hinweisen zu Maske/Zwilling/Schätzung. Jeder Servereintrag wird eine eigene Karte; mehrere Rollen oder Besetzungen werden nicht zusammengeführt.

Die Aktualisierung nutzt denselben positions- und sprachabhängigen Loader wie das bestehende Panel, einschließlich 6-Sekunden-Refresh, Race-Schutz, Sprung- und Spurwechselbehandlung sowie sichtbarkeitsabhängigem Laden. Tastaturbedienung umfasst Fokus auf Karten, Enter/Leertaste für Details, Pfeiltasten/Pos/Ende in der Tab-Leiste und Escape mit Fokusrückgabe. Touch-Ziele sind mindestens 44 px; `prefers-reduced-motion` wird berücksichtigt.

Die Integration ist ausdrücklich eine HTML5-Erweiterung. Ein vorhandener Host-Tablist-Adapter ist generisch; Jellyfin Web 12.4 nutzt das eigene Sheet. **Swiftfin** besitzt bereits Info-/Chapters-/Queue-Tabs, ist aber nicht integriert: Ein „In scene“-Tab wäre eine App-Änderung (PR/Fork), keine Server-Plugin-Injektion. Jellyfin Android, Streamyfin, Wholphin und Jellyfin Desktop sind ebenfalls nicht integriert.

### 2. Datenmodell und Kompatibilität

`characters[]` (maximal 2.000) enthält `id`, `name`, optionale `aliases` (bis 20), `masked`, `twinGroup` und `image`. Jeder `people`-Eintrag kann `characterId`, `actorId`, `assignment`, `characterAliases`, `masked` und `twinGroup` tragen. Fehlende IDs werden nicht zu einer gemeinsamen Identität geraten: Ein Alt-Eintrag erhält seinen Schlüssel als Charakter-ID und eine aus dem normalisierten Namen abgeleitete Darsteller-ID. Für gleichnamige Personen und eindeutige Zwillinge sollte `actorId` explizit gesetzt werden.

Die API-Antwort enthält zusätzlich `characterId`, `characterName`, `characterAliases`, `masked`, `twinGroup`, `actorId`, `assignmentCertainty`, `originalVoices[]` und `dubVoices[]`. Die alten Felder `role`, `originalVoice`, `dubVoice`, `originalSource` und `dubSource` bleiben erhalten; die Skalarfelder enthalten die erste Stimme. Bestehende `smart-xray/1`-Dokumente ohne neue Felder bleiben gültig.

### 3. Stimmen

`voices[]` darf mehrere Originalstimmen sowie mehrere Synchronstimmen pro normalisierter Sprache enthalten, sofern es unterschiedliche Angaben sind. Exakte Duplikate werden abgelehnt. Die aktive Tonspur wählt nur den Synchronplatz; Originalstimmen bleiben sichtbar. Eine manuelle Einzelkorrektur ersetzt weiterhin den Platz „Original“ oder „Synchronstimme dieser Sprache“ und wird beim Entfernen wieder vom Importstand abgelöst.

Quelle jeder Stimme ist ein autorisierter Import oder eine manuelle Aussage; `source` ist Pflicht. Das Plugin prüft die inhaltliche Richtigkeit und Rechte nicht. TMDB bleibt Anzeige für Besetzung/Porträts und liefert keine Synchronstimmen. Es wurde keine automatische externe Voice-Actor-Abfrage eingeführt; fehlende Sprecher bleiben leer.

### 4. Masken, Mehrfachrollen und Zwillinge

- `masked` kennzeichnet maskierte oder vollständig kostümierte Figuren. Ohne ausdrückliches `assignment` wird die effektive Zuordnung auf `estimated` gesetzt. `confirmed` ist eine ausdrückliche Betreiberaussage, keine automatische Prüfung.
- Ein Darsteller mit mehreren verschiedenen Charakteren wird bei der rollenbezogenen Gesichtsauslieferung ausgelassen: Stored Face Hits für diesen Darsteller werden keiner der Rollen zugeordnet; die allgemeine Besetzung bleibt sichtbar.
- Zwillinge mit verschiedenen Darstellern werden mit der höheren Worker-Marge 0,15 verglichen, wenn beide besten Kandidaten derselben belegten `twinGroup` angehören. Reicht der Abstand nicht, wird der Treffer verworfen. Zwillinge werden nie über Gesichter oder ähnliche Namen zusammengeführt.
- Szenenzeitachsen bleiben die primäre Quelle für rollenspezifische Auftritte. Die Gesichtserkennung bleibt eine Anwesenheitsschätzung.

### 5. Verwaltung und API

Die Verwaltung ergänzt **Charaktere und Zuordnungen** mit Charakter-ID, Charaktername, Aliasen, Darsteller-ID, Anzeigename, Maskierung, Zuordnungssicherheit, Zwilling-Gruppe und lokalem Charakterbild. Die API ergänzt:

- `GET /SmartXRay/Items/{itemId}/Cast` (Administrator): aktuelle Einträge und manuelle Überschreibungen;
- `POST /SmartXRay/Items/{itemId}/Cast` (Administrator): vollständige Überschreibung einer vorhandenen Rolle;
- `DELETE /SmartXRay/Items/{itemId}/Cast/{key}` (Administrator): Entfernung der Überschreibung.

Details und Beispiele stehen in [Szenen.md](Szenen.md) und [API.md](API.md).

### 6. Charakterbilder

Charakterbilder sind Anzeigedateien, keine biometrischen Referenzen. Zulässig ist ein lokales JPEG bis 2 MiB unter `<DataPath>/smart-xray/characters/<itemId>/<key>.jpg` oder `<...>/<characterId>.jpg`. Die Route bleibt an Jellyfin-Sitzung und Fassungsfreigabe gebunden; der Client kann keine URL vorgeben. Fehlt ein Bild, erscheinen Initialen.

### 7. Datenbank

Die Migration ist additiv: Neue Tabelle `cast_edits` (`id`, `key`, `doc`, `updated`) mit Fremdschlüssel auf `media` und Löschkaskade; `PRAGMA user_version` wird auf 6 gesetzt. Bestehende Tabellen, Zeitachsen, Stimmenkorrekturen, Gesichtsfenster, Referenzen und TMDB-Caches bleiben unverändert. Alte Datenbanken werden beim Öffnen additiv ergänzt. Eine Sicherung vor dem Upgrade wird empfohlen; ein Rückbau auf eine ältere Version ist nicht als unterstützter Weg geprüft. Details in [Architektur.md](Architektur.md).

## Performance, Datenschutz und Rechte

- Kein neuer Bibliotheksscan, keine neue Hintergrundwarteschlange und keine neue ausgehende Übertragung.
- Die Anzeige nutzt die bestehenden Szenen-, Cache-, Trickplay- und Gesichtsfenster-Pfade. Die manuellen Überschreibungen werden nur für die aufgerufene Fassung gelesen.
- Videos, Charakterbilder, Gesichtserferenzen und Embeddings verlassen den Server nicht. Charakterbilder werden nicht automatisch an die Gesichtserkennung übergeben.
- TMDB-Anzeige und TMDB-Gesichtsreferenzen behalten ihre getrennten, standardmäßig deaktivierten Gates, Rechtehinweise und Fristen. Es gibt keine neue TMDB-Stimmenableitung.
- Charakter-, Stimm- und Zuordnungsdaten sind Betreiberangaben. Das Plugin prüft keine Rechte an Bildern, Stimmen oder Metadaten und keine schriftliche TMDB-Sondervereinbarung.

## Tests und Nachweise

| Prüfung | Ergebnis |
|---|---|
| .NET-Gesamtsuite mit optionalen Fixtures | **123/123 bestanden** (`X_RAY_FFMPEG`, `SXR_FACE_PROOF_HOME`/`SXR_FACE_PROOF_SCRIPT`) |
| .NET ohne optionale Fixtures | **120 bestanden, 3 übersprungen** |
| Webtests (jsdom) | **45/45 bestanden** (12 neu, 33 bestehend) |
| Python-Face-Worker | **14/14 Offline-/Protokolltests bestanden**; die optionalen Modellinferenztests wurden nicht separat ausgeführt |
| Installer (Syntax, Helfer-Mock, Bash-Sandbox) | **8/8 Checks bestanden**; der reale Jellyfin-API-Test wurde übersprungen |
| RealFaceProof | in den 123 .NET-Tests enthalten und mit lokalen Fixtures bestanden |
| Solution-Build Release | 0 Fehler; nur NuGet-Cache-Warnungen |
| Beispieldokumente | `Film`, `Animation` und `MaskedTwins` gültig |

Die neuen Tests decken Animationsdaten, DE/EN/IT-Spurauswahl, mehrere Original-/Synchronstimmen, maskierte Zuordnungen, Mehrfachrollen, mehrere Besetzungen, Zwillinge, mehrdeutige Gesichtstreffer, manuelle Überschreibungen, Schema-6-Migration, Beispieldokumente, Player-Sheet/Tablist, Fokus/Escape, Zeitsprünge, Player-Neuaufbau, Host-Adapter und die Admin-Überschreibung ab.

**Nicht geprüft / offen:**

- kein Real-Browser-Lauf des neuen Player-Sheets mit echtem Jellyfin-Web-12.4-Video; die neuen Player-Tests sind jsdom-Tests;
- keine Laufzeittests in Swiftfin, Jellyfin Android, Streamyfin, Wholphin oder Jellyfin Desktop;
- keine kalibrierte Treffergenauigkeit für kommerzielle Filme, Masken oder Zwillinge;
- keine automatische externe Stimmdatenquelle;
- kein Live-TMDB-Test und keine produktive Installation von 0.5.0.0;
- kein neuer realer Installer-Test gegen das 0.5.0.0-Repository; die Versionserwartung im Installer-Testskript wurde angepasst, aber nicht gegen eine echte Jellyfin-Instanz ausgeführt.

## Veröffentlichung und Historie

Veröffentlicht mit Tag `v0.5.0.0`; Paket, Manifest und Prüfsummen liegen in [`repository/`](../repository/README.md). Die vorherigen Stände 0.4.1.0, 0.4.0.0, 0.3.0.0 und 0.2.0.0 bleiben im Manifest als Historie erhalten. Die ausführliche Bedienungs-, Datenmodell- und Clientbeschreibung steht in [Szenen.md](Szenen.md).
