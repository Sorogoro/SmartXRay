[English](Szenen.en.md) · **Deutsch** · [Zur Startseite](../README.de.md)

# In-Szene-Tab, Charaktere und Stimmen

Diese Seite beschreibt die veröffentlichte Smart-X-Ray-Version **0.5.4.0** mit dem Player-Tab **In dieser Szene**, mehrsprachigen Original- und Synchronstimmen, maskierten Charakteren, Mehrfachrollen und Zwillingen. Version 0.5.4.0 ist über das Plugin-Repository verfügbar (Tag `v0.5.4.0`); 0.5.3.0, 0.5.2.0, 0.5.1.0, 0.5.0.0 und ältere Versionen bleiben als Historie verfügbar. Die bestehende Datenbank und bestehende `smart-xray/1`-Dokumente bleiben nutzbar.

## 1. Player-Integration und Clientstatus

### Was umgesetzt ist

`src/Web/player.js` ergänzt den HTML5-Player von Jellyfin Web um ein Player-Sheet mit einer Kapsel-Tab-Leiste:

- **In dieser Szene** (englisch: **In scene**; die Beschriftung der Oberfläche bleibt derzeit deutsch) zeigt die zur aktuellen Wiedergabeposition gehörenden Darsteller als horizontale, scrollbare Karten mit Porträt, Schauspielername, Rollenname, Charakterhinweisen und – sofern belegt – Original- und Synchronstimmen.
- **X-Ray** zeigt die bisherige vertikale Listenansicht mit Quellen, Schätzungen und kompakter TMDB-Kennzeichnung. Der vollständige Pflichttext bleibt im Admin-Bereich und über die Info-Schaltfläche der Kennzeichnung erreichbar.
- Das bisherige X-Ray-Hover- und Pin-Verhalten bleibt als alternative Darstellung erhalten.
- Die Karten aktualisieren sich während der Wiedergabe anhand der Position, reagieren auf Sprünge und Audiospurwechsel und laden nur, solange der Player-Bereich sichtbar ist. Es gelten die bisherigen 6-Sekunden- und Race-Schutzregeln.
- Maus, Touch und Tastatur werden unterstützt: Scrollen/Wischen, Fokus auf Karten, Enter/Leertaste für Details, Pfeiltasten/Pos/Ende in der Tab-Leiste und Escape zum Schließen mit Fokusrückgabe. Es gibt sichtbare Fokusringe, mindestens 44 px große Touch-Ziele und eine Reduzierung von Animationen bei `prefers-reduced-motion`.
- Seit 0.5.4.0 liegt das Szenen-Sheet links unten über der Steuerleiste; es ist maximal 30 rem breit und 40 vh hoch, die Karten sind 4,9–5,9 rem breit. Sheet, Karten und Hover-Panel nutzen eine durchscheinende Glasoptik mit Blur (das Hover-Panel bleibt 19 rem breit). Auf schmalen Anzeigen wird das Sheet als unteres Blatt über die volle Breite dargestellt. Die Karten bleiben horizontal; der Inhalt wird nicht in eine Desktop-Tabelle umgebaut.

Der Player erkennt zusätzlich einen vorhandenen Host-Tablist-Adapter: Wenn ein Player tatsächlich eine `role="tablist"` mit passenden Player-Bereichen bereitstellt, kann ein Tab dort eingehängt werden. Jellyfin Web 12.4 besitzt eine solche Leiste nicht. Dort öffnet die zusätzliche Schaltfläche in der OSD-Leiste das Player-Sheet mit eigener Tab-Leiste. Damit wird kein vorhandener Bereich „Info“, „Chapters“ oder „Queue“ ersetzt oder nachgebaut.

### Belegte Client-Unterstützung

Die Einordnung beruht auf Quellcode-Prüfung und den vorhandenen automatisierten DOM-Tests; nur Jellyfin Web 12.4 wurde in diesem Projekt tatsächlich ausgeführt.

