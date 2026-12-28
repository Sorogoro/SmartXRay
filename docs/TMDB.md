# TMDB-Besetzung und Porträts (nur Anzeige)

Smart X-Ray kann seit 0.3.0.0 optional fehlende Besetzungsangaben und Porträts für Filme und Serienfolgen aus TMDB ergänzen. Die Funktion ist **standardmäßig aus**, benötigt einen vom Betreiber selbst bereitgestellten TMDB-Schlüssel und ist bewusst **reine Anzeige**. Sie liefert weder Szenenzeiten noch Gesichtsreferenzen und ist nicht an der lokalen Gesichtserkennung beteiligt.

Die Ergänzung ist eine Anzeige-Hilfe, keine geprüfte Szenenzuordnung. Ob und wie TMDB-Daten genutzt werden, entscheidet der Betreiber nach eigener Prüfung der [TMDB-API-Bedingungen](https://www.themoviedb.org/api-terms-of-use).

## Zweck und Grenzen

- **Ergänzt Besetzung.** Für Filme werden die Film-Credits, für Episoden die Credits der konkreten Staffel und Folge (jeweils `cast` und `guest_stars`) abgefragt. Serienweite Aggregate, Such- oder Find-Endpunkte werden nicht verwendet.
- **Nur fehlende Personen.** Zusätzliche Einträge entstehen nur, wenn der normalisierte Name nicht bereits in der lokalen Jellyfin-Besetzung oder in einer importierten Zeitachse vorkommt. Ein bereits vorhandener Eintrag wird nicht um ein TMDB-Bild ergänzt. Bei gleichem normalisierten Namen und gleicher Rolle oder bei einem Schlüsselkonflikt wird der TMDB-Eintrag ausgelassen.
- **Ein Eintrag pro Person, höchstens 100.** Doppelte TMDB-Personen-IDs werden zusammengeführt. Eine einzelne Antwort enthält höchstens 100 zusätzliche Einträge. Ungültige Namen, Rollen, Profile oder Bestellwerte werden verworfen.
- **Nur im View-Layer.** TMDB-Daten werden erst beim Aufbau der Anzeigeansicht ergänzt. `Media.Cast` bleibt die lokale Jellyfin-Besetzung; `media.credits` in SQLite wird nicht verändert. Die Zusatzeinträge haben den Schlüssel `tm-<tmdbPersonId>-<roleHash>`, `imageId: null` und `characterImageId: "tmdb"`.
- **Keine Szenenzeiten.** TMDB liefert nur Besetzung, Rollen und relative Profilpfade. Szenen, Auftrittszeiten, Stimmen und Sprachrollen kommen weiterhin ausschließlich aus importierten Zeitachsen, lokaler Gesichtserkennung oder manuellen Korrekturen. TMDB verbessert die Szenengenauigkeit nicht.
- **Keine Gesichtserkennung.** TMDB-Porträts und -Namen fließen nicht in `FaceRecognition`, `FaceStore`, `FaceEngine` oder `FaceFrames` ein. Die Gesichtserkennung verwendet weiterhin ausschließlich lokale Jellyfin-Porträts und den operatorbefüllten `<DataPath>/smart-xray/portraits/`-Cache. Siehe [Gesichter.md](Gesichter.md).
- **Kein Vollscan.** Es gibt keine TMDB-eigene Warteschlange und keinen Bibliotheksscan. Vorhandene Worker-Jobs rufen TMDB für geöffnete oder gespielte Titel auf; siehe [Wann TMDB abgefragt wird](#wann-tmdb-abgefragt-wird).

## Rechtliche Grenzen und Attribution

Die [TMDB-API-Bedingungen](https://www.themoviedb.org/api-terms-of-use) (Abschnitt 1) untersagen die Nutzung der TMDB-APIs und -Inhalte im Zusammenhang mit maschinellem Lernen oder künstlicher Intelligenz, einschließlich Training. Deshalb gilt für Smart X-Ray: TMDB-Daten dienen **nur der Anzeige** und werden weder als Gesichtsreferenzen noch für Modellinferenz, Clustering oder andere ML-/KI-Verarbeitung eingesetzt. Auch eine spätere Erweiterung der Gesichtserkennung darf nicht auf TMDB-Porträts oder -Credits zugreifen.

Weitere Pflichten des Betreibers:

- **Attribution.** Der Player zeigt bei einer Antwort mit `tmdb: true` den Hinweis „Besetzung und Bilder teilweise von TMDB. Nicht von TMDB unterstützt oder zertifiziert.“ Die API-Bedingungen verlangen außerdem eine Attribution mit dem TMDB-Logo und einer klaren Nichtunterstützungs-Erklärung. Die aktuelle Oberfläche zeigt nach diesem Stand nur den Text; die konkrete Einhaltung der Attributionspflichten ist vor einem öffentlichen Betrieb zu prüfen.
- **Keine kommerzielle Nutzung ohne gesonderte Vereinbarung.** Die API-Bedingungen erlauben kommerzielle Nutzung nur mit einer separaten schriftlichen Vereinbarung mit TMDB. Ob eine Nutzung kommerziell ist, muss der Betreiber selbst prüfen.
- **Cache-Grenze.** TMDB-Inhalte dürfen höchstens sechs Monate gespeichert werden. Smart X-Ray setzt dafür eine harte Grenze von 180 Tagen und eine automatische Bereinigung um. Siehe [Cache, Fristen und Bereinigung](#cache-fristen-und-bereinigung).
- **Sonstige Bedingungen.** Die vollständigen Bedingungen, Änderungen und die Datenschutzerklärung von TMDB gelten zusätzlich. Diese Doku ist keine Rechtsberatung.

## Schlüsselquellen und Status

Der Schlüssel wird ausschließlich serverseitig aufgelöst. Die Reihenfolge ist fest:

1. `SMARTXRAY_TMDB_TOKEN`: TMDB-v4-Bearer-Token (Länge 20–2048, nur ASCII-Buchstaben, Ziffern, `.`, `_`, `-`). Wird als `Authorization: Bearer …` gesendet.
2. `SMARTXRAY_TMDB_KEY`: TMDB-v3-API-Schlüssel (genau 32 Hexzeichen). Wird als `api_key` an die TMDB-Anfrage-URL angehängt; diese URL verlässt den Server nicht.
3. `<IApplicationPaths.PluginConfigurationsPath>/Jellyfin.Plugin.Tmdb.xml`, Feld `TmdbApiKey` (32 Hexzeichen). Die Datei wird nur gelesen, wenn sie regulär, nicht verlinkt und höchstens 128 KiB groß ist; es werden keine DTDs oder externen Entitäten zugelassen. Der Schlüssel wird nicht verändert.
4. Ein fest eingebauter Fallback-Schlüssel des Jellyfin-TMDB-Plugins wird **absichtlich nicht verwendet**.

Nur ein formal gültiger Schlüssel wird akzeptiert. Ist eine Umgebungsvariable vorhanden, aber formal ungültig, wird sie übersprungen und die nächste Quelle versucht. Der Schlüssel erscheint nicht in den Plugin-Einstellungen, in API-Antworten, in Logs oder in der SQLite-Datenbank. Gespeichert werden nur Status, Quellbezeichnung (`environment`, `jellyfin-plugin`) und Zeitpunkte; der Schlüsselwert selbst wird nicht persistiert. Umgebungsvariablen werden bei einem Dienstneustart neu gelesen.

`GET /SmartXRay/Admin` liefert zusätzlich `tmdb: {"ready": bool, "keySource": …}`. `keySource` ist `missing`, `environment`, `jellyfin-plugin` oder `invalid`. Die Verwaltungsseite zeigt:

| Anzeige | Bedeutung |
|---|---|
| **Aus** | `settings.tmdb` ist aus; es werden keine TMDB-Daten ergänzt und keine TMDB-Anfragen ausgelöst. |
| **Bereit** | Ein Schlüssel ist vorhanden und aktuell nicht als abgelehnt markiert. Das ist kein Live-Test: der Schlüssel kann bei der ersten Anfrage trotzdem abgelehnt werden. |
| **Schlüssel fehlt** | Die Funktion ist aktiviert, aber keine der drei Quellen liefert einen formal gültigen Schlüssel. |
| **ungültig** | TMDB hat den Schlüssel mit 401/403 abgelehnt; die Quelle ist für 24 Stunden gesperrt. |

`ready` und `keySource` im API-Objekt können auch bei ausgeschalteter Funktion einen Schlüsselstatus melden; maßgeblich für das Abrufen ist `settings.tmdb` zusammen mit dem Schlüsselstatus.

## Aktivierung

1. Einen eigenen TMDB-Schlüssel beim Anbieter beantragen und die API-Bedingungen prüfen. Der Installer setzt **keinen** TMDB-Schlüssel; er prüft höchstens lesend, ob die Jellyfin-TMDB-Konfiguration bereits einen Eintrag enthält.
2. Schlüssel gemäß [Schlüsselquellen und Status](#schlüsselquellen-und-status) serverseitig setzen. Die TMDb-Konfigurationsseite in Jellyfin 12.4.0 bietet kein Schlüsselfeld; setze den Schlüssel deshalb über die Dienstumgebung und starte Jellyfin neu (siehe Abschnitt „Schlüssel auf einem nativen Ubuntu-/systemd-Server setzen“ weiter unten). Die XML-Quelle bleibt als Alternative für manuell gepflegte Konfigurationen nutzbar.
3. Im Dashboard unter **Plugins → Smart X-Ray → Bibliotheken und Datenquellen** die gewünschte Bibliothek freigeben und **TMDB-Besetzung und -Porträts ergänzen (nur Anzeige)** anhaken. **Einstellungen speichern.**
4. **Statistik aktualisieren** und die Zeile **TMDB** prüfen. Der erste Aufruf eines Titels oder eine Wiedergabe löst die on-demand-Anfrage aus; der erste Abruf kann bis zum nächsten Hintergrundlauf dauern.
5. Im Player erscheint die Ergänzung mit dem Attributionshinweis. Für eine reine TMDB-Nutzung ist keine Gesichtserkennung und kein lokales FFmpeg-Programm nötig.

Das Speichern der Einstellungen setzt eine bestehende 401/403-Sperre zurück und invalidiert aufbereitete Ansichten. Das Abschalten der Funktion stoppt neue Abrufe und blendet gespeicherte TMDB-Zusatzeinträge aus; der Cache bleibt bis zur Bereinigung oder manuellen Löschung bestehen.

### Schlüssel auf einem nativen Ubuntu-/systemd-Server setzen

In Jellyfin 12.4.0 mit dem TMDb-Plugin 12.4.0.0 enthält die TMDb-Konfigurationsseite kein Feld für den API-Schlüssel. Der eingebaute Jellyfin-Fallback wird von Smart X-Ray absichtlich nicht verwendet. Setze den Schlüssel deshalb in der Dienstumgebung. Das folgende Beispiel legt ein nur für root lesbares EnvironmentFile an und bindet es über ein eigenes systemd-Drop-in ein; der Schlüssel erscheint dabei nicht in der Shell-History, in Prozessargumenten oder im Drop-in selbst. Der Dienstname ist `jellyfin`.

1. In der SSH-Sitzung auf dem Server diese Zeile allein ausführen und den Schlüssel ohne Echo eingeben:

   ```bash
   read -rsp 'TMDB-v3-API-Key: ' K; echo
   ```

2. Danach in derselben Sitzung den folgenden Block ausführen:

   ```bash
   sudo install -d -m 700 /etc/smart-xray
   printf 'SMARTXRAY_TMDB_KEY=%s\n' "$K" | sudo sh -c 'umask 077; cat > /etc/smart-xray/tmdb.env'
   unset K
   sudo install -d /etc/systemd/system/jellyfin.service.d
   printf '%s\n' '[Service]' 'EnvironmentFile=/etc/smart-xray/tmdb.env' | sudo tee /etc/systemd/system/jellyfin.service.d/smart-xray-tmdb.conf >/dev/null
   sudo systemctl daemon-reload
   sudo systemctl restart jellyfin
   ```

3. Nach dem Neustart im Dashboard **Statistik aktualisieren**; **TMDB** sollte **Bereit** zeigen. Ein Schlüssel, der nicht aus genau 32 Hexzeichen besteht, wird nicht als v3-Schlüssel akzeptiert. Für ein v4-Bearer-Token heißt die Variable `SMARTXRAY_TMDB_TOKEN`.

## Wann TMDB abgefragt wird

TMDB nutzt die vorhandenen normalen Hintergrundjobs; es gibt keine eigene Job- oder Queue-Tabelle.

- Ist `tmdb` aktiv und ein Schlüssel vorhanden, wird beim Auflösen eines Titels für folgende Aktionen ein normaler Job vorgemerkt: Wiedergabestart, Wiedergabefortschritt, öffnen/abrufen der Anzeige-Route, Szenenimport oder eine Gesichtsfenster-Anfrage. Der Job wird wie bisher auch für Begleitdateien, Bildabgleich und Szenenkatalog verwendet.
- Zu Beginn der Jobverarbeitung ruft [Worker](../src/Worker.cs) `Tmdb.EnsureAsync` für den aufgelösten Film oder die Episode auf. TMDB-Fehler werden abgefangen und brechen den übrigen Job nicht ab.
- Ein reines Öffnen der X-Ray-Anzeige kann damit einen normalen Hintergrundjob und bei aktiver TMDB-Funktion einen Abruf auslösen. Die **Gesichtserkennung** wird dadurch nicht ausgelöst; dafür gelten weiterhin [Gesichter.md](Gesichter.md) und [API.md](API.md#lokale-gesichtserkennung).
- Es gibt keinen Lauf über die ganze Bibliothek. Titel ohne gültige TMDB-Kennung, ohne Film-/Episodencharakter oder bei ausgeschalteter Funktion werden nicht abgefragt.

Filmaufruf: `https://api.themoviedb.org/3/movie/{movieId}/credits`. Episodenaufruf: `https://api.themoviedb.org/3/tv/{seriesId}/season/{season}/episode/{episode}/credits`. Die Episodenkennung wird aus der TMDB-ID der Serie und Staffel-/Episodennummer gebildet, niemals aus einer Episoden-TMDB-ID als Serien-ID. Die TMDB-Kennung muss aus den lokalen Jellyfin-Provider-IDs stammen.

## Anzeige-Merge und Bild-Endpunkt

Die Anzeige erhält die Zusatzeinträge nur, wenn die Fassung eine gültige TMDB-Kennung hat, die Funktion aktiv ist und der Cache gültige Credits enthält.

- **Allgemeine Besetzung:** Ist an der aktuellen Position kein Szeneneintrag aktiv, werden lokale Jellyfin-Credits, Zeitachsen-Credits und die noch fehlenden TMDB-Personen zusammen angezeigt. Die TMDB-Zusatzeinträge tragen `key` im Format `tm-<tmdbPersonId>-<roleHash>`, `role` aus TMDB, `imageId: null` und `characterImageId: "tmdb"`. Sie haben keine Stimmen und keine Auftrittszeiten.
- **Szene aktiv:** Ist mindestens ein Szeneneintrag aktiv, liefert die API wie bisher nur die Mitglieder dieser Szene. TMDB-Zusatzpersonen erscheinen dann nicht in dieser Antwort.
- **`tmdb`-Flag:** `Result.tmdb` ist `true`, wenn die aktuell gelieferte Eintragsliste mindestens einen TMDB-Zusatzeintrag enthält; sonst `false`. Der Player zeigt den Attributionshinweis nur bei `true`.
- **Bildroute:** Für TMDB-Zusatzeinträge gilt `characterImageId: "tmdb"`. Der Player lädt das Bild über dieselbe geschützte Route wie lokale Charakterbilder: `GET /SmartXRay/Items/{itemId}/Characters/{key}/Image`. Die Route prüft Anmeldung, Benutzerzugriff auf die Fassung und ob der Schlüssel in der aktuellen Ansicht tatsächlich als TMDB-Zusatz markiert ist. Importierte oder bereits vorhandene Einträge können diesen Weg nicht für TMDB missbrauchen.
- **Lazy Download:** Fehlt das Bild lokal, lädt der Server es bei Bedarf von `https://image.tmdb.org/t/p/w185/<profilePath>` herunter, prüft HTTPS, Host, Pfad, Größe (höchstens 2 MiB) und Magic Bytes (JPEG, PNG oder WebP), schreibt es atomar nach `<DataPath>/smart-xray/tmdb/portraits/<personId>.jpg` und liefert es mit erkanntem Content-Type aus. Nach Ablauf der Frische wird es beim nächsten Bedarf aktualisiert. Die TMDB-Bild-URL und der relative Profilpfad werden nie an den Client gesendet; der Client erhält nur die Plugin-Bildroute. Bei Fehlern antwortet die Route mit 404, sofern kein gültig gespeichertes Bild vorliegt; die übrigen Einträge bleiben nutzbar.
- **Lokale Priorität:** Lokale Jellyfin-Credits und Zeitachsen-Credits haben Vorrang. TMDB ändert weder deren Schlüssel noch deren Bilder, Rollen oder Stimmen.

Die vollständige Antwortstruktur steht in [API.md](API.md#anzeige).

## Cache, Fristen und Bereinigung

Die TMDB-Anreicherung ergänzt SQLite additiv um `tmdb_cache` (Schema 3). Die Tabelle hat die Schlüssel `key` und speichert `state`, `doc`, `fetched`, `nextAttempt` und `attempts`. Es werden keine Szenen, Auftrittszeiten, Sprachrollen, Bilder oder Schlüsselwerte in der Tabelle abgelegt. Porträts liegen separat unter `<DataPath>/smart-xray/tmdb/portraits/`.

- **Frische 30 Tage.** Erfolgreich abgerufene Credits werden 30 Tage ohne neuen Abruf verwendet. Danach wird beim nächsten Bedarf aktualisiert.
- **Stale-Anzeige bis 180 Tage.** Schlägt eine Aktualisierung fehl, bleibt ein gültiger alter Stand bis zur harten Grenze von 180 Tagen nutzbar und wird weiter angezeigt. Für neue Ansichten wird er ab 180 Tagen nicht mehr verwendet; die nächste Bereinigung entfernt ihn und invalidiert die Ansichten.
- **Harte 180-Tage-Grenze.** Der Zeitstempel `fetched` beginnt mit jedem erfolgreichen Abruf neu. Ältere Zeilen werden bei der Bereinigung entfernt; die Ansicht ignoriert sie bereits vorher. Die Grenze hält die TMDB-Vorgabe von höchstens sechs Monaten Cache-Dauer ein.
- **Negative Frist 24 Stunden.** Antworten mit 404 oder leere Credits werden 24 Stunden negativ gespeichert.
- **Bereinigung.** Der Hintergrunddienst prüft höchstens alle zehn Minuten, ob Zeilen und Porträtdateien älter als 180 Tage sind, und entfernt sie. Die Bereinigung läuft unabhängig von einer gerade aktiven Wiedergabe. Ohne laufenden Dienst findet sie nicht statt.
- **Ansichten.** Erfolgreiche Abrufe, Fehlerstatus und Einstellungsänderungen invalidieren die betroffenen Ansichten. Die übrigen Caches (Metadaten, Szenenansichten) bleiben unberührt.

Eine TMDB-Antwort wird auf 1 MiB begrenzt; Bilder auf 2 MiB. Bei ungültigen oder übergroßen Antworten wird kein Inhalt gespeichert.

## Fehler, Wiederholungen und Status

- **Netzwerk-, JSON- oder Formfehler sowie allgemeine 5xx-Antworten:** speichern einen Fehlerstatus und sperren den nächsten Versuch mit wachsendem Backoff (30 Sekunden, dann verdoppelnd bis höchstens eine Stunde). Ein noch gültiger Cache bleibt nutzbar.
- **HTTP 429 oder 503:** berücksichtigen `Retry-After`, begrenzt auf 30–3600 Sekunden. Ohne verwertbaren Header gilt eine Minute.
- **HTTP 404 oder leere Credits:** negative Frist von 24 Stunden.
- **HTTP 401 oder 403:** markieren die Schlüsselquelle 24 Stunden als ungültig; in dieser Zeit werden keine weiteren TMDB-Abrufe mit derselben Quelle versucht. Ein neuer Schlüssel, ein Wechsel der Quelle oder **Einstellungen speichern** setzt die Sperre zurück. Die Admin-Ansicht zeigt dann **ungültig**.
- **Timeout:** Jede Anfrage hat ein Zeitlimit von 10 Sekunden. Es werden ausschließlich die festen HTTPS-Hosts `api.themoviedb.org` und `image.tmdb.org` verwendet; Redirects und Cookies sind deaktiviert.
- **Fehlerisolation:** TMDB-Fehler brechen keinen Szenen-, Import- oder Gesichtsjob ab. Logs nennen nur die Fehlerart und keine URL, keinen Schlüssel und keine Bildpfade.
- **Status:** **Bereit** ist kein Live-Test. Ein Titel kann trotz Status „Bereit“ wegen eines 404, einer leeren Antwort, eines Netzwerkfehlers oder eines abgelehnten Schlüssels ohne Ergänzung bleiben. Gespeicherte Zusatzeinträge können bis zur harten Grenze weiter erscheinen, auch wenn ein späterer Aktualisierungsversuch fehlschlägt.

## Datenschutz, Backup und Rückbau

- **Externer Abruf.** Bei aktivierter Funktion geht der Titel als TMDB-Film- oder Serien-/Staffel-/Folgenkennung an `api.themoviedb.org`; der Schlüssel wird je nach Quelle im Header oder in der Anfrage-URL an TMDB übertragen. Porträts werden von `image.tmdb.org` geladen. Benutzer-ID, Wiedergabezeit, Jellyfin-Sitzung, Mediendateien, Gesichtsbilder und Gesichtserkennungsergebnisse werden dabei nicht an TMDB gesendet. Wie bei jedem externen Abruf sieht TMDB die Server-IP und die angefragten Kennungen.
- **Kein Upload von TMDB-Daten an den Szenenkatalog.** TMDB-Abrufe und der optionale Szenenkatalog sind getrennt. Der Szenenkatalog erhält keine TMDB-Credits oder -Bilder.
- **Schutz des Schlüssels.** Schlüssel nur in der Dienstumgebung oder der Jellyfin-TMDB-Plugin-XML hinterlegen, nicht in Kommandozeilen, Browser-Einstellungen, Tickets oder Logs. Die Plugin-Einstellungen enthalten keinen Schlüssel; die API liefert nur Status und Quellbezeichnung.
- **Cache und Backup.** Der Cache liegt in `<DataPath>/smart-xray/cache.db` (Tabelle `tmdb_cache`) und `<DataPath>/smart-xray/tmdb/portraits/`. Beide gehören zum Datenordner `smart-xray` und damit in ein konsistentes Backup bei gestopptem Server. Die TMDB-Porträts sind nicht mit dem Gesichtserkennungs-Porträtcache unter `<DataPath>/smart-xray/portraits/` identisch.
- **Abschalten.** Funktion im Dashboard ausschalten und speichern: keine neuen TMDB-Abrufe, gespeicherte Zusatzeinträge werden nicht mehr angezeigt. Der Cache bleibt für eine spätere Reaktivierung bis zur Frist erhalten.
- **Dauerhaft entfernen.** Funktion ausschalten, Jellyfin stoppen, Datenverzeichnis sichern, `<DataPath>/smart-xray/tmdb/portraits/` entfernen und die Zeilen der Tabelle `tmdb_cache` in `cache.db` löschen (z. B. mit SQLite-Werkzeugen bei gestopptem Dienst). Ein Löschen der gesamten `cache.db` entfernt zugleich Zeitachsen, Stimmenkorrekturen und Gesichtsergebnisse und sollte nur bewusst erfolgen. Der automatische 180-Tage-Lauf entfernt Cache-Inhalte auch ohne manuellen Eingriff.

## Tests und nicht geprüfte Grenzen

- 30 TMDB-Entwicklertests prüfen mit einem Fake-HTTP-Handler unter anderem Schlüsselpriorität und Header, Film-/Episodenpfade, Normalisierung und Obergrenzen, Merge-Vorrang, Cache-Fristen, Backoff, 401/403-Sperre, Bildvalidierung und die Abwesenheit von Schlüssel und Anfrage-URL in Logs.
- Die DOM-Tests prüfen die TMDB-Porträts über die Charakterbild-Route, bestehende Bildpfade und den Attributionshinweis nur bei `tmdb: true`. Sie prüfen nicht die reale Darstellung im Browser.
- Die TMDB-Tests senden **keine echten Anfragen an TMDB** und prüfen keine echten Schlüssel, keine reale Verfügbarkeit oder Qualität der TMDB-Daten und keine Urheber- oder Nutzungsrechte einzelner Inhalte. Ein Live-Lauf mit einem echten Schlüssel und realen Titeln ist nicht Teil der automatisierten Prüfung.
- Ein nativer Ubuntu-/systemd-Lauf des Installers und ein Live-Betrieb mit echtem TMDB-Schlüssel wurden nicht geprüft. Weitere allgemeine Testgrenzen stehen in der [README](../README.md#build-und-tests).
