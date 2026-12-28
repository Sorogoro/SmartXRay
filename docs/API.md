# Smart X-Ray API 1

Alle Plugin-Routen liegen unter der konfigurierten Jellyfin-Basis-URL. Die Beispiele verwenden relative Pfade. Authentifizierung über die bestehende Jellyfin-Gerätesitzung mit `Authorization: MediaBrowser Client="…", Device="…", DeviceId="…", Version="…", Token="…"`. Browser verwenden den vorhandenen `ApiClient`. Niemals das zentrale API-Token oder Benutzerzugangsdaten in eine URL schreiben.

Die Medienendpunkte verlangen eine echte Benutzer-ID. Ein Server-API-Key ohne Benutzerkontext reicht für diese Routen nicht aus. Administratorfunktionen verwenden zusätzlich Jellyfins Richtlinie `RequiresElevation`. Unangemeldete Anfragen ergeben 401, fehlende Administratorrechte 403. Bei fehlender Medienfreigabe, unbekannter ID oder deaktivierter Bibliothek gibt es 404. Antworten auf Medienabfragen sind mit `no-store` markiert. Zeiten sind ganzzahlige Millisekunden. Alle Intervalle gelten einschließlich Anfang und ausschließlich Ende.

## Anzeige

`GET /SmartXRay/Items/{itemId}?positionMs=5000&language=deu` liefert JSON für die angefragte Jellyfin-ID. ID als GUID mit oder ohne Bindestriche. Die Position darf die Laufzeit nicht überschreiten. Ohne Position liefert die Route die allgemeine Besetzung einschließlich der Schlüssel für den Editor. Bei aktivem Player die Haupt-ID übergeben. Der Server gleicht Benutzer, Gerät und gemeldete Wiedergabe ab und prüft die tatsächliche Fassung. Solange bei mehreren Fassungen die Zuordnung unklar ist, gibt es allgemeine Besetzung. Clients ohne Sitzungsmeldung können eine bekannte eigenständige Fassung anfragen.

Ein explizites `language` aus der gewählten Tonspur hat Vorrang. Ohne dieses Feld verwendet der Server den gemeldeten `AudioStreamIndex` des passenden Geräts. Unbekannte oder nicht gemeldete Sprache ergibt keine Synchronstimme. Die Angabe bezeichnet die Audiosprache, unabhängig von Oberflächensprache und Untertiteln.

Beispiel mit [Film.smartxray.json](../examples/Film.smartxray.json)

```json
{
  "itemId": "0123456789abcdef0123456789abcdef",
  "inScene": true,
  "startMs": 2000,
  "endMs": 9000,
  "language": "de",
  "edition": "Demo, 40 Sekunden",
  "entries": [{
    "key": "mira", "name": "Mira", "role": "Navigatorin",
    "originalVoice": "Ena Hoshi", "dubVoice": "Lea Winter",
    "imageId": null, "characterImageId": null,
    "source": "Fiktiver Testdatensatz", "confidence": 1.0,
    "originalSource": "Demo-Originalabspann", "dubSource": "Demo-Abspann DE"
  }],
  "tmdb": false
}
```

