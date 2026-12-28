[English](API.en.md) · **Deutsch** · [Zur Startseite](../README.de.md)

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
  "tmdb": false,
  "estimated": false
}
```

`startMs` und `endMs` grenzen die aktuelle Kombination der Personen ein. Beim Sprung aus dem Intervall sofort neu laden, bei einem Spurwechsel auch innerhalb des Intervalls. Bei `inScene=false` niemals „In dieser Szene“ anzeigen. Eine leere Besetzung ist möglich. Der erste Abruf kann eine Hintergrundaufgabe für Begleitdateien, den Szenenkatalog oder – bei aktivierter TMDB-Anzeige – TMDB anstoßen; die lokale Gesichtserkennung wird dadurch nicht gestartet. `estimated` ist `true`, wenn die aktuell gelieferten Szeneneinträge aus lokalen Gesichtsschätzungen stammen (einschließlich geschätzter TMDB-Zusatzpersonen); für allgemeine Besetzung und importierte Zeitachsen ist der Wert `false`. `imageId` ist eine Jellyfin-Personen-ID aus der zugelassenen Besetzung. `characterImageId="local"` verweist auf `GET /SmartXRay/Items/{itemId}/Characters/{key}/Image`. Die Route liefert ein lokales JPEG bis 2 MiB oder 404. `characterImageId="tmdb"` kennzeichnet optionale TMDB-Zusatzporträts, die dieselbe Route serverseitig lädt; siehe [TMDB-Anzeige](#tmdb-anzeige-optional). Die ID aus der Antwort verwenden. [Bildablage](Web.md#verwaltung)

Bei aktivierter lokaler Gesichtserkennung können für Fassungen ohne Zeitachse zusätzlich geschätzte Auftritte erscheinen. Deren `source` trägt das Präfix `Lokaler Gesichtsabgleich · ` und nennt die Bildquelle, etwa `Trickplay` oder `FFmpeg`. `confidence` ist in diesem Fall die Kosinus-Ähnlichkeit des besten Porträtvergleichs und keine Wahrscheinlichkeit. Die Anzeige verwendet dafür `faceThreshold`, nicht `minConfidence`. Ohne aktivierte Gesichtserkennung werden gespeicherte Schätzungen nicht ausgeliefert. Eine Zeitachse mit mindestens einem Auftritt hat Vorrang. Eine Zeitachse mit leerer `scenes`-Liste kann mit Schätzungen zusammengeführt werden; die Schätzungen bleiben außerhalb von `timelines` gespeichert. Ein `GET` auf diese Route löst keine Gesichtserkennung aus.

## In-Szene, Charaktere und Stimmen (unveröffentlicht)

Die unveröffentlichte Erweiterung ergänzt optionale Charakterdaten und manuelle Besetzungskorrekturen. Bestehende Felder und `smart-xray/1`-Dokumente bleiben gültig. Die vollständige Funktions-, Rechte- und Abnahmebeschreibung steht in der [Anleitung zu In-Szene, Charakteren und Stimmen](Szenen.md).

Jeder Eintrag von `GET /SmartXRay/Items/{itemId}` enthält zusätzlich:

| Feld | Bedeutung |
|---|---|
| `characterId` | Wirksame Charakter-ID. Bei Alt-Dokumenten ohne Charakterdaten entspricht sie dem Rollenschlüssel. Mehrere Einträge mit demselben Wert sind Besetzungen/Auftritte einer Rolle. |
| `characterName` | Wirksamer kanonischer Charakter-/Rollenname. `role` trägt zur Anzeigekompatibilität denselben Wert. |
| `characterAliases` | Alternativnamen aus Charakterdaten und/oder dem Eintrag, dedupliziert; kann leer sein. |
| `masked` | `true` für einen maskierten oder vollständig kostümierten Charakter. Das belegt keinen Darsteller. |
| `twinGroup` | Belegte Zwilling-Gruppe oder `null`. Charaktere derselben Gruppe bleiben getrennt. |
| `actorId` | Wirksame Darstelleridentität. Mehrere Rollen eines Darstellers teilen sie. Ohne ausdrückliche ID wird sie aus dem normalisierten Namen abgeleitet. |
| `assignmentCertainty` | `confirmed` oder `estimated`. Eine maskierte Zuordnung ohne ausdrücklichen Wert ist `estimated`. Das beschreibt die Rollen-/Darstellerzuordnung. `estimated` im Ergebnis kennzeichnet davon unabhängig die Gesichtsherkunft der Szenenanwesenheit. |
| `originalVoices[]` | Alle belegten Originalstimmen. Jeder Eintrag hat `language`, `name`, `original`, `source`. |
| `dubVoices[]` | Alle belegten Synchronstimmen für die aktive Sprache. Ohne gemeldete Sprache oder passende Angabe leer. |

`originalVoice`, `dubVoice`, `originalSource` und `dubSource` enthalten weiterhin die erste Stimme und ihre Quelle für ältere Clients. Eine zweite Synchronstimme derselben Sprache steht nur in `dubVoices[]`. Stimmen werden nie aus Namen, Rollen, Audiodaten oder TMDB abgeleitet. Exakte doppelte Angaben werden beim Import abgelehnt.

Manuelle Besetzungskorrekturen werden getrennt von der Szenenzeitachse geführt:

- `GET /SmartXRay/Items/{itemId}/Cast` (`RequiresElevation`) liefert `{ "itemId", "entries", "edits" }`: die Einträge der allgemeinen Besetzung mit den obigen Feldern und die gespeicherten manuellen Überschreibungen.
- `POST /SmartXRay/Items/{itemId}/Cast` (`RequiresElevation`) speichert eine vollständige Überschreibung für eine vorhandene besetzte Rolle. Beispiel-Body:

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

`null` erzwingt keinen Wert; `aliases: []` leert die manuellen Alternativnamen. `assignment` ist `confirmed` oder `estimated`. Ohne Angabe gilt bei maskierten Figuren wieder die Schätzung. Unbekannte Rollenschlüssel, ungültige IDs, mehr als 20 Alternativnamen, zu lange Namen oder ungültige Zuordnungswerte ergeben 400. Für den Body gelten die üblichen Request-Grenzen.
- `DELETE /SmartXRay/Items/{itemId}/Cast/{key}` (`RequiresElevation`) entfernt die Überschreibung; 204 bei Entfernung, 404 bei unbekannter Rolle/Überschreibung. Überschreibungen werden außerdem entfernt, wenn ein Ersatzimport der Rolle eine andere Identität gibt oder die Dateifassung wechselt.

Ein Darsteller, der mehreren unterschiedlichen Charakteren zugeordnet ist, gilt für die gesichtsbasierte Szenenanzeige als mehrdeutig: Gespeicherte Gesichtstreffer dieses Darstellers werden keiner dieser Rollen zugeordnet; die allgemeine Besetzung bleibt. Zwillinge mit verschiedenen Darstellern werden mit einer höheren Worker-Marge von 0,15 abgeglichen, wenn beide besten Kandidaten derselben belegten `twinGroup` angehören; andernfalls wird der Treffer verworfen. Rechte, Quellen-Gates und Aufbewahrung der Referenzen ändern sich dadurch nicht. Siehe [Architektur](Architektur.md#charaktere-stimmen-und-zwillinge-unveröffentlicht).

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
| 409 | Erst nach erfolgreicher Katalogauflösung: Gesichtserkennung nicht aktiviert oder Einrichtung fehlt, weder lokale Besetzung noch – bei aktivierter TMDB-Anzeige, vollständigem TMDB-Referenz-Gate und vorhandenen Anzeige-Credits – TMDB-Zusatzpersonen als Kandidaten vorhanden, ein Shortcut bzw. keine lokale Datei, oder zur Fassung ist bereits eine Zeitachse mit Auftritten vorhanden. |

Das Fenster beginnt bei `floor(positionMs / 60000) * 60000` und endet bei `min(start + 60000, Laufzeit)`. Es wird ausschließlich Hintergrundarbeit vorgemerkt; die HTTP-Antwort wartet weder auf Bilddekodierung noch auf Modellinferenz. Pro Datei hält die Warteschlange höchstens ein automatisch vorgemerktes Fenster. Ein Positionssprung merkt keine dazwischenliegenden Minuten vor. Eine manuelle Anforderung übernimmt ein bereits vorgemerktes automatisches Fenster derselben Minute; umgekehrt bleibt ein manuelles Fenster bestehen. Beim Vormerken wird zuerst die normale Quellenprüfung angestoßen. Eine Zeitachse mit Auftritten verhindert die Prüfung und hat Vorrang.

Seit 0.4.0.0 wird ein manueller Auftrag nicht mehr allein deshalb abgelehnt, weil kein lokales Porträt auffindbar ist. Der Dienst löst die Referenzen erst bei der Ausführung des Fensters auf (siehe [Gesichtsreferenzen](#gesichtsreferenzen-ab-0400)). Fehlen nutzbare Referenzen oder sind alle Referenzbilder für den Worker ungeeignet, läuft das Fenster ohne Treffer durch und zählt als geprüft; die Anzeige bleibt bei der allgemeinen Besetzung. Für den Abgleich werden bis zu **64 Referenzbilder** von bis zu **64 Schauspielern** verwendet (bis zu 8 gespeicherte Referenzen pro Identität insgesamt, Jellyfin-/Altbestandskopien zählen mit; fair per Round-Robin verteilt). Die Marge von 0,10 gilt zwischen Schauspielern, nicht zwischen Bildern desselben Schauspielers. Schwelle und Evidenzregeln bleiben unverändert.

Zusätzlich kann die tatsächliche Wiedergabe bei aktivierter Funktion ein Fenster vormerken: beim Wiedergabestart und bei Fortschrittsmeldungen einer nicht pausierten, nicht automatisierten Sitzung. Dafür muss die Anzeige nicht geöffnet sein. Weitere aktive Streams, eine laufende Drosselung oder ein bereits arbeitender Worker können die Ausführung verzögern. Ein Abruf der Anzeige-Route gehört nicht zu den Auslösern.

Ein abgeschlossenes Fenster mit mindestens einem Treffer wird für 30 Tage, eines ohne Treffer für 24 Stunden nicht automatisch erneut vorgemerkt. Eine erneute manuelle Anforderung kann ein Fenster ohne Treffer unabhängig von dieser Frist wieder vormerken. Bei unveränderten Einstellungen und einem noch gültigen Ergebnis ohne ausstehende Prüfung antwortet die Route mit 204. Änderungen an `faceThreshold`, `faceFfmpeg`, `faceRecognition` oder den Referenzquellen verwerfen alle Gesichtsfenster; ein erneutes Anfordern merkt sie neu vor. Die tatsächliche Ausführung ist in [Architektur](Architektur.md#lokale-gesichtserkennung) beschrieben; Einrichtung und Betrieb in [Gesichter](Gesichter.md).

## Gesichtsreferenzen (ab 0.4.0.0)

Referenzbilder sind die Vorlagen für den lokalen Gesichtsabgleich. Die folgenden Routen verwalten sie, verlangen Administratorrechte (`RequiresElevation`) und liefern ausschließlich Metadaten – keine Serverpfade, keine Bildbytes und keine Schlüssel. Einrichtung, Rechte, Grenzen und die Bedienung im Dashboard stehen in [Gesichter.md](Gesichter.md); die rechtliche Einordnung in [TMDB.md](TMDB.md).

**Identitäten.** `tmdb:<personId>` (bevorzugt, wenn die Jellyfin-Person eine gültige TMDB-ID hat; TMDB-Zusatzpersonen haben ebenfalls diese Form), sonst `jf:<32hex>` (Jellyfin-Personen-ID ohne Bindestriche) oder `name:<32hex>` (stabiler Hash des normalisierten Namens). Hexzeichen werden in Kleinbuchstaben normalisiert; `tmdb:` akzeptiert nur eine positive Ganzzahl mit höchstens zehn Ziffern. Ungültige Identitäten ergeben 400.

### GET /SmartXRay/Items/{itemId}/References

Liefert `FaceReferenceView` für die aufgelöste Fassung. 404, wenn der Titel für den Benutzer nicht auflösbar ist.

```json
{
  "itemId": "0123456789abcdef0123456789abcdef",
  "jellyfinEnabled": true,
  "tmdbEnabled": false,
  "tmdbPermitted": false,
  "tmdbConfigured": false,
  "maxReferencesPerActor": 8,
  "windows": {
    "pending": 1, "completed": 2, "withMatches": 1,
    "lastStartMs": 60000, "lastMatches": 1,
    "lastSource": "Lokaler Gesichtsabgleich · Trickplay",
    "lastOutcome": "matched", "lastReferenceCount": 4, "lastReferenceTotal": 6,
    "lastUsableFrames": 9, "lastFrameTotal": 12
  },
  "actors": [{
    "identity": "tmdb:12345",
    "name": "Beispiel Person",
    "role": "Beispielrolle",
    "key": "jf-…",
    "jellyfinId": "0123456789abcdef0123456789abcdef",
    "tmdbId": 12345,
    "inJellyfin": true,
    "inTmdb": true,
    "sources": ["jellyfin"],
    "references": [{
      "id": null,
      "source": "jellyfin",
      "rights": "library-origin-unverified",
      "bytes": 123456,
      "expires": null,
      "note": null
    }],
    "gaps": []
  }]
}
```

| Feld | Bedeutung |
|---|---|
| `jellyfinEnabled` / `tmdbEnabled` | Gespeicherte Einstellungen `faceJellyfinReferences` bzw. `faceTmdbReferences`. |
| `tmdbPermitted` | Nur die Umgebungs-Selbstauskunft: `SMARTXRAY_TMDB_FACE_REFERENCES=1` ist gesetzt. Das ist **kein** Nachweis einer schriftlichen Sondervereinbarung. |
| `tmdbConfigured` | Ein formal gültiger TMDB-Schlüssel ist vorhanden (kein Live-Test). Das vollständige TMDB-Referenz-Gate liegt nur vor, wenn `tmdbEnabled`, `tmdbPermitted` und `tmdbConfigured` gemeinsam wahr sind. |
| `maxReferencesPerActor` | Feste Obergrenze von 8 gespeicherten Referenzen pro Identität. |
| `windows` | Zusammenfassung der lokalen 60-Sekunden-Fenster der Fassung: `pending` (vorgemerkt oder in Arbeit), `completed` (abgeschlossen), `withMatches` (abgeschlossen mit mindestens einem Treffer). `lastStartMs` und `lastMatches` beschreiben das zuletzt abgeschlossene Fenster (Fensterbeginn in ms, Zahl der Treffer); `lastSource` nennt die Bildquelle, sofern Treffer vorliegen. Bei einem abgeschlossenen Fenster ohne Treffer kann `lastSource` daher `null` sein, während `lastOutcome` und die Referenzzähler gesetzt sind. Fehlt `lastStartMs`, liegt noch kein abgeschlossenes Fenster vor. `lastOutcome` ist ein stabiler Befundcode des zuletzt abgeschlossenen Fensters, `lastReferenceCount`/`lastReferenceTotal` die für den Abgleich nutzbaren bzw. vorgesehenen Referenzbilder, `lastUsableFrames`/`lastFrameTotal` die vom Lauf gemeldeten verwertbaren bzw. untersuchten Beobachtungen. In Abbruch- und Sonderfällen (z. B. `no_usable_references`, `cancelled`, `no_frames`) sind diese Zähler Diagnosewerte und können 0 oder die Gesamtzahl enthalten. Alle Felder sind Metadaten; es werden keine Bilder, Vektoren, Pfade oder Freitexte geliefert. |
| `actors[]` | Kandidaten der Fassung: lokale Jellyfin-Besetzung nach Schauspieler gruppiert; TMDB-Zusatzpersonen aus dem Anzeige-Cache nur bei aktiver TMDB-Anzeige und vollständigem TMDB-Referenz-Gate. `key` ist der kanonische Schlüssel des ersten Credits, `jellyfinId` die Personen-ID als 32 Hexzeichen (oder `null`), `tmdbId` die TMDB-Personen-ID (oder `null`). `inJellyfin`/`inTmdb` zeigen die Herkunft. |
| `sources[]` | Nutzbare Quellen des Schauspielers, sortiert nach `operator`, `tmdb`, `jellyfin`, `jellyfin-cache`. |
| `references[]` | Nur aktuell nutzbare Referenzen (nicht abgelaufen, Quelle aktiv). `id` ist die löschbare Referenz-ID für `operator` und `tmdb`; für `jellyfin` und `jellyfin-cache` ist `id` `null`. `rights` ist `operator-confirmed`, `tmdb-written-permission-attested` oder `library-origin-unverified`; `expires` ist ein Unix-Zeitpunkt in Sekunden oder `null` (kein Ablauf). Es werden weder Dateinamen noch Pfade oder Bytes ausgegeben. |
| `gaps[]` | Nur wenn **keine** nutzbare Referenz vorhanden ist. `no_references` ist immer enthalten. Dazu kommen nur die Quellen, die den Schauspieler tatsächlich versorgen könnten: für lokale Jellyfin-Akteure ein Jellyfin-Grund (`jellyfin_disabled`, `jellyfin_image_missing`), für Akteure mit TMDB-ID ein TMDB-Grund (`tmdb_disabled`, `tmdb_permission`, `tmdb_key_missing`, `tmdb_not_fetched`, `tmdb_fetch_pending`, `tmdb_image_missing`). `tmdb_not_fetched` bedeutet: für diese Person ist noch kein Abrufversuch vermerkt. `tmdb_fetch_pending` bedeutet: ein Versuch ist vermerkt, die Galerie ist aber noch nicht vollständig nutzbar (z. B. Teilabruf, laufender cooldown oder kein Bild gespeichert). `tmdb_image_missing` bedeutet: die letzte Galerie-Abfrage ergab keine gültigen Profile (leere oder 404-Galerie). Eine reine TMDB-Zusatzperson meldet nie einen Jellyfin-Grund; ein lokaler Akteur ohne TMDB-ID meldet keinen TMDB-Grund. |

Die Route ist nicht nebenwirkungsfrei: Bei eingeschalteter Quelle `faceJellyfinReferences` werden fehlende Jellyfin-/Altbestandsbilder bei Bedarf lokalisiert und als verwaltete Referenzen abgelegt (siehe unten). Werden dabei neue Referenzen übernommen, eine abgelaufene oder eine beschädigte Referenz entfernt, werden abgeschlossene Gesichtsfenster verworfen (vorgemerkte und laufende bleiben). Ist zusätzlich die TMDB-**Anzeige** aktiv und ein Schlüssel vorhanden, aktualisiert die Route zuerst den Anzeige-Cache der Credits für den Titel (`Tmdb.EnsureAsync`); dabei kann ein Anzeige-Abruf an `api.themoviedb.org` erfolgen. TMDB-**Referenzbilder** werden von dieser Route nie geladen.

**Befundcodes in `windows.lastOutcome`.** `matched` (mindestens ein bestätigter Treffer), `no_confirmation` (verwertbare Beobachtungen vorhanden, aber keine zwei bestätigenden im Abstand von 0,5–12 s), `few_observations` (weniger als zwei verwertbare Beobachtungen), `no_usable_references` (kein Referenzbild war für den Worker nutzbar, z. B. Gruppenbild oder zu kleines Gesicht), `no_references` (keine nutzbare Referenz), `no_frames` (keine verwertbaren Trickplay-Bilder und FFmpeg nicht aktiv oder ohne Bild), `cancelled` (Lauf durch Konfigurationsänderung abgebrochen). Die Befunde sind Diagnosehinweise, keine Aussage über Anwesenheit; `matched` bleibt eine Schätzung. Gespeichert wird je Fenster ein kleines Diagnose-JSON mit diesen Zählern; Bilder, Einbettungen, Pfade und Freitext werden nicht abgelegt.

### POST /SmartXRay/References/{identity}

Lädt eine Betreiber-Referenz hoch. Der Request-Body ist `FaceUpload` (JSON, Request-Limit 12 MiB, damit Base64 und Rahmen passen):

```json
{"name": "Beispiel Person", "note": "eigenes Porträt, Rechte geprüft", "image": "<Base64>", "rightsConfirmed": true}
```

- `rightsConfirmed` muss `true` sein; ohne Bestätigung wird nichts gespeichert.
- `name` ist ein Pflichttext, `note` optional (höchstens 300 Zeichen). `image` ist Base64 eines JPEG, PNG oder WebP bis **8 MiB**; das Format wird am Dateiinhalt erkannt.
- Pro Identität werden höchstens **8** gültige Referenzen gespeichert. Eine bereits gespeicherte Referenz zählt mit; abgelaufene Referenzen werden vorher bereinigt. Gleicher Bildinhalt derselben Quelle wird nicht doppelt abgelegt; die Route antwortet dann 204 mit dem vorhandenen Eintrag.
- Die Datei wird atomar unter `<DataPath>/smart-xray/references/` mit Zufallsnamen abgelegt. Nach dem Speichern eines neuen Bildes werden **alle** Gesichtsfenster – auch vorgemerkte und laufende – verworfen und Ansichten invalidiert, damit ein laufendes Fenster nicht mit gerade widerrufenen Referenzen fertig wird. Bei einem Duplikat ohne neue Zeile geschieht das nicht.

| Status | Ergebnis |
|---|---|
| 204 | Gespeichert (oder identischer Inhalt derselben Quelle bereits vorhanden). |
| 400 | Identität, Name, Notiz oder Bild ungültig oder `rightsConfirmed` fehlt. |
| 401 / 403 | Nicht angemeldet bzw. keine Administratorrechte. |
| 404 | `jf:`-Identität verweist auf keine vorhandene Jellyfin-Person. |
| 409 | Grenze von 8 Referenzen erreicht. |
| 413 | Bild größer als 8 MiB. |

### DELETE /SmartXRay/References/{identity}/{id}

Löscht eine gespeicherte Referenz der Quellen `operator` oder `tmdb` samt verwalteter Datei und antwortet mit 204. Danach werden **alle** Gesichtsfenster – auch vorgemerkte und laufende – verworfen und Ansichten invalidiert. Wird eine TMDB-Referenz gelöscht, wird außerdem der gespeicherte Abrufstatus dieser Identität zurückgesetzt, damit sie beim nächsten Abruf wieder berücksichtigt wird. `jellyfin`- und `jellyfin-cache`-Referenzen sind schreibgeschützt; für sie und für unbekannte IDs antwortet die Route mit 404. Referenzen anderer Identitäten sind nicht erreichbar. Im Dashboard ist **Löschen** nur für Referenzen sichtbar, die als nutzbar gelistet sind; nach einem Entzug der TMDB-Selbstauskunft verschwinden gespeicherte TMDB-Referenzen aus `references[]` und der Knopf **Alle TMDB-Referenzen löschen** bzw. die Batch-Route unten übernimmt die Bereinigung.

### POST /SmartXRay/Items/{itemId}/References/Tmdb

Lädt fehlende oder unvollständige TMDB-Referenzbilder für Kandidaten der Fassung. Die Route ist nur wirksam, wenn `faceTmdbReferences` aktiviert ist, `SMARTXRAY_TMDB_FACE_REFERENCES=1` gesetzt ist und ein formal gültiger TMDB-Schlüssel vorhanden ist. Fehlt eine Voraussetzung, antwortet sie mit **409** und sendet **kein HTTP** an TMDB. 404 bei nicht auflösbarer Fassung.

- Ist die TMDB-**Anzeige** zusätzlich aktiv und konfiguriert, wird vorher der Anzeige-Cache der Credits aktualisiert, damit TMDB-Zusatzpersonen als Kandidaten bekannt sind. Das ist ein Anzeige-Abruf, kein Referenzbild-Abruf. TMDB-Zusatzpersonen werden nur zu Kandidaten, wenn Anzeige **und** Face-Gate vollständig offen sind; lokale Jellyfin-Akteure mit TMDB-ID bleiben unabhängig von der Anzeige Kandidaten.
- Je Aufruf werden höchstens **16** Kandidaten mit TMDB-ID kontaktiert, die weniger als 8 Referenzen und weniger als 6 gültige TMDB-Referenzen haben. Kandidaten ohne nutzbare Referenz stehen vorn; danach zählen fehlende Abrufversuche vor bereits versuchten, lokale Besetzung vor TMDB-Zusatzpersonen, zuletzt der ältere Versuch. Wer wegen eines Cooldowns nicht kontaktiert wird, überspringt den Aufruf nicht dauerhaft, sondern wird in `waiting` gezählt.
- Je Person werden die Profilpfade über `GET https://api.themoviedb.org/3/person/{personId}/images` gelesen und bis zu **6** Bilder von `https://image.tmdb.org/t/p/h632/…` geladen. Je Person gilt ein Budget von 30 Sekunden, je Aufruf ein Gesamtbudget von 60 Sekunden, je Bild 10 Sekunden; die Listing-Antwort ist auf 256 KiB begrenzt, jedes Bild auf 8 MiB. Nur gültige JPEG/PNG/WebP werden gespeichert; Profilpfade werden auf das feste Muster und den festen Host begrenzt.
- **Bildauswahl.** Die Profilmetadaten aus der Listing-Antwort werden ausgewertet: Bilder unter 100 px (sofern Breite/Höhe angegeben sind) werden verworfen; höher bewertete und hochformatige Bilder stehen vorn. Ausgewählt werden bis zu 6 Bilder; das gespeicherte Bildformat ist `h632`. Fehlen Metadaten, bleibt die Listenreihenfolge maßgeblich.
- **Abrufstatus und Wiederholungen.** Die Tabelle `face_reference_fetches` merkt sich je Identität Versuche, letzten Versuch, Retry-Zeitpunkt, Zahl der gültigen TMDB-Profile und zuletzt gespeicherte Bilder – keine Schlüssel, Bilder oder Pfade. Leere oder 404-Galerien warten **24 Stunden**; unvollständige Bilddownloads werden **1 Stunde** später aufgefahren (Top-up) und gelten bis dahin nicht als fertig. Transport-, Rate-Limit- oder Authentifizierungsfehler brechen den Lauf ab, statt die übrigen 16 Kandidaten mit demselben Fehler zu kontaktieren. Ein Teilabruf bleibt über `profiles` bekannt und wird nach dem Cooldown ergänzt.
- Die gespeicherten Referenzen haben die Quelle `tmdb`, die Rechte `tmdb-written-permission-attested` (Selbstauskunft, ungeprüft) und laufen **150 Tage** nach dem Speichern ab. Sie werden im selben Referenzspeicher wie Operator-Uploads, aber getrennt vom TMDB-Anzeige-Cache geführt; Anzeige-Porträts werden nie als Referenz gelesen und TMDB-Referenzen nie als Anzeige-Porträt verwendet.
- **Antwort 200:** `{"saved": 3, "skipped": 12, "contacted": 4, "waiting": 2, "retryAfterSeconds": 901}`. `saved` zählt neu gespeicherte Referenzbilder. `skipped` zählt die im Aufruf berücksichtigten Kandidaten (kontaktiert oder über der 16er-Grenze liegend), für die kein neues Bild gespeichert wurde; Kandidaten im Cooldown sind nicht enthalten, sie stehen in `waiting`. `contacted` zählt die in diesem Aufruf tatsächlich kontaktierten Personen (auch solche ohne neues Bild). `waiting` zählt Kandidaten, die wegen eines Cooldowns nicht kontaktiert wurden oder für die dieser Aufruf einen solchen gesetzt hat. `retryAfterSeconds` nennt die früheste Wiederholung in Sekunden (0, wenn keine Sperre besteht).
- **Schlüssel und Auth-Sperre.** 401/403 von TMDB sperren die Schlüsselquelle 24 Stunden; diese Sperre teilen sich Anzeige und Referenzabruf. Die `__auth__`-Zeile speichert dafür einen Hash aus Quellenbezeichnung und Schlüssel, keinen Klartext und nicht nur die Quelle. Ein korrigierter Schlüssel wird nach einem Neustart sofort versucht, statt die alte Sperre abzuwarten; ein erfolgreicher Abruf löscht die Sperre. Ein 401/403 setzt keinen zusätzlichen personenbezogenen Cooldown. Andere Fehler werden abgefangen, nur die Fehlerart wird protokolliert (keine URL, kein Schlüssel, kein Pfad). Wurde mindestens ein Bild gespeichert, werden **alle** Gesichtsfenster – auch vorgemerkte und laufende – verworfen und Ansichten invalidiert.

