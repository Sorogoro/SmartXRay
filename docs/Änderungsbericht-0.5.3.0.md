[English](Änderungsbericht-0.5.3.0.en.md) · **Deutsch** · [Zur Startseite](../README.de.md)

# Änderungsbericht Smart X-Ray 0.5.3.0

**Version:** 0.5.3.0 (Basis 0.5.2.0) · **Stand:** 28.12.2026 · **Status:** veröffentlicht

Dieser Bericht beschreibt den Bugfix für Mausrad-Scrolling in den X-Ray-Listen. Er ist eine technische Einordnung, **keine Rechtsberatung**.

> **Veröffentlichungsstand.** 0.5.3.0 ist auf `main` veröffentlicht und mit dem Tag `v0.5.3.0` markiert. Paket `SmartXRay-0.5.3.0.zip`, `manifest.json` und `SHA256SUMS` stehen im Repository-Verzeichnis bereit. Die konkreten MD5-/SHA-256-Werte stehen in `repository/manifest.json` und `repository/SHA256SUMS`, nicht in dieser Doku. **0.5.2.0, 0.5.1.0, 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0 und 0.2.0.0 bleiben als Historie erhalten.**

## Kurzfassung

0.5.3.0 behebt einen Fehler in der Player-Erweiterung: Beim Scrollen der X-Ray-Liste mit dem Mausrad änderte sich zusätzlich die Videolautstärke. Szenen-, Gesichts- und TMDB-Logik, API, Datenbank, Layout und Paketstruktur bleiben unverändert.

- **Ursache.** Jellyfin Web 12.4 registriert im Video-Player einen dokumentweiten Wheel-Listener (`document.addEventListener('wheel', onWheel)`); `onWheel` ruft `volumeUp` bzw. `volumeDown` auf. Die Smart-X-Ray-Liste scrollte zwar, stoppte die Weitergabe des Events an `document` aber nicht. Deshalb löste jede Radbewegung über der Liste zwei Dinge aus: Listen-Scrollen und Lautstärkewechsel.
- **Fix.** Ein passiver Wheel-Listener auf `#sxr-panel`, `#sxr-sheet` und `.sxr-host-panel` ruft `stopPropagation()` auf. Damit erreicht ein Wheel-Event aus unseren Oberflächen den dokumentweiten Lautstärke-Handler nicht mehr. Die Listenelemente scrollen weiterhin nativ; die horizontale Kartenreihe behält ihren eigenen Wheel-Handler (Standard verhindert, horizontales Scrollen).
- **Keine Nebenwirkungen auf die Bedienung.** Klicks, Fokus, Tabs, Escape, Hover/Pin, Tastatur und Touch bleiben unverändert. Die Listen scrollen nur noch die Liste; die Lautstärke wird ausschließlich über die dafür vorgesehenen Player-Steuerungen geändert.
- **Keine Änderung an Inhalten oder Rechten.** TMDB-Attribution, Szenendaten, Gesichtserkennung und alle API-Verträge bleiben unverändert.

## Ausgangslage

Beim Betrieb mit Jellyfin Web 12.4 fiel auf: Scrollt man die X-Ray-Liste im geöffneten Panel oder im Sheet mit dem Mausrad nach unten oder oben, ändert sich gleichzeitig die Lautstärke der laufenden Wiedergabe. Der Jellyfin-Player bindet seinen Wheel-Listener an `document` und prüft nicht, ob das Event aus einem eigenen Overlay stammt. Smart X-Ray stoppte die Weitergabe bis 0.5.2.0 nicht.

Die Ursache ist an zwei Stellen belegt:

- Der Quellcode des Jellyfin-Web-12.4-Players registriert `document.addEventListener('wheel', onWheel)`; `onWheel` unterscheidet nur danach, ob `deltaY` positiv oder negativ ist, und ruft `playbackManager.volumeUp()` bzw. `volumeDown()`.
- Der bestehende DOM-Test prüfte nur das horizontale Scrollen der Kartenreihe; für die vertikalen X-Ray-Listen gab es keinen Test, der die Weitergabe an einen dokumentweiten Wheel-Handler untersuchte.