`startMs` und `endMs` grenzen die aktuelle Kombination der Personen ein. Beim Sprung aus dem Intervall sofort neu laden, bei einem Spurwechsel auch innerhalb des Intervalls. Bei `inScene=false` niemals „In dieser Szene“ anzeigen. Eine leere Besetzung ist möglich. Der erste Abruf kann eine Hintergrundaufgabe für Begleitdateien, den Szenenkatalog oder – bei aktivierter TMDB-Anzeige – TMDB anstoßen; die lokale Gesichtserkennung wird dadurch nicht gestartet. `imageId` ist eine Jellyfin-Personen-ID aus der zugelassenen Besetzung. `characterImageId="local"` verweist auf `GET /SmartXRay/Items/{itemId}/Characters/{key}/Image`. Die Route liefert ein lokales JPEG bis 2 MiB oder 404. `characterImageId="tmdb"` kennzeichnet optionale TMDB-Zusatzporträts, die dieselbe Route serverseitig lädt; siehe [TMDB-Anzeige](#tmdb-anzeige-optional). Die ID aus der Antwort verwenden. [Bildablage](Web.md#verwaltung)

Bei aktivierter lokaler Gesichtserkennung können für Fassungen ohne Zeitachse zusätzlich geschätzte Auftritte erscheinen. Deren `source` trägt das Präfix `Lokaler Gesichtsabgleich · ` und nennt die Bildquelle, etwa `Trickplay` oder `FFmpeg`. `confidence` ist in diesem Fall die Kosinus-Ähnlichkeit des besten Porträtvergleichs und keine Wahrscheinlichkeit. Die Anzeige verwendet dafür `faceThreshold`, nicht `minConfidence`. Ohne aktivierte Gesichtserkennung werden gespeicherte Schätzungen nicht ausgeliefert. Eine Zeitachse mit mindestens einem Auftritt hat Vorrang. Eine Zeitachse mit leerer `scenes`-Liste kann mit Schätzungen zusammengeführt werden; die Schätzungen bleiben außerhalb von `timelines` gespeichert. Ein `GET` auf diese Route löst keine Gesichtserkennung aus.

## Lokale Gesichtserkennung

`POST /SmartXRay/Items/{itemId}/Faces?positionMs=87000` fordert die Prüfung des 60-Sekunden-Fensters an, das diese Position enthält. `positionMs` ist optional und standardmäßig 0; der Wert muss kleiner als die Laufzeit sein. Die Route verlangt Administratorrechte (`RequiresElevation`) und wertet keinen Request-Body aus. Sie liefert weder Bilder noch Gesichtsausschnitte oder Einbettungsvektoren zurück.

| Status | Ergebnis |
|---|---|
| 202 | Das Fenster ist zur lokalen Prüfung vorgemerkt. |
| 204 | Für das Fenster liegt bereits ein gültiges Ergebnis vor; derzeit ist keine neue Prüfung vorgemerkt. |
| 400 | Position negativ oder mindestens so groß wie die Laufzeit. |
| 401 | Nicht angemeldet. |
| 403 | Keine Administratorrechte. |
| 404 | Fassung unbekannt, für den Benutzer oder die freigegebene Bibliothek nicht verfügbar, Plugin deaktiviert oder Einstellungen ungültig. |
| 409 | Erst nach erfolgreicher Katalogauflösung: Gesichtserkennung nicht aktiviert oder Einrichtung fehlt, keine Besetzung, kein auffindbares lokales Porträt, ein Shortcut bzw. keine lokale Datei, oder zur Fassung ist bereits eine Zeitachse mit Auftritten vorhanden. |

Das Fenster beginnt bei `floor(positionMs / 60000) * 60000` und endet bei `min(start + 60000, Laufzeit)`. Es wird ausschließlich Hintergrundarbeit vorgemerkt; die HTTP-Antwort wartet weder auf Bilddekodierung noch auf Modellinferenz. Pro Datei hält die Warteschlange höchstens ein automatisch vorgemerktes Fenster. Ein Positionssprung merkt keine dazwischenliegenden Minuten vor. Eine manuelle Anforderung übernimmt ein bereits vorgemerktes automatisches Fenster derselben Minute; umgekehrt bleibt ein manuelles Fenster bestehen. Beim Vormerken wird zuerst die normale Quellenprüfung angestoßen. Eine Zeitachse mit Auftritten verhindert die Prüfung und hat Vorrang.

Zusätzlich kann die tatsächliche Wiedergabe bei aktivierter Funktion ein Fenster vormerken: beim Wiedergabestart und bei Fortschrittsmeldungen einer nicht pausierten, nicht automatisierten Sitzung. Dafür muss die Anzeige nicht geöffnet sein. Weitere aktive Streams, eine laufende Drosselung oder ein bereits arbeitender Worker können die Ausführung verzögern. Ein Abruf der Anzeige-Route gehört nicht zu den Auslösern.

Ein abgeschlossenes Fenster mit mindestens einem Treffer wird für 30 Tage, eines ohne Treffer für 24 Stunden nicht automatisch erneut vorgemerkt. Eine erneute manuelle Anforderung kann ein Fenster ohne Treffer unabhängig von dieser Frist wieder vormerken. Bei unveränderten Einstellungen und einem noch gültigen Ergebnis ohne ausstehende Prüfung antwortet die Route mit 204. Änderungen an `faceThreshold` oder `faceFfmpeg` können eine erneute Prüfung auslösen. Die tatsächliche Ausführung ist in [Architektur](Architektur.md#lokale-gesichtserkennung) beschrieben; Einrichtung und Betrieb in [Gesichter](Gesichter.md).

## TMDB-Anzeige (optional)

Ist `tmdb` aktiviert und serverseitig ein gültiger Schlüssel vorhanden, kann die Anzeige um Besetzungsangaben und Porträts aus TMDB ergänzt werden. Die Funktion ist standardmäßig aus, dient ausschließlich der Anzeige und liefert keine Szenenzeiten, Sprachrollen oder Gesichtsreferenzen. TMDB-Daten werden nicht in `media.credits` oder `Media.Cast` geschrieben und nicht für die Gesichtserkennung verwendet. Einzelheiten und die Pflichten aus den TMDB-API-Bedingungen stehen in [TMDB.md](TMDB.md).

Zusätzliche Einträge erscheinen in der allgemeinen Besetzung, wenn an der angefragten Position kein Szeneneintrag aktiv ist. Sie haben einen Schlüssel `tm-<tmdbPersonId>-<roleHash>`, `imageId: null`, `characterImageId: "tmdb"`, keine Stimmen und keine Auftrittszeiten. Pro TMDB-Person gibt es höchstens einen Eintrag, insgesamt höchstens 100. Lokale Jellyfin-Credits und Zeitachsen-Credits haben Vorrang; ein bereits vorhandener Name wird nicht um ein TMDB-Porträt ergänzt. Bei aktiven Szeneneinträgen enthält die Antwort wie bisher nur die Szenenmitglieder.

`tmdb` ist `true`, wenn die aktuell gelieferte Eintragsliste mindestens einen TMDB-Zusatzeintrag enthält; sonst `false`. Die Spieler-Anzeige verwendet dieses Feld für den Attributionshinweis. Ein Zusatzeintrag wird über `GET /SmartXRay/Items/{itemId}/Characters/{key}/Image` bebildert. Die Route prüft Anmeldung und Zugriff auf die Fassung und lädt ein fehlendes TMDB-Porträt erst bei Bedarf serverseitig herunter. Der Client erhält keine TMDB-Bild-URL. Bei fehlendem Bild oder Fehler antwortet die Route mit 404. Für lokale Einträge bleibt es beim bisherigen Verhalten.

TMDB nutzt die vorhandenen Hintergrundjobs und hat keine eigene Warteschlange und keinen Bibliotheksscan. Ein Abruf wird für Filme und Episoden ausgelöst, wenn ein normaler Job für einen geöffneten oder gespielten Titel läuft. Die Schlüssel werden nie über Einstellungen, API-Antworten oder Logs ausgegeben. Das Aktivieren oder Speichern der Einstellungen setzt eine bestehende 401/403-Sperre zurück und invalidiert die Ansichten. Zwischengespeicherte TMDB-Daten werden nach 180 Tagen nicht mehr verwendet und bei der nächsten Bereinigung entfernt. [Cache und Fehlerbehandlung](TMDB.md#cache-fristen-und-bereinigung)

## Import und Korrekturen

`POST /SmartXRay/Items/{itemId}/Import` nimmt einen JSON-Body mit maximal 4 MiB entgegen, ohne Multipart. Administratoren bestätigen mit dem Import, dass die Daten für diese Fassung freigegeben und korrekt zugeordnet sind. Eine erfolgreiche Ersetzung ist atomar. Eine spätere Änderung einer Neben-Datei hat gegenüber einem direkten Administratorimport keinen Vorrang.

| Status | Ergebnis |
|---|---|
| 204 | Direkt importiert |
| 202 | Bildabgleich vorgemerkt. Nur bestätigte Intervalle werden nach Abschluss sichtbar. |
| 400 | Ungültige Struktur, ID, Zeitangaben oder fehlende Anker |
| 409 | Erforderliche lokale Analyse aus oder Datei während der Anfrage geändert |
| 413 | Anfrage zu groß, kann auch als 400 bei begrenztem Stream zurückkommen |

**Eigenes Format** `smart-xray/1`

| Feld | Inhalt |
|---|---|
| `format`, `edition`, `durationMs`, `source` | Feste Formatkennung, eindeutige Bezeichnung der Referenzfassung, Dauer größer null bis 48 Stunden, Herkunft |
| `mediaId` | Optional lokal, extern Pflicht. Beispiele sind `movie:tmdb:123`, `episode:imdb:tt789` und `episode:tvdb:456`. Muss zu den IDs der Datei passen. Keine Serien-ID als Episoden-ID verwenden. |
| `people` | 1 bis 1.000 Einträge mit `key`, `name`, optional `role`, `voices` und `characterImage`. Schlüssel je Dokument eindeutig, 1 bis 80 ASCII-Buchstaben, Ziffern, Bindestrich oder Unterstrich. Präfix `jf-` ist reserviert. Keine frei wählbare Bild-URL. |
| `voices` | Bis 80 Einträge pro Rolle mit `language`, `name`, `original` als explizitem Boolean und `source`. Eine Originalstimme, pro normalisierter Sprache höchstens eine Synchronstimme. |
| `scenes` | Bis 50.000 belegte Auftritte, auch überlappend. `startMs`, `endMs`, `key` einer Person, `confidence` von 0 bis 1, optional eigene `source`. Leere Bereiche bleiben unbekannt. Höchstens 256 gleichzeitig aktive Einträge, maximal 500.000 aufsummierte aktive Einträge über alle Intervallgrenzen. |
| `requireSync`, `anchors` | Für abweichende oder unsichere Fassungen `true` setzen. Bei einer Abweichung über 250 ms oder zentralem Import ist Abgleich zwingend. Dann mindestens drei aufsteigende Anker, höchstens 20.000 mit `atMs` und 16-stelligem hexadezimalen `hash`. [Algorithmus und CLI](Analyse.md) |
| `license` | Bei zentraler Herkunft Pflicht. Die Angabe dokumentiert die erlaubte Nutzung. Die Rechteprüfung liegt beim Betreiber. |

Die Version 1 des vorhandenen Jellyfin-X-Ray-Ergebnisdokuments wird über `clusters` erkannt. Erforderlich sind u. a. `version=1`, `duration` in Sekunden und `media.size` sowie `media.modifiedUtc` in UTC mit exakter Übereinstimmung. Übernommen werden bekannte Personen und Auftrittsintervalle samt Konfidenz. Die geglättete REST-Antwort des anderen Plugins und seine binären Fortschrittsdateien sind keine Importformate. Ohne passende Dateiversion werden Altdaten abgewiesen.

`POST /SmartXRay/Items/{itemId}/Voice` speichert eine Korrektur und liefert 204. Unbekannte Rolle oder unzulässige Eingabe ergibt 400. Beispiel

```json
{"key":"mira","language":"it","name":"Lia Neve","original":false}
```

Leerer Name entfernt die betreffende manuelle Angabe. Bei der Originalstimme gibt es nur einen Eintrag. Sprachcodes wie `de-DE`, `deu` und `ger` werden auf `de` abgebildet. Regionsvarianten und mehrere Synchronstudios derselben Sprache werden in dieser Version nicht unterschieden.

## Administration

`GET /SmartXRay/Admin` liefert `settings`, `libraries` als Liste von `id` und `name`, `stats` und `tmdb` als Objekt mit `ready` und `keySource`. `hits` und `misses` zählen Zugriffe auf bereits aufbereitete Ansichten seit Serverstart. `titles`, `withScenes`, `missing` und `pending` zählen erfasste Fassungen, Fassungen mit gespeicherten Auftritten oder gespeicherten Gesichtsergebnissen, die Differenz und offene Arbeiten. `pending` ist die Summe aus offenen normalen Aufträgen und vorgemerkten Gesichtsfenstern. `bytes` enthält SQLite samt Journaldateien. `workingSetMb` und `cpuSeconds` betreffen den gesamten Jellyfin-Prozess ohne FFmpeg- und Worker-Kindprozesse. `activeStreams` zählt aktive, nicht pausierte Sitzungen. `remoteReady` prüft nur das Vorhandensein einer syntaktisch zulässigen URL und eines Tokens.

Für die Gesichtserkennung meldet `faceReady`, ob Worker-Skript, Python-Interpreter und beide Modelldateien vorhanden sind. Das ist keine Aussage über eine erfolgreiche Modellinitialisierung oder Inferenz. `faceWindows` zählt abgeschlossene 60-Sekunden-Fenster, `faceMatches` die darin gespeicherten Auftrittsintervalle. Ein geprüftes Fenster ohne Treffer zählt bei `faceWindows`, nicht bei `faceMatches`.

Für TMDB meldet `tmdb.ready`, ob ein formal gültiger Schlüssel vorhanden und aktuell nicht als abgelehnt markiert ist; das ist kein Live-Test. `tmdb.keySource` ist `missing`, `environment`, `jellyfin-plugin` oder `invalid`. Die Statuswerte sind unabhängig von `settings.tmdb`; erst die Aktivierung lässt Abrufe und Anzeige zu. Der Schlüssel wird nicht ausgegeben. [Schlüsselquellen und Status](TMDB.md#schlüsselquellen-und-status)

`POST /SmartXRay/Admin` ersetzt die Einstellungen mit dem vollständigen `settings`-Objekt, ohne äußeren Umschlag. 204 bei Erfolg, 400 bei unzulässigen Werten. Standardwerte

```json
{
  "enabled": true, "libraryIds": [], "sidecars": true, "remote": false,
  "tmdb": false, "localAnalysis": false, "faceRecognition": false, "faceFfmpeg": false,
  "faceThreshold": 0.55, "faceRamMb": 512,
  "cpuThreads": 1, "ramMb": 256, "hardware": false,
  "gpuIndex": 0, "dutyPercent": 60, "throttle": true,
  "minConfidence": 0.85, "requestsPerMinute": 6
}
```

Eine leere Liste aktiviert alle Bibliotheken. Sonst nur GUIDs der gewählten Bibliotheken senden. Grenzen sind 1–8 Threads, 64–2.048 MiB, GPU-Index 0–7, 10–100 % aktive FFmpeg-Zeit, Zuverlässigkeit 0,50–1,00, 1–60 zentrale Anfragen pro Minute, eine Gesichtsschwelle von 0,50–0,85 und 256–2.048 MiB für den Gesichts-Worker. `faceRamMb` begrenzt den Python-Worker und den dekodierten Trickplay-Bogen, nicht den gesamten Jellyfin-Prozess. `faceThreshold` ist eine Kosinus-Schwelle und keine Prozentangabe zur Erkennungssicherheit.

Die lokale Gesichtserkennung ist standardmäßig aus. `faceRecognition=false` entfernt vorgemerkte Gesichtsfenster und blendet gespeicherte Schätzungen aus Medienantworten aus; abgeschlossene Fenster bleiben gespeichert und können nach erneutem Aktivieren wieder erscheinen. `faceFfmpeg` wird nur wirksam, wenn die Gesichtserkennung aktiv ist. `tmdb=false` stoppt neue TMDB-Abrufe und blendet gespeicherte TMDB-Zusatzeinträge aus; die Daten bleiben bis zur Bereinigung im Cache. Jedes Speichern der Einstellungen setzt eine TMDB-401/403-Sperre zurück und invalidiert die aufbereiteten Ansichten. Das Abschalten einer Quelle stoppt neue Abrufe. Bereits lokal gespeicherte Zuordnungen bleiben nutzbar.

Die separate [Katalog-API](Dienst.md) hat eigene individuelle Tokens und keinen Zugriff auf Jellyfin. Ein Katalog-Token kann keinen dieser Plugin-Endpunkte authentifizieren.