### POST /SmartXRay/References/Reset

Verwirft **alle** Gesichtsfenster – auch vorgemerkte und laufende – (204). Referenzen und Einstellungen bleiben erhalten. Die Ansichten werden invalidiert. Ein laufendes Fenster kann sein Ergebnis nicht mehr abschließen. Entspricht dem Dashboard-Knopf **Gesichtsergebnisse verwerfen**.

### POST /SmartXRay/References/Tmdb/Delete

Löscht **alle** gespeicherten TMDB-Referenzen (Zeilen mit `source='tmdb'` in `face_references`) samt ihrer verwalteten Dateien, leert die Tabelle `face_reference_fetches` und antwortet mit 200 `{"deleted": n}`. Danach werden alle Gesichtsfenster – auch vorgemerkte und laufende – verworfen und Ansichten invalidiert. Operator-, Jellyfin- und Altbestandsreferenzen bleiben unberührt. Im Dashboard entspricht dem der Knopf **Alle TMDB-Referenzen löschen** im Bereich **Gesichtsreferenzen**. Er ist unabhängig von der TMDB-Selbstauskunft nutzbar (nur eine Titelauswahl ist nötig), fragt nach und lädt danach Liste und Statistik neu. Nach einem Entzug von `SMARTXRAY_TMDB_FACE_REFERENCES` sind TMDB-Referenzen nicht mehr nutzbar und erscheinen nicht mehr in `references[]`; ein Einzel-Löschen im Dashboard ist dann nicht möglich, der Batch-Knopf, diese Route oder SQL bei gestopptem Dienst schon. **Für einen Widerruf oder bei unklarer Herkunft reicht diese Route nicht:** Sie entfernt nur Zeilen mit `source='tmdb'`; TMDB-Inhalt kann auch in Admin-Uploads, Jellyfin-Bildern und Altbestandskopien stecken. Dann müssen alle Referenzen samt Dateien und Sicherungen gelöscht werden; siehe [TMDB.md](TMDB.md#löschung-und-rückbau).

## TMDB-Anzeige (optional)

Ist `tmdb` aktiviert und serverseitig ein gültiger Schlüssel vorhanden, kann die Anzeige um Besetzungsangaben und Porträts aus TMDB ergänzt werden. Die Anzeige-Funktion ist standardmäßig aus und dient ausschließlich der Anzeige; sie liefert keine Szenenzeiten oder Sprachrollen. TMDB-Anzeigedaten werden nicht in `media.credits` oder `Media.Cast` geschrieben. Die optionale TMDB-**Gesichtsreferenzquelle** ist davon getrennt und benötigt zusätzlich `faceTmdbReferences`, die Umgebungs-Selbstauskunft `SMARTXRAY_TMDB_FACE_REFERENCES=1` sowie eine ausdrückliche schriftliche Sondervereinbarung mit TMDB außerhalb der Standard-API-Bedingungen (die Software prüft sie nicht); siehe [Gesichtsreferenzen](#gesichtsreferenzen-ab-0400) und [TMDB.md](TMDB.md). Anzeige-Porträts und der Anzeige-Cache werden nie als Gesichtsreferenz verwendet. TMDB-Zusatzpersonen aus dem Anzeige-Cache werden nur bei aktiver TMDB-Anzeige **und** vollständigem TMDB-Referenz-Gate zu Gesichtskandidaten; ohne eines von beidem bleiben sie reine Anzeige. Einzelheiten und die Pflichten aus den TMDB-API-Bedingungen stehen in [TMDB.md](TMDB.md).

Zusätzliche Einträge erscheinen in der allgemeinen Besetzung, wenn an der angefragten Position kein Szeneneintrag aktiv ist. Sie haben einen Schlüssel `tm-<tmdbPersonId>-<roleHash>`, `imageId: null`, `characterImageId: "tmdb"`, keine Stimmen und keine Auftrittszeiten. Pro TMDB-Person gibt es höchstens einen Eintrag, insgesamt höchstens 100. Lokale Jellyfin-Credits und Zeitachsen-Credits haben Vorrang; ein bereits vorhandener Name wird nicht um ein TMDB-Porträt ergänzt. Bei aktiven Szeneneinträgen enthält die Antwort wie bisher nur die Szenenmitglieder.

`tmdb` ist `true`, wenn die aktuell gelieferte Eintragsliste mindestens einen TMDB-Zusatzeintrag enthält; sonst `false`. Die Spieler-Anzeige verwendet dieses Feld für den Attributionshinweis. Ein Zusatzeintrag wird über `GET /SmartXRay/Items/{itemId}/Characters/{key}/Image` bebildert. Die Route prüft Anmeldung und Zugriff auf die Fassung und lädt ein fehlendes TMDB-Porträt erst bei Bedarf serverseitig herunter. Der Client erhält keine TMDB-Bild-URL. Bei fehlendem Bild oder Fehler antwortet die Route mit 404. Für lokale Einträge bleibt es beim bisherigen Verhalten.

TMDB nutzt die vorhandenen Hintergrundjobs und hat keine eigene Warteschlange und keinen Bibliotheksscan. Ein Abruf wird für Filme und Episoden ausgelöst, wenn ein normaler Job für einen geöffneten oder gespielten Titel läuft. Die Schlüssel werden nie über Einstellungen, API-Antworten oder Logs ausgegeben. Das Aktivieren oder Speichern der Einstellungen setzt eine bestehende 401/403-Sperre zurück und invalidiert die Ansichten. Zwischengespeicherte TMDB-Anzeigedaten werden nach 180 Tagen nicht mehr verwendet und bei der nächsten Bereinigung entfernt. Eine 401/403-Sperre der Schlüsselquelle (24 Stunden) teilen sich Anzeige und der optionale Referenzabruf. Der Referenzabruf nutzt aus `tmdb_cache` nur die gemeinsame `__auth__`-Sperrzeile; Anzeige-Credits und Anzeige-Porträtstatus werden von ihm nicht gelesen oder verändert. [Cache und Fehlerbehandlung](TMDB.md#cache-fristen-und-bereinigung)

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
| `people` | 1 bis 1.000 Einträge mit `key`, `name`, optional `role`, `voices`, `characterImage` sowie den zusätzlichen Feldern `characterId`, `actorId`, `assignment`, `characterAliases`, `masked` und `twinGroup`. Schlüssel je Dokument eindeutig, 1 bis 80 ASCII-Buchstaben, Ziffern, Bindestrich oder Unterstrich. Präfix `jf-` ist reserviert. Keine frei wählbare Bild-URL. |
| `characters` | Optional, bis 2.000 Charaktereinträge mit `id`, `name`, optional `aliases` (bis 20), `masked`, `twinGroup` und `image`. IDs folgen den Rollenschlüsselregeln. |
| `voices` | Bis 80 Einträge pro Rolle mit `language`, `name`, `original` als explizitem Boolean und `source`. Mehrere Originalstimmen und mehrere Synchronstimmen pro normalisierter Sprache sind zulässig, sofern es unterschiedliche Angaben sind. |
| `scenes` | Bis 50.000 belegte Auftritte, auch überlappend. `startMs`, `endMs`, `key` einer Person, `confidence` von 0 bis 1, optional eigene `source`. Leere Bereiche bleiben unbekannt. Höchstens 256 gleichzeitig aktive Einträge, maximal 500.000 aufsummierte aktive Einträge über alle Intervallgrenzen. |
| `requireSync`, `anchors` | Für abweichende oder unsichere Fassungen `true` setzen. Bei einer Abweichung über 250 ms oder zentralem Import ist Abgleich zwingend. Dann mindestens drei aufsteigende Anker, höchstens 20.000 mit `atMs` und 16-stelligem hexadezimalen `hash`. [Algorithmus und CLI](Analyse.md) |
| `license` | Bei zentraler Herkunft Pflicht. Die Angabe dokumentiert die erlaubte Nutzung. Die Rechteprüfung liegt beim Betreiber. |

Die Version 1 des vorhandenen Jellyfin-X-Ray-Ergebnisdokuments wird über `clusters` erkannt. Erforderlich sind u. a. `version=1`, `duration` in Sekunden und `media.size` sowie `media.modifiedUtc` in UTC mit exakter Übereinstimmung. Übernommen werden bekannte Personen und Auftrittsintervalle samt Konfidenz. Die geglättete REST-Antwort des anderen Plugins und seine binären Fortschrittsdateien sind keine Importformate. Ohne passende Dateiversion werden Altdaten abgewiesen.

`POST /SmartXRay/Items/{itemId}/Voice` speichert eine Korrektur und liefert 204. Unbekannte Rolle oder unzulässige Eingabe ergibt 400. Beispiel

```json
{"key":"mira","language":"it","name":"Lia Neve","original":false}
```

Leerer Name entfernt die betreffende manuelle Angabe. Die Korrektur ersetzt den Platz „Original“ oder „Synchronstimme dieser Sprache“ durch eine einzelne manuelle Stimme; weitere importierte Stimmen desselben Platzes werden für die Anzeige verdeckt und nach dem Entfernen wieder sichtbar. Sprachcodes wie `de-DE`, `deu` und `ger` werden auf `de` abgebildet. Regionsvarianten und mehrere Synchronstudios derselben Sprache werden weiterhin nicht unterschieden. Mehrere Original- und Synchronstimmen werden über `people[].voices` importiert, nicht über diese Einzelkorrektur.

## Administration

`GET /SmartXRay/Admin` liefert `settings`, `libraries` als Liste von `id` und `name`, `stats`, `tmdb` als Objekt mit `ready` und `keySource` sowie seit 0.4.0.0 `faceReferences`. `hits` und `misses` zählen Zugriffe auf bereits aufbereitete Ansichten seit Serverstart. `titles`, `withScenes`, `missing` und `pending` zählen erfasste Fassungen, Fassungen mit gespeicherten Auftritten oder gespeicherten Gesichtsergebnissen, die Differenz und offene Arbeiten. `pending` ist die Summe aus offenen normalen Aufträgen und vorgemerkten Gesichtsfenstern. `bytes` enthält SQLite samt Journaldateien. `workingSetMb` und `cpuSeconds` betreffen den gesamten Jellyfin-Prozess ohne FFmpeg- und Worker-Kindprozesse. `activeStreams` zählt aktive, nicht pausierte Sitzungen. `remoteReady` prüft nur das Vorhandensein einer syntaktisch zulässigen URL und eines Tokens.

Für die Gesichtserkennung meldet `faceReady`, ob Worker-Skript, Python-Interpreter und beide Modelldateien vorhanden sind. Das ist keine Aussage über eine erfolgreiche Modellinitialisierung oder Inferenz. `faceWindows` zählt abgeschlossene 60-Sekunden-Fenster, `faceMatches` die darin gespeicherten Auftrittsintervalle. Ein geprüftes Fenster ohne Treffer zählt bei `faceWindows`, nicht bei `faceMatches`.

Für TMDB meldet `tmdb.ready`, ob ein formal gültiger Schlüssel vorhanden und aktuell nicht als abgelehnt markiert ist; das ist kein Live-Test. `tmdb.keySource` ist `missing`, `environment`, `jellyfin-plugin` oder `invalid`. Die Statuswerte sind unabhängig von `settings.tmdb`; erst die Aktivierung lässt Abrufe und Anzeige zu. Der Schlüssel wird nicht ausgegeben. [Schlüsselquellen und Status](TMDB.md#schlüsselquellen-und-status)

`faceReferences` hat drei Felder: `tmdbPermitted` (nur die Umgebungs-Selbstauskunft `SMARTXRAY_TMDB_FACE_REFERENCES=1`), `tmdbConfigured` (formal gültiger TMDB-Schlüssel vorhanden) und `maxPerActor` (8). `tmdbPermitted` ist kein Nachweis einer schriftlichen TMDB-Sondervereinbarung. Das vollständige Referenz-Gate liegt nur vor, wenn zusätzlich `settings.faceTmdbReferences` wahr ist und die TMDB-Anzeige für TMDB-Zusatzkandidaten aktiv ist. Die titelbezogene Referenzansicht (`GET /SmartXRay/Items/{itemId}/References`) enthält zusätzlich `windows` mit dem letzten Befund; siehe [Gesichtsreferenzen](#gesichtsreferenzen-ab-0400).

`POST /SmartXRay/Admin` ersetzt die Einstellungen mit dem vollständigen `settings`-Objekt, ohne äußeren Umschlag. 204 bei Erfolg, 400 bei unzulässigen Werten. Standardwerte

```json
{
  "enabled": true, "libraryIds": [], "sidecars": true, "remote": false,
  "tmdb": false, "localAnalysis": false, "faceRecognition": false, "faceFfmpeg": false,
  "faceJellyfinReferences": true, "faceTmdbReferences": false,
  "faceThreshold": 0.55, "faceRamMb": 512,
  "cpuThreads": 1, "ramMb": 256, "hardware": false,
  "gpuIndex": 0, "dutyPercent": 60, "throttle": true,
  "minConfidence": 0.85, "requestsPerMinute": 6
}
```

Eine leere Liste aktiviert alle Bibliotheken. Sonst nur GUIDs der gewählten Bibliotheken senden. Grenzen sind 1–8 Threads, 64–2.048 MiB, GPU-Index 0–7, 10–100 % aktive FFmpeg-Zeit, Zuverlässigkeit 0,50–1,00, 1–60 zentrale Anfragen pro Minute, eine Gesichtsschwelle von 0,50–0,85 und 256–2.048 MiB für den Gesichts-Worker. `faceRamMb` begrenzt den Python-Worker und den dekodierten Trickplay-Bogen, nicht den gesamten Jellyfin-Prozess. `faceThreshold` ist eine Kosinus-Schwelle und keine Prozentangabe zur Erkennungssicherheit.

Die lokale Gesichtserkennung ist standardmäßig aus. `faceRecognition=false` entfernt **alle** Gesichtsfenster (auch abgeschlossene) und liefert keine gespeicherten Schätzungen mehr aus; nach erneutem Aktivieren müssen Fenster neu geprüft werden. Referenzen bleiben erhalten. `faceFfmpeg` wird nur wirksam, wenn die Gesichtserkennung aktiv ist. `tmdb=false` stoppt neue TMDB-Anzeigeabrufe, blendet gespeicherte TMDB-Zusatzeinträge aus und verwirft abgeschlossene Fenster mit `tm-`-Treffern; die Daten bleiben bis zur Bereinigung im Cache. Lokale Jellyfin-Akteure mit TMDB-ID bleiben als Kandidaten und für Referenzen nutzbar.

`faceJellyfinReferences` (Standard `true`) und `faceTmdbReferences` (Standard `false`) steuern die Referenzquellen für den Gesichtsabgleich. `faceJellyfinReferences=false` macht Jellyfin- und Altbestandsreferenzen für den Abgleich wirkungslos; bereits gespeicherte Kopien bleiben liegen. `faceTmdbReferences=true` bleibt ohne `SMARTXRAY_TMDB_FACE_REFERENCES=1` und ohne Schlüssel wirkungslos; ohne vollständiges Gate werden weder TMDB-Referenzbilder geladen noch TMDB-Zusatzpersonen zu Gesichtskandidaten. Änderungen an `faceRecognition`, `faceFfmpeg`, `faceThreshold`, `faceJellyfinReferences` oder `faceTmdbReferences` verwerfen **alle** Gesichtsfenster – auch vorgemerkte und laufende – und invalidieren Ansichten, damit widerrufene oder geänderte Referenzen keine alten positiven Schätzungen stehen lassen. Beim Start entfernt der Dienst zusätzlich abgeschlossene Fenster mit Treffern, die auf einer deaktivierten Quelle beruhen; Altzeilen ohne Herkunftsangabe werden dann konservativ entfernt, wenn mindestens eine Quelle deaktiviert ist. Die Bereinigung arbeitet fensterweise: Weitere Treffer im selben Fenster entfallen mit. Ein Entzug der Umgebungs-Selbstauskunft wirkt erst nach einem Neustart. Jedes Speichern der Einstellungen setzt eine TMDB-401/403-Sperre zurück und invalidiert die aufbereiteten Ansichten. Das Abschalten einer Quelle stoppt neue Abrufe. Bereits lokal gespeicherte Zuordnungen (Zeitachsen, Stimmenkorrekturen) bleiben nutzbar.

Die separate [Katalog-API](Dienst.md) hat eigene individuelle Tokens und keinen Zugriff auf Jellyfin. Ein Katalog-Token kann keinen dieser Plugin-Endpunkte authentifizieren.