## Änderungen im Einzelnen

### 1. Wheel-Containment in `src/Web/player.js`

- Neue Funktion `containWheel(event)`: `event.stopPropagation()`. Sie wird als passiver Listener (`{ passive: true }`) registriert.
- Registrierung auf `panel` (`#sxr-panel`), `sheet` (`#sxr-sheet`) und `hostPanel` (`.sxr-host-panel`). Ein Event aus der Liste, dem Header, der Tab-Leiste oder der Kartenreihe erreicht damit nicht mehr `document`.
- Die Listener verhindern den Standard nicht. Die X-Ray-Liste scrollt deshalb weiterhin nativ über `overflow:auto`; die Kartenreihe wird von ihrem bestehenden `onCardsWheel`-Handler weiterhin horizontal bewegt.
- Die übrigen bisherigen Guards (`pointerdown`/`click`/`dblclick`- und `keydown`-Weitergabe) bleiben unverändert.

### 2. Tests

- Neuer DOM-Test: Ein dokumentweiter Wheel-Listener zählt die Events wie Jellyfins `onWheel`. Anschließend wird das Mausrad über einem Eintrag der X-Ray-Liste im Hover-Panel, über der X-Ray-Liste im Sheet, über dem Sheet-Kopf und über der Kartenreihe simuliert.
- Erwartet wird: Der dokumentweite Handler zählt **0** Ereignisse; die nativen Listen-Scrollpfade werden nicht blockiert (`defaultPrevented === false`).
- Der bestehende Host-Panel-Test prüft zusätzlich, dass ein Wheel-Event über dem Host-Panel ebenfalls nicht bis `document` durchgeht.
- Die Testzahl steigt von 45 auf **46**; die bestehenden Tests bleiben unverändert grün.

## Tests und Nachweise

| Prüfung | Ergebnis |
|---|---|
| Webtests (jsdom) | **46/46 bestanden** |
| .NET-Gesamtsuite | **123/123 bestanden** (mit optionalen Fixtures) |
| Python-Face-Worker | **14/14 Offline-/Protokolltests bestanden** (unverändert; optionale Modellinferenztests nicht separat ausgeführt) |
| Installer-Prüfungen ohne echtes Jellyfin | **8/8 bestanden** (5× `bash -n`, 160 Helfer-Checks, 473 Sandbox-Checks; realer Jellyfin-Test nicht in diesem Lauf) |
| Solution-Build Release | **0 Fehler**, DLL-Version **0.5.3.0** |
| Wheel-Reproduktion | Durch DOM-Tests mit einem dokumentweiten Wheel-Listener wie im Jellyfin-Web-Player nachgestellt. Im echten Jellyfin-Player wurde für 0.5.3.0 keine neue Wiedergabe gestartet; der Fix wurde im JS-Injector hinterlegt. |

**Nicht geprüft / offen:**

- keine neue Wiedergabe im echten Jellyfin-Player für 0.5.3.0; die Ursache ist im Jellyfin-Web-Quellcode und im DOM-Test belegt, das Zusammenspiel mit einer realen Wiedergabe wurde für diesen Stand nicht erneut beobachtet;
- keine kalibrierte Genauigkeit für Gesichtserkennung, Masken oder Zwillinge;
- keine automatische Zuordnung maskierter Figuren aus Videobildern;
- keine Änderung an Swiftfin, Jellyfin Android, Streamyfin, Wholphin oder Jellyfin Desktop;
- keine Änderung an der TMDB-Attribution; die rechtliche Prüfung bleibt Aufgabe des Betreibers.

## Veröffentlichung und Historie

Veröffentlicht mit Tag `v0.5.3.0`; Paket, Manifest und Prüfsummen liegen in [`repository/`](../repository/README.md). Die vorherigen Stände 0.5.2.0, 0.5.1.0, 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0 und 0.2.0.0 bleiben im Manifest als Historie erhalten.