| Client | Player-Basis | Vorhandene Info-/Chapters-/Queue-Oberfläche | Smart-X-Ray-Integration | Status |
|---|---|---|---|---|
| **Jellyfin Web 12.4** | HTML5-Legacy-OSD, in der modernen Video-Route eingebettet | Keine gemeinsame Tab-Leiste; Info/Kapitel/Audio/Einstellungen sind Schaltflächen, Queue ist eine separate Seite | Eigene Tab-Leiste im Player-Sheet und OSD-Schaltfläche; optionaler Host-Tablist-Adapter | **Getestet** mit jsdom; nicht in einer produktiven Jellyfin-Installation mit echtem Video gegengeprüft |
| **Swiftfin** | Native SwiftUI-App (iOS/tvOS), standardmäßig MPV | **Ja:** Kapsel-Tabs für Info, Chapters und Queue | Server-Plugins können SwiftUI nicht injizieren. Ein vierter Supplement-Tab „In scene“ wäre eine Änderung an Swiftfin selbst (PR/Fork) und nutzt die vorhandene API | **Nicht integriert, ungetestet**; bester UI-Anker |
| **Jellyfin Android** | Standardmäßig nativer ExoPlayer; WebView und externe Player sind Optionen | Info-/Kapitel-/Queue-Steuerung im nativen Player, aber keine gemeinsame Tab-Leiste | Das Skript käme nur im Modus „Web player“ mit HTML5-Player in Betracht; native/externe Player benötigen App-Code | **Nicht integriert, ungetestet** |
| **Streamyfin** | React Native/Expo; MPV standardmäßig, ExoPlayer optional | Eigene Overlays und Sheets für Kapitel/Episoden/Info, keine gemeinsame Tab-Leiste | Eigene App-Ansicht und Jellyfin-SDK-Aufruf nötig | **Nicht integriert, ungetestet** |
| **Wholphin** | Kotlin/Jetpack Compose für Android TV; ExoPlayer oder MPV | Getrennte Zeilen/Overlays für Chapters und Queue, kein gemeinsames Info-/Tab-Band | Eigene Compose-Erweiterung nötig | **Nicht integriert, ungetestet** |
| **Jellyfin Desktop** (früher Jellyfin Media Player) | Qt WebEngine plus libmpv | Web-OSD, aber keine native Tab-Leiste | Im MPV-Pfad fehlt ein HTML5-`<video>`; das aktuelle Skript greift dort nicht. Eine Desktop-spezifische Integration wäre nötig | **Nicht integriert, ungetestet** |
| Andere TV-, Desktop-, Cast- und Drittanbieter-Clients | Unterschiedlich | Nicht geprüft | Authentifizierte API mit Medien-ID, Position und Tonsprache nutzbar | Keine UI-Integration; keine Zusage |

**Wichtig:** Die Tab-Trias **Info / Chapters / Queue** ist in den geprüften Upstream-Clients nur bei Swiftfin belegt. Kein geprüfter Client enthält bereits einen Tab „In scene“. Die Erstbeschreibung des Auftrags passt stilistisch zu Swiftfins Kapsel-Tabs; ein konkretes Screenshot-Bild lag bei der Umsetzung nicht als Datei vor. Die Web-Umsetzung orientiert sich daher an diesem Stil, ist aber keine Swiftfin-Integration. Vor einem Supportversprechen für Swiftfin ist eine App-Änderung mit eigenem Laufzeittest erforderlich.

## 2. Erweitertes Datenmodell

Die Erweiterung ist additiv. Ein `smart-xray/1`-Dokument ohne die neuen Felder verhält sich wie bisher. Bestehende Schlüssel (`people[].key`) bleiben die Szenen-IDs; die neuen Felder beschreiben die dahinterliegende Rolle und Besetzung.

```json
{
  "format": "smart-xray/1",
  "edition": "Demo-Fassung",
  "durationMs": 40000,
  "source": "Zulässige, dokumentierte Metadatenquelle",
  "license": "CC0-1.0",
  "characters": [
    {
      "id": "hero",
      "name": "Hero",
      "aliases": ["Hero / Person X"],
      "masked": true,
      "twinGroup": null,
      "image": true
    }
  ],
  "people": [
    {
      "key": "hero-a",
      "name": "Demo Darsteller A",
      "role": "Hero",
      "characterId": "hero",
      "actorId": "demo-a",
      "assignment": "estimated",
      "masked": true,
      "characterImage": true,
      "voices": [
        { "language": "en", "name": "Demo Originalsprecher", "original": true, "source": "Dokumentierter Originalcast" },
        { "language": "de", "name": "Demo Synchronstimme DE", "original": false, "source": "Dokumentierter Synchroncast DE" },
        { "language": "it", "name": "Demo Synchronstimme IT", "original": false, "source": "Dokumentierter Synchroncast IT" }
      ]
    }
  ],
  "scenes": [
    { "startMs": 0, "endMs": 10000, "key": "hero-a", "confidence": 1.0, "source": "Demo-Zeitachse" }
  ]
}
```

