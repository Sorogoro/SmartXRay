[English](Änderungsbericht-0.5.4.0.en.md) · **Deutsch** · [Zur Startseite](../README.de.md)

# Änderungsbericht Smart X-Ray 0.5.4.0

**Version:** 0.5.4.0 (Basis 0.5.3.0) · **Stand:** 28.12.2026 · **Status:** veröffentlicht

Dieser Bericht beschreibt die höhere Position des Szenen-Sheets über der Steuerleiste. Er ist eine technische Einordnung, **keine Rechtsberatung**.

> **Veröffentlichungsstand.** 0.5.4.0 ist auf `main` veröffentlicht und mit dem Tag `v0.5.4.0` markiert. Paket `SmartXRay-0.5.4.0.zip`, `manifest.json` und `SHA256SUMS` stehen im Repository-Verzeichnis bereit. Die konkreten MD5-/SHA-256-Werte stehen in `repository/manifest.json` und `repository/SHA256SUMS`, nicht in dieser Doku. **0.5.3.0, 0.5.2.0, 0.5.1.0, 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0 und 0.2.0.0 bleiben als Historie erhalten.**

## Kurzfassung

0.5.4.0 ist eine reine Positionskorrektur am Szenen-Sheet. Das Sheet bleibt links, liegt aber weiter oben über der Steuerleiste, damit es nicht in den unteren Bildbereich oder die Bedienelemente hineinragt.

- **Mehr Abstand nach unten.** Der Abstand des Sheets zum unteren Rand steigt von `4.75rem` auf `8rem` (`env(safe-area-inset-bottom)` bleibt berücksichtigt). Damit bleibt zwischen Sheet und Steuerleiste deutlich mehr Luft.
- **Höhenbegrenzung angepasst.** Das Sheet ist weiterhin maximal `40vh` hoch; die Sicherheitsbegrenzung auf niedrigen Anzeigen lautet nun `calc(100dvh - 9.25rem)` (zuvor `calc(100dvh - 5.75rem)`), damit es durch den größeren Abstand nicht oben abgeschnitten wird.
- **Alles andere bleibt.** Breite 30 rem, Karten 4,9–5,9 rem, durchscheinende Glasoptik, TMDB-Kennzeichnung, Scroll-Fix aus 0.5.3.0, Tabs, Fokus und Bedienung sind unverändert. Auf schmalen Anzeigen bleibt das Sheet ein unteres Blatt über die volle Breite.

## Ausgangslage

Nach 0.5.2.0/0.5.3.0 lag das linke, durchscheinende Sheet zwar über der Steuerleiste, rückte auf manchen Anzeigen aber zu nah an den unteren Bildbereich bzw. die Steuerleiste heran. Gewünscht war, die Position links beizubehalten und das Sheet weiter nach oben zu ziehen, ohne es in die Mitte des Players zu verschieben.

## Änderungen im Einzelnen

### 1. Position in `src/Web/player.js`

`#sxr-sheet` verwendet jetzt:

- `left:max(.75rem,env(safe-area-inset-left))` (unverändert),
- `right:auto` (unverändert),
- `bottom:max(8rem,env(safe-area-inset-bottom))` (zuvor `max(4.75rem,env(safe-area-inset-bottom))`),
- `max-height:min(40vh,calc(100dvh - 9.25rem))` (zuvor `min(40vh,calc(100dvh - 5.75rem))`).

Die mobile Variante bis 34 rem Breite bleibt ein unteres Blatt mit `bottom:0` und maximal 70 vh Höhe; die Kurz-Anzeigen-Variante bis 30 rem Höhe bleibt bestehen. Andere CSS-Regeln wurden nicht verändert.

### 2. Tests

Die DOM-Tests prüfen die neue Unterkante von `8rem` und die angepasste Höhenbegrenzung `min(40vh,calc(100dvh - 9.25rem))`. Die Testzahl bleibt bei **46**; alle bisherigen Tests, einschließlich des Wheel-Tests aus 0.5.3.0, bleiben grün.

## Tests und Nachweise

| Prüfung | Ergebnis |
|---|---|
| Webtests (jsdom) | **46/46 bestanden** |
| .NET-Gesamtsuite | **123/123 bestanden** (mit optionalen Fixtures) |
| Python-Face-Worker | **14/14 Offline-/Protokolltests bestanden** (unverändert; optionale Modellinferenztests nicht separat ausgeführt) |
| Installer-Prüfungen ohne echtes Jellyfin | **8/8 bestanden** (5× `bash -n`, 160 Helfer-Checks, 473 Sandbox-Checks; realer Jellyfin-Test nicht in diesem Lauf) |
| Solution-Build Release | **0 Fehler**, DLL-Version **0.5.4.0** |
| Live-Übernahme | Der aktualisierte Player wurde im JS-Injector gespeichert; im echten Jellyfin-Player wurde für 0.5.4.0 keine neue Wiedergabe gestartet. |

**Nicht geprüft / offen:**

- keine neue Wiedergabe im echten Jellyfin-Player für 0.5.4.0; die Position wurde über DOM-Tests und den Abstandswert geprüft, nicht erneut mit laufendem Video beobachtet;
- keine kalibrierte Genauigkeit für Gesichtserkennung, Masken oder Zwillinge;
- keine automatische Zuordnung maskierter Figuren aus Videobildern;
- keine Änderung an Swiftfin, Jellyfin Android, Streamyfin, Wholphin oder Jellyfin Desktop;
- keine Änderung an der TMDB-Attribution; die rechtliche Prüfung bleibt Aufgabe des Betreibers.

## Veröffentlichung und Historie

Veröffentlicht mit Tag `v0.5.4.0`; Paket, Manifest und Prüfsummen liegen in [`repository/`](../repository/README.md). Die vorherigen Stände 0.5.3.0, 0.5.2.0, 0.5.1.0, 0.5.0.0, 0.4.1.0, 0.4.0.0, 0.3.0.0 und 0.2.0.0 bleiben im Manifest als Historie erhalten.