### `characters`

Optional, höchstens 2.000 Einträge:

| Feld | Bedeutung |
|---|---|
| `id` | Stabile Charakter-ID, gleiche Zeichenbeschränkung wie `people[].key` (1–80 ASCII-Buchstaben, Ziffern, `-`, `_`). |
| `name` | Kanonischer Rollen-/Charaktername. |
| `aliases` | Optional bis zu 20 Alternativnamen, etwa Maskenidentität und bürgerlicher Name. Keine freie Bild-URL. |
| `masked` | `true` für maskierte oder vollständig kostümierte Figuren. Das Kostüm ist kein Darstellerbeweis; siehe Abschnitt 4. |
| `twinGroup` | Optionale ID einer Zwilling-Gruppe. Charaktere mit derselben ID bleiben getrennt, werden aber bei der Gesichtsschätzung als schwierig unterscheidbar behandelt. |
| `image` | `true`, wenn ein lokales Charakterbild unter der Charakter-ID abgelegt ist. |

### Zusatzfelder in `people[]`

| Feld | Bedeutung |
|---|---|
| `characterId` | Verweist auf einen Charakter. Standard ohne Angabe: der Rollen-Schlüssel selbst. Mehrere `people`-Einträge mit derselben `characterId` sind mehrere Besetzungen/Auftritte derselben Rolle. |
| `actorId` | Stabile Darsteller-ID. Mehrere Rollen desselben Darstellers tragen dieselbe `actorId`; verschiedene Personen – insbesondere Zwillinge – müssen verschiedene `actorId` haben. Ohne Angabe wird eine ID aus dem normalisierten Namen abgeleitet. Bei gleichnamigen Personen und für eindeutige Zwillinge explizit setzen. |
| `assignment` | `confirmed` oder `estimated`. Eine maskierte/kostümierte Zuordnung ohne dieses Feld gilt standardmäßig als `estimated`; ausdrücklich `confirmed` nur setzen, wenn die Rolleninformation belegt ist. |
| `masked`, `characterAliases`, `twinGroup` | Optionale rollenspezifische Überschreibungen der Charakterdaten. |
| `characterImage` | Wie bisher: lokales Rollen-/Charakterbild. Zusätzlich kann `characters[].image` das Bild für alle Besetzungen desselben Charakters freigeben. |

Die JSON-Antwort der Anzeige enthält pro Eintrag neben den bisherigen Feldern:

| Antwortfeld | Bedeutung |
|---|---|
| `characterId`, `characterName`, `characterAliases` | Aufgelöste Charakterzuordnung. |
| `masked`, `twinGroup` | Aufgelöste Maskierungs- und Zwilling-Information. |
| `actorId` | Aufgelöste Darsteller-ID. |
| `assignmentCertainty` | `confirmed` oder `estimated`. Die Szenenanwesenheit kann zusätzlich über `estimated` und `source` als Gesichtsschätzung markiert sein. |
| `originalVoices[]`, `dubVoices[]` | Vollständige Listen der belegten Stimmen für die Originalspur bzw. die aktive Tonsprache. `originalVoice`/`dubVoice` enthalten weiterhin die erste Stimme für ältere Clients. |

Die vollständige API-Beschreibung steht in der [API-Dokumentation](API.md#in-szene-charaktere-und-stimmen).

## 3. Stimmen für Animation und Synchronfassungen

- **Explizite Angaben only.** Stimmen kommen ausschließlich aus `voices[]` eines autorisierten Imports oder aus einer manuellen Korrektur. Fehlt eine Angabe, bleibt das Feld leer. Es gibt keine Ableitung aus Rollennamen, Schauspielernamen, TMDB-Credits, der Audioformatanzeige oder der Gesichtserkennung.
- **Mehrere Sprachen.** Jede Stimme trägt `language`, `name`, `original` und `source`. Unterstützt werden beliebige normalisierte Sprachcodes, insbesondere `de`, `en` und `it`.
- **Original und Synchron getrennt.** Originalstimmen werden immer angezeigt, unabhängig von der aktiven Tonspur. Synchronstimmen erscheinen nur für die aktive Sprache. Ohne gemeldete Sprache werden keine Synchronstimmen angezeigt. Eine Originalstimme in derselben Sprache wird nicht als Synchronstimme ausgegeben.
- **Mehrere Sprecher.** Mehrere Originalstimmen und mehrere Synchronstimmen derselben Sprache sind zulässig (etwa Altersfassungen oder unterschiedliche Besetzungen). Exakte doppelte Angaben werden abgelehnt. Die manuelle Korrektur ersetzt weiterhin genau einen Platz (Original oder eine Sprache) durch eine einzelne Stimme; „Korrektur entfernen“ stellt den Importstand wieder her.
- **Keine erfundenen Quellen.** `source` ist Pflicht. Das Plugin prüft die inhaltliche Richtigkeit und die Nutzungsrechte nicht; der Import ist die Bestätigung des Betreibers. TMDB bleibt reine Anzeige für Besetzung und Porträts und wird nicht als Stimmenquelle interpretiert. Eine automatische externe Synchron-/Originalstimmen-Abfrage ist nicht eingebaut. Damit werden fehlende Sprecher nicht geraten; der Betreiber muss die Daten aus einer zulässigen, belegten Quelle importieren.
- **Beispielanimation:** [Animation.smartxray.json](../examples/Animation.smartxray.json) enthält eine fiktive Rolle mit zwei Besetzungen/Altersfassungen, mehrere Synchronstimmen (DE/IT) und einen Darsteller mit zwei Rollen. Die Daten sind ausdrücklich synthetisch.

## 4. Maskierte Charaktere und Kostüme

Ein sichtbares Kostüm oder eine Maske wird nie als Beleg für einen Darsteller ausgewertet. Die Zuordnung muss aus dokumentierten Rolleninformationen, einer zulässigen Charakterreferenz, einer vorhandenen Szenenzeitachse oder einer manuellen Bestätigung stammen.

- Ist `masked` gesetzt und fehlt eine ausdrückliche Zuordnung, ist `assignmentCertainty` **`estimated`**. Das gilt auch für eine manuelle Überschreibung, die nur `masked=true` setzt.
- `confirmed` ist eine ausdrückliche Betreiberaussage, keine automatische Prüfung durch das Plugin. Vor dem Setzen müssen Quelle und Rechte geprüft sein.
- Die Gesichtserkennung ändert keine Charakterzuordnung und erzeugt keine Maske-zu-Darsteller-Ableitung. Trifft ein lokales Gesicht einen Darsteller, der mehreren unterschiedlichen Charakteren zugeordnet ist, wird keine dieser Rollen für die Szene erzwungen; die allgemeine Besetzung bleibt sichtbar. So wird insbesondere bei einem Schauspieler mit mehreren Rollen oder bei Zwillingen mit demselben Darsteller keine falsche Rolle gewählt.
- Ein Gesichtstreffer bleibt zusätzlich `estimated=true` mit der Quelle `Lokaler Gesichtsabgleich · …`; die Ähnlichkeit ist keine Wahrscheinlichkeit.
- Beispiel: [MaskedTwins.smartxray.json](../examples/MaskedTwins.smartxray.json) enthält eine absichtlich als `estimated` markierte Maskenzuordnung und eine bestätigte Zweitbesetzung. Die Daten sind synthetisch.

## 5. Mehrfachrollen und Zwillinge

### Ein Darsteller, mehrere Rollen

Mehrere `people`-Einträge mit unterschiedlichen `key`- und `characterId`-Werten, aber derselben `actorId`, bleiben getrennte Rollen. Die allgemeine Besetzung zeigt beide. Die Szenenzeitachse kann sie zu unterschiedlichen Zeiten führen.

### Eine Rolle, mehrere Darsteller

Mehrere `people`-Einträge mit derselben `characterId`, aber unterschiedlichen `actorId`-Werten sind zulässige Besetzungen oder Altersfassungen. Dieselbe Rolle erscheint dann mit mehreren Karten. Die Szenenzeitachse wählt über den jeweiligen `key`.

### Zwillinge

- Zwillinge erhalten **verschiedene `characterId`- und `actorId`-Werte**. Ähnliche Namen oder Gesichter führen nie zu einer Zusammenführung.
- Die gemeinsame `twinGroup` ist rein deklarativ. Sie kann auf `characters[]` oder `people[]` gesetzt werden.
- Die lokale Gesichtserkennung verwendet für zwei Darsteller derselben `twinGroup` eine strengere Marge von **0,15 statt 0,10** zwischen den beiden besten Schauspielern. Reicht der Abstand nicht, wird der Treffer verworfen. Die Marge gilt nur, wenn beide besten Kandidaten nachweislich zur selben Zwilling-Gruppe gehören.
- Ein Darsteller, der mehrere verschiedene Charaktere spielt, wird nicht über einen Twin-Margin „gelöst“: Seine rollenbezogenen Gesichtstreffer werden verworfen, damit keine der Rollen erzwungen wird. Das betrifft auch Zwillinge, die vom selben Darsteller gespielt werden.
- Zwillinge werden nicht automatisch über Episoden oder Fassungen hinweg zusammengeführt. Innerhalb einer Serie können dieselben Charakter- und Darsteller-IDs in den importierten Folgen-Zeitachsen wiederverwendet werden; das Plugin leitet diese Verknüpfung nicht selbst ab.
- Die Zuordnung einer Szene zu einem Zwilling stammt aus der Zeitachse beziehungsweise dokumentierten Rollendaten. Die Gesichtserkennung ist nur eine Presence-Schätzung und keine Identitätsgarantie.

## 6. Manuelle Zuordnungen

### Admin-Oberfläche

Unter **Titel prüfen, Szenen importieren und Stimmen bearbeiten → Charaktere und Zuordnungen** kann der Betreiber für eine Rolle Charakter-ID, Charaktername, Alternativnamen, Darsteller-ID, Anzeigename, Maskierung, Zuordnungssicherheit, Zwilling-Gruppe und lokales Charakterbild festlegen. Die Felder werden mit den aktuell wirksamen Werten vorbelegt. **Zuordnung speichern** ersetzt die manuelle Überschreibung dieser Rolle; **Überschreibung entfernen** löscht sie. Eine Änderung ersetzt niemals die Szenenzeitachse.

Die Seite zeigt den aktuell wirksamen Zustand in Klartext, etwa „maskiert/kostümiert“ und „Zuordnung geschätzt“. Maskierte Zuordnungen ohne ausdrückliche Bestätigung bleiben als Schätzung sichtbar.

### API

- `GET /SmartXRay/Items/{itemId}/Cast` (Administrator): liefert die aktuellen Einträge und manuellen Überschreibungen.
- `POST /SmartXRay/Items/{itemId}/Cast` (Administrator): speichert eine vollständige Überschreibung für einen vorhandenen Rollenschlüssel. Body:

```json
{
  "key": "hero-a",
  "characterId": "hero",
  "characterName": "Hero",
  "aliases": ["Hero / Person X"],
  "actorId": "demo-a",
  "actorName": null,
  "masked": true,
  "twinGroup": null,
  "assignment": "estimated",
  "characterImage": true
}
```

Felder mit `null` werden nicht erzwungen; `aliases: []` leert die manuellen Alternativnamen. `assignment` ist `confirmed` oder `estimated`; fehlt es, gilt bei maskierten Figuren wieder die sichere Schätzung. Fehlerhafte IDs, mehr als 20 Alternativnamen, unbekannte Rollen oder ungültige Zuordnungswerte ergeben 400.

- `DELETE /SmartXRay/Items/{itemId}/Cast/{key}` (Administrator): entfernt die manuelle Überschreibung.
- Eine manuelle Überschreibung wird gelöscht, wenn dieselbe Rolle durch einen neuen Import eine andere Identität erhält oder die Dateifassung wechselt. So kann eine alte Zuordnung nicht unbemerkt an einer neu belegten Rolle hängen bleiben.

## 7. Charakterbilder

Charakterbilder sind Anzeigebilder, keine biometrischen Referenzen. Sie werden nicht automatisch an die Gesichtserkennung übergeben.

Zulässig ist ein lokales JPEG von 4 Bytes bis 2 MiB unter:

```text
<Jellyfin-DataPath>/smart-xray/characters/<itemId>/<key>.jpg
<Jellyfin-DataPath>/smart-xray/characters/<itemId>/<characterId>.jpg
```

Die erste Variante ist die bisherige rollenbezogene Ablage. Die zweite ermöglicht ein gemeinsames Bild für mehrere Besetzungen/Auftritte desselben Charakters. Der Server prüft Pfad, Dateityp und Magic Bytes; die Bildroute bleibt an die Jellyfin-Sitzung und die Freigabe der Fassung gebunden. Der Client kann keine beliebige URL einschleusen. Fehlt ein Bild, zeigt die Karte Initialen.

## 8. Performance, Sicherheit und Rechte

- **Kein Bibliotheksscan.** Die Erweiterung führt keine neuen Vollscans ein. Die Anzeige, manuelle Zuordnungen und Importe arbeiten bedarfsgesteuert für die aufgerufene Fassung. Die bestehenden Trickplay-, Cache-, Szenen- und Gesichtsfenster-Mechanismen bleiben unverändert.
- **Keine Videodaten nach außen.** Charaktere, Stimmen und Zuordnungen werden lokal aus importierten/manuellem Daten aufgebaut. Videos, Gesichtsbilder, Referenzen und Embeddings verlassen den Server nicht. Die Ergänzung führt keine neue externe Übertragung ein.
- **Externe Metadaten bleiben optional.** TMDB-Anzeige und TMDB-Gesichtsreferenzen behalten ihre bisherigen getrennten Schalter, Rechtehinweise und Fristen. Es gibt keine neue automatische Voice-Actor-Abfrage und keine TMDB-Stimmenableitung.
- **Rechte.** Der Import bestätigt, dass die Daten für diese Fassung zugelassen sind. Das Plugin prüft keine Urheber-, Persönlichkeits- oder Leistungsschutzrechte. Bild- und Stimmdaten können personenbezogene Daten enthalten; der Betreiber muss Herkunft und Nutzungsumfang dokumentieren.
- **Keine Gesichtszusammenführung.** Gesichter werden weder über Rollen noch über Namen zusammengeführt. Der Vergleich bleibt auf vorhandene Referenzen beschränkt; Zwillinge erhalten eine strengere Marge. Die Genauigkeit auf realen Produktionen ist nicht kalibriert und nicht garantiert.
- **Datenminimierung.** Die neue Tabelle speichert nur die manuellen Zuordnungen; sie enthält keine Bilder, Videos, Embeddings oder Stimmprofile. Die Charakterbilder liegen als separate Dateien unter dem genannten Verzeichnis.

## 9. Datenbank, Migration und Kompatibilität

- Das Schema wird additiv auf **`PRAGMA user_version=6`** angehoben. Neu ist nur die Tabelle `cast_edits` (`id`, `key`, `doc`, `updated`) mit Fremdschlüssel auf `media` und Löschkaskade.
- Bestehende Tabellen `media`, `timelines`, `voices`, `jobs`, `face_windows`, `tmdb_cache`, `face_references` und `face_reference_fetches` bleiben unverändert. Bestehende Zeitachsen, Stimmenkorrekturen, Gesichtsfenster und Referenzen werden nicht umgeschrieben.
- Alte Datenbanken werden beim Öffnen additiv migriert. Die vorhandenen Tests für Schema 5 werden auf Schema 6 angepasst; ein Test öffnet eine Datenbank mit Fremdmarke und `user_version=5`, prüft den Erhalt der Daten und die neue Version.
- Alte `smart-xray/1`-Dokumente ohne `characters` und ohne die neuen `people`-Felder bleiben gültig. Die Szenen- und Stimmenausgabe enthält dann die bisherigen Werte; `characterId` entspricht dem Rollen-Schlüssel, `actorId` wird aus dem Namen abgeleitet, die Zuordnung gilt als `confirmed`.
- Eine Sicherung vor dem Upgrade bleibt empfohlen. Ein Downgrade auf eine ältere Plugin-Version ist nicht vorgesehen; die neue Tabelle wird von alten Versionen ignoriert, die alte Version kennt die neuen JSON-Felder nicht.
- Version **0.5.0.0** ist auf `main` mit Tag `v0.5.0.0` veröffentlicht; Paket, Manifest, Prüfsummen und diese Dokumentation wurden gemeinsam aktualisiert. Das bisherige Paket **0.4.1.0** und ältere Releases bleiben als Historie verfügbar.

## 10. Abnahme und Teststand

### Automatisiert geprüft

| Bereich | Prüfinhalt | Ergebnis |
|---|---|---|
| .NET-Gesamtsuite | bisherige Funktionen plus neue Erweiterungen | **123/123 bestanden** mit gesetzten optionalen Fixtures (`X_RAY_FFMPEG`, `SXR_FACE_PROOF_HOME`/`SXR_FACE_PROOF_SCRIPT`); ohne diese Fixtures 120 bestanden und 3 übersprungen. Die übersprungenen Tests werden nicht als bestanden gezählt. |
| Erweiterte Zeitachsen | Charaktere, Aliasse, zwei Darsteller für eine Rolle, zwei Rollen für einen Darsteller, Zwillinge, mehrere Original-/Synchronstimmen | bestanden |
| Sprachwahl | DE, EN, IT, fehlende Sprache, unbekannte Sprache; keine erfundene Synchronstimme; manuelle Korrektur ersetzt nur den Slot | bestanden |
| Masken | domänenspezifische Standard-Schätzung, ausdrückliche Bestätigung, manuelle Überschreibung ohne Bestätigung bleibt Schätzung | bestanden |
| Gesichtssicherheit | Mehrfachrollen-Schauspieler wird keinem Charakter per Gesicht zugeordnet; Zwilling-Marge 0,15; Validierung der Twin-Gruppen; realer Worker-Nachweis mit lokalen Fixtures | bestanden (Marge direkt im Worker-Test geprüft; kein realer Zwilling-Modelldurchlauf und keine kalibrierte Genauigkeit) |
| Manuelle Überschreibungen | Persistenz, Wiederöffnen, Entfernen, Widerruf bei Rollenwechsel und Dateifassungswechsel | bestanden |
| Migration | additive Schema-6-Migration, Erhalt einer Fremdmarke, altes Zeitachsenformat | bestanden |
| Beispieldokumente | die drei ausgelieferten Beispiele lassen sich parsen | bestanden |
| Face-Worker (Python) | 14 Offline-Tests einschließlich Twin-Marge und Protokollvalidierung | bestanden |
| Installer (Syntax, Helfer-Mock, Bash-Sandbox) | Lauf ohne echtes Jellyfin für 0.5.0.0 | **8/8 bestanden**; realer Jellyfin-API-Test übersprungen |
| Player-Webtests | siehe [Web-Player-Dokumentation](Web.md#tests); Ergebnisse werden dort mit diesem Stand geführt | **46/46 bestanden** (13 neu, 33 bestehend) |

### Nicht oder nur eingeschränkt geprüft

- **Kein realer Jellyfin-12.4-Lauf mit neuem Player-Skript und echtem Video** in diesem Änderungslauf; geprüft wurden DOM-Tests mit der Original-Player-HTML und ein simuliertes API-Verhalten. Ein Lauf mit Jellyfin Web 12.4, Edge und einem echten Film bleibt für die Abnahme offen.
- **Kein Laufzeittest in Swiftfin, Jellyfin Android, Streamyfin, Wholphin oder Jellyfin Desktop.** Die Client-Aussagen stammen aus Quellcodeanalyse; nur Jellyfin Web 12.4 ist als getestet ausgewiesen.
- **Keine kalibrierte Gesichtserkennungsgenauigkeit** für kommerzielle Filme, Masken oder Zwillinge. Die Twin-Marge ist eine Sicherheitsregel gegen erzwungene Fehlzuordnungen, keine Garantie.
- **Keine automatische externe Stimmdatenquelle.** Für reale Animationsfilme müssen verifizierte, zulässige Daten importiert oder manuell gepflegt werden. Die Beispiele sind synthetisch.
- **Keine echte Übersetzung der Oberfläche.** Die Web- und Admin-Oberfläche bleiben deutsch; „In scene“ ist die englische Bezeichnung derselben Funktion, keine Sprachumschaltung.

## 11. Grenzen und bewusste Entscheidungen

- Die Integration ist eine Player-Erweiterung für den HTML5-Player, keine Änderung an Jellyfin-Web-Dateien und keine native Client-Erweiterung.
- Ein zusätzlicher Tab in Swiftfin wäre eine App-Änderung; sie ist hier nicht umgesetzt.
- Mehrere Rollen werden nur dann als zusammengehörig erkannt, wenn `actorId` übereinstimmt. Mehrere Darsteller einer Rolle werden nur dann als dieselbe Rolle erkannt, wenn `characterId` übereinstimmt. Bei fehlenden IDs wird bewusst nichts zusammengeführt.
- Die Anzeige kann nur so vollständig sein wie die importierten Daten. Fehlende Stimmen, Charaktere, Aliasse oder Bilder werden nicht ersetzt oder geschätzt.
- RTL-Sprachen, nichtlineare regionale Sprachvarianten und unterschiedliche Synchronstudios derselben Sprache werden weiterhin nicht unterschieden.
