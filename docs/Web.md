# Smart X-Ray in Jellyfin Web

Das Server-Plugin bringt die Verwaltungsseite mit. Für die X-Ray-Schaltfläche muss zusätzlich der verwendete Webclient die mitgelieferte Datei `player.js` laden. Das Plugin verändert keine Dateien von Jellyfin Web. Ohne dieses Skript bleiben Import, Datenbank und API nutzbar.

Alternativ zur Datei-Einbindung kann die Datei über den [JavaScript Injector](#javascript-injector) geladen werden.

## Verwaltung

1. Als Administrator im Dashboard unter **Plugins → Smart X-Ray** öffnen. **Statistik aktualisieren** aktualisiert nur die Übersicht. Die Trefferquote bezieht sich auf Cache-Zugriffe. „Ohne Szenendaten“ zählt bereits erfasste Titel ohne gespeicherte Auftritte. Treffer oberhalb der konfigurierten Schwelle sind damit für einen bestimmten Zeitpunkt noch nicht garantiert. Die CPU-Zeit und der Arbeitsspeicher beziehen sich auf den gesamten Jellyfin-Prozess. SQLite umfasst Datenbank und vorhandene WAL- und SHM-Dateien.
2. Unter **Bibliotheken und Datenquellen** alle oder einzelne Bibliotheken freigeben. Änderungen mit **Einstellungen speichern** übernehmen. Die externe Quelle benötigt die serverseitigen Variablen `SMARTXRAY_URL` und `SMARTXRAY_TOKEN` sowie beide Optionen **Externe Szenendaten abrufen** und **Fehlende Zuordnungen lokal prüfen**. Ohne Bildabgleich lassen sich fremde Schnittfassungen nicht bestätigen. Das Token erscheint in keinem Formular.
3. Unter **Titel prüfen, Szenen importieren und Stimmen bearbeiten** einen Titel oder die Jellyfin-ID einer Fassung suchen. Die Suche zeigt bis zu 30 Treffer und unterscheidet beim Abruf gemeldete Medienfassungen. Zur Kontrolle die angezeigte Jellyfin-ID prüfen. Nur JSON für diese Fassung auswählen und die Datei bis 4 MiB importieren. HTTP 204 bedeutet gespeichert. Bei HTTP 202 wartet die Zeitachse auf lokalen Bildabgleich. HTTP 409 kann unter anderem bedeuten, dass der notwendige lokale Abgleich deaktiviert ist. Die Freigabe und Fassung prüfen. Eine vorgemerkte Zeitachse liefert erst nach erfolgreicher Prüfung Szenendaten.
4. Eine Rolle wählen, Original- oder Synchronstimme festlegen, einen Sprachcode wie `de`, `en`, `it` oder `ja` und den belegten Namen eintragen. **Stimme speichern** legt eine manuelle Korrektur an. Es gibt je Rolle eine Originalstimme und je normalisierter Sprache eine Synchronstimme. **Korrektur entfernen** hebt die entsprechende manuelle Auswahl auf. Die ursprüngliche Angabe kann danach wieder erscheinen.
5. Für ein eigenes Charakterbild muss der lokale Import beim passenden Eintrag `"characterImage": true` enthalten. Ein zugelassenes JPEG bis 2 MiB unter `<Jellyfin-DataPath>/smart-xray/characters/<itemId>/<key>.jpg` für den Dienst lesbar ablegen. Die ID besteht hier aus 32 kleinen Hexadezimalzeichen ohne Bindestriche. Die Bildanfrage verwendet die Berechtigung und tatsächliche Medien-ID aus der API-Antwort. Fehlende Bilder werden durch Initialen ersetzt.

## Gesichtserkennung für einen Film oder eine Folge

1. Das Hilfsprogramm und die Modelle nach [Gesichter.md](Gesichter.md) auf dem Server einrichten. Für den ersten Versuch einen Titel ohne Zeitachse, mit vorhandenen Trickplay-Bildern und lokal gespeicherten Jellyfin-Porträts der Besetzung wählen. Die Suche und Auswahl eines Titels starten keinen Gesichtsabgleich.
2. Unter **Bibliotheken und Datenquellen** zunächst nur die gewünschte Bibliothek freigeben. **Lokale Gesichtserkennung aktivieren** anhaken und **Einstellungen speichern**. Diese Funktion ist unabhängig vom Bildabgleich anderer Schnittfassungen und vom externen Szenenserver. Die gesonderte FFmpeg-Option zunächst ausgeschaltet lassen. **Statistik aktualisieren** zeigt, ob die Einrichtung der Gesichtserkennung erkannt wurde.
3. Unter **Titel prüfen, Szenen importieren und Stimmen bearbeiten** den gewünschten Film oder die Folge suchen und die richtige Fassung wählen. Im Bereich **Lokale Gesichtserkennung** die **Position in Sekunden** eintragen, etwa 87 für 1 Minute 27 Sekunden. **Minute prüfen** fordert gezielt das betreffende 60-Sekunden-Fenster an. HTTP 202 bedeutet vorgemerkt, 204 bereits geprüft. Bei 409 die vorhandenen Szenendaten, die Porträts und die Einrichtung kontrollieren.
4. Nach kurzer Zeit **Statistik aktualisieren** anklicken. Die Zähler „Geprüfte Zeitfenster“ und „Erkannte Auftritte“ gelten für alle erfassten Titel. Ein geprüftes Fenster kann null Treffer haben. Im Webplayer die betreffende Stelle anspringen und **X-Ray** öffnen. Bei einem Treffer erscheint „Geschätzt“ mit dem Ähnlichkeitswert. Ohne verlässliche Zuordnung bleibt die allgemeine Besetzung sichtbar.

Auch die tatsächliche Wiedergabe kann eine Prüfung auslösen. Dazu muss das Panel nicht geöffnet sein. Das Öffnen des X-Ray-Panels oder ein reiner Titellookup lösen dagegen keine Gesichtserkennung aus. Bei aktivierter Drosselung begrenzt der Dienst die Analyse während der Wiedergabe. Weitere gleichzeitige Streams können die Arbeit verzögern. Für die Gesichtserkennung wird kein Bibliotheksscan gestartet.

**Bei fehlenden Trickplay-Bildern FFmpeg verwenden** erlaubt zusätzlich bis zu vier Einzelbilder je Fenster aus der lokalen Mediendatei, wenn Vorschauen fehlen oder unlesbar sind oder weniger als zwei auswertbare Trickplay-Bilder vorliegen. Das kann die Serverlast erhöhen. Der Startwert für die **Mindestähnlichkeit (Kosinus)** ist 0,55. Eine Erhöhung bis 0,85 schränkt Treffer ein. Der Kosinuswert ist keine Prozentangabe zur Erkennungssicherheit. Für das Hilfsprogramm sind zunächst 512 MiB vorgesehen. Gesichtsmerkmale werden nur im Arbeitsspeicher verarbeitet. Erkannte Auftritte bleiben als lokale Szenendaten erhalten. Sie werden nur bei aktivierter Gesichtserkennung angezeigt; das Abschalten verwirft ausstehende Fenster, löscht aber keine bereits gespeicherten Ergebnisse. Die Funktion erkennt nur bereits in Jellyfin geführte Darsteller mit lokalem Porträt, keine unbekannten Personen. Einzelheiten zu Porträts, Grenzen und Einrichtung stehen in [Gesichter.md](Gesichter.md).

## Webplayer unter Ubuntu aktivieren

Mit dem Standardpaket `jellyfin-web` im Wurzelverzeichnis der entpackten Smart-X-Ray-Quellen starten. Die folgenden Befehle ermitteln die Webdatei aus der Paketliste und legen vor der Änderung eine Sicherung an. Bei einer separaten Webinstallation die Schritte am tatsächlichen Webserver durchführen. Die Änderung an `index.html` betrifft alle Webnutzer dieses Servers.

```bash
(
  set -eu
  index=$(dpkg-query -L jellyfin-web | grep -E '/web/index\.html$')
  test -f "$index"
  test -f src/Web/player.js
  grep -q '</body>' "$index"
  web=$(dirname "$index")
  sudo install -m 0644 src/Web/player.js "$web/smart-xray.js"
  if ! grep -Fq 'src="smart-xray.js"' "$index"; then
    sudo cp -p "$index" "$index.sxr-backup-$(date +%Y%m%d-%H%M%S)"
    sudo sed -i 's|</body>|<script defer src="smart-xray.js"></script></body>|' "$index"
  fi
)
```

Alternativ die Datei unter dem Namen `smart-xray.js` neben `index.html` bereitstellen und `<script defer src="smart-xray.js"></script>` unmittelbar vor `</body>` einfügen. Beim Einsatz statischer Komprimierung oder eines Proxy-Caches die tatsächlich ausgelieferte HTML-Datei prüfen. Browser neu laden und bei Bedarf den Site-Cache erneuern. Nach einem Update von Jellyfin Web kann die Änderung erneut nötig sein. Zum Rückbau die eingefügte Skriptzeile bzw. nur das Skriptelement entfernen und die Kopie `smart-xray.js` löschen. Keine alte Sicherung über eine neuere Jellyfin-Version kopieren.

## JavaScript Injector

Statt `index.html` zu ändern, kann `src/Web/player.js` in der Jellyfin-Instanz über das separate Plugin [JavaScript Injector](https://github.com/n00bcodr/Jellyfin-JavaScript-Injector) geladen werden. Dieses Plugin gehört nicht zu Smart X-Ray und wird separat installiert und gepflegt. In der geprüften Nutzerinstanz ist dort ein Eintrag mit folgenden Einstellungen hinterlegt:

- **Name:** `Smart X-Ray Player`
- **Code:** der vollständige Inhalt von `src/Web/player.js` als Inline-Skript
- **Enabled:** aktiviert
- **Requires Authentication:** aktiviert

Der Eintrag wirkt für die gesamte Jellyfin-Instanz; sichtbar ist die Ergänzung nur für angemeldete Benutzer mit Zugriff auf die jeweilige Bibliothek und Fassung. Das Plugin aktualisiert den Injector-Eintrag **nicht automatisch**. Nach einer Aktualisierung von Smart X-Ray den Inhalt des Eintrags manuell durch die neue `src/Web/player.js` ersetzen, speichern und die Browser neu laden. Zum Rückbau den Eintrag im JavaScript Injector löschen oder deaktivieren; Smart X-Ray verändert Jellyfin Web weiterhin nicht selbst. Die Datei-Einbindung über `index.html` bleibt die Alternative ohne zusätzliches Plugin.

## Bedienung und Grenzen

* Im HTML5-Videoplayer erscheint das X-Ray-Fenster automatisch, sobald die Maus über den Videoplayer bewegt wird; ein Klick auf **X-Ray** ist dafür nicht nötig. Es bleibt offen, solange der Zeiger über dem Player (Bild, Bedienleiste, Titelzeile) oder dem Panel ist. Verlässt der Zeiger beides – im vollflächigen Player etwa beim Verlassen des Browserfensters –, schließt es nach 400 ms. Ein Wechsel vom Player in das Panel oder zurück unterbricht das Schließen. Das Öffnen per Hover stiehlt keinen Fokus.
* **X-Ray** neben dem Zahnrad heftet das Fenster an: Ein Klick öffnet es und hält es auch dann offen, wenn der Zeiger Player und Panel verlässt; ein weiterer Klick schließt es. War das Fenster nur per Hover geöffnet, heftet der erste Klick es an und der zweite schließt es. Auf Touch-Geräten und bei Tastaturbedienung ist der Klick der Weg: Ein Tippen auf den Player öffnet nichts, ein Tippen auf **X-Ray** öffnet und schließt das angeheftete Fenster.
* **×** (Schaltfläche „X-Ray schließen“) und **Escape** schließen das Fenster und setzen den Fokus auf **X-Ray** zurück. Solange der Zeiger im Player bleibt, öffnet es sich danach nicht sofort wieder; erst nach dem Verlassen und erneutem Hineinfahren oder nach einem Klick auf **X-Ray** erscheint es wieder. Nur ein geöffnetes Fenster ruft Positionsdaten ab. Wiedergabeereignisse des Servers können unabhängig davon den Import auslösen.
* Ergänzt der Server die Besetzung um TMDB-Daten, erscheint unter der Liste der Hinweis „Besetzung und Bilder teilweise von TMDB. Nicht von TMDB unterstützt oder zertifiziert.“ Er wird nur eingeblendet, wenn die Item-Antwort `tmdb: true` enthält. TMDB-Zusatzpersonen erscheinen mit Porträt wie lokale Charakterbilder; das Bild lädt das Skript über dieselbe geschützte Route `SmartXRay/Items/{itemId}/Characters/{key}/Image` per authentifiziertem Abruf. Die TMDB-Ergänzung dient nur der Anzeige und wird nicht für die Gesichtserkennung verwendet.
* **In dieser Szene** bedeutet, dass mindestens ein Auftritt die jeweilige Anzeigeschwelle erreicht. Die Zeitangabe beschreibt das gültige Intervall. **Allgemeine Besetzung** weist ausdrücklich auf eine fehlende Zuordnung für diese Position hin. Über den Namen und die Stimmen lassen sich am Desktop Quellenhinweise per Maus anzeigen. Bei lokalen Schätzungen benennt der Hinweis zusätzlich die Bildquelle, etwa Trickplay oder FFmpeg.
* Das Skript beobachtet die Videoposition bei geöffnetem Fenster ungefähr alle 240 ms. Bei einem Sprung verwirft es veraltete Antworten. Das lokale Ergebnis gilt von `startMs` einschließlich bis `endMs` ausschließlich. Im selben Intervall wird frühestens nach sechs Sekunden erneut nach aktualisierten Daten gefragt. An Grenzen erfolgt der Abruf früher. Der Server erhält die Position in Millisekunden. Progressive Transcodierungen mit erkennbarem `StartTimeTicks` werden bei zurückgesetzter Zeitbasis berücksichtigt. Externe Player und unbekannte Zeitversätze sind nicht abgedeckt.
* Wenn der Browser eine eindeutig aktivierte Audiospur mit Sprachcode meldet, wird sie berücksichtigt. Sonst verwendet der Server die Jellyfin-Sitzung des Benutzers und des Geräts. Versions- und Sprachwechsel können bis zum nächsten Wiedergabebericht und Abruf verzögert erscheinen. Fehlt die Sprachangabe, wird keine Synchronstimme geraten. Angezeigte Originalstimmen bleiben ausdrücklich als solche markiert.

## Geprüfte Clients

| Client | Befund |
| --- | --- |
| [Jellyfin Web 12.4](https://github.com/jellyfin/jellyfin-web/blob/0a580ce8df89282dfd120b6d5efb8e106da23bd5/src/apps/legacy/controllers/playback/video/index.html) | Zielplattform. Skript und Verwaltungsseite per DOM-Tests geprüft, Player auch gegen das originale HTML dieser Version. Die [Bewertungsschaltfläche](https://github.com/jellyfin/jellyfin-web/blob/0a580ce8df89282dfd120b6d5efb8e106da23bd5/src/elements/emby-ratingbutton/emby-ratingbutton.js) liefert die Titel-ID. Der [PlaybackManager](https://github.com/jellyfin/jellyfin-web/blob/0a580ce8df89282dfd120b6d5efb8e106da23bd5/src/components/playback/playbackmanager.js) meldet die Fassung und Tonspur an Jellyfin. Diese DOM-Struktur ist eine versionsabhängige Integrationsstelle. |
| [Jellyfin Android](https://github.com/jellyfin/jellyfin-android/blob/b13ea09037b4575cd1de49144da5fa611947cbbc/app/src/main/java/org/jellyfin/mobile/webapp/WebViewFragment.kt) | Eine WebView kann die Erweiterung nur nutzen, wenn sie das angepasste Web-Frontend und dessen HTML5-Player verwendet. Ungetestet. Eigene oder externe Player erhalten keine Schaltfläche. |
| [Swiftfin](https://github.com/jellyfin/Swiftfin/blob/a127a7d81c292c60802ecd8c13321941e6e0ed07/Shared/Views/VideoPlayer/Components/Toolbar/VideoPlayer%2BToolbar.swift) und [Streamyfin](https://github.com/streamyfin/streamyfin/blob/a4a933d49f814ba0eb2ccae8bc87fa16d17943a8/components/video-player/controls/Controls.tsx) | Die untersuchten Bedienelemente verwenden SwiftUI bzw. React Native. Für die Smart-X-Ray-API brauchen diese Spieler eine eigene Integration. Diese Lieferung enthält keine entsprechende Änderung an den Apps. |
| Weitere TV-, Desktop-, Cast- und Drittanbieter-Clients | Keine zugesicherte Unterstützung. Clients mit frei implementierbarer Oberfläche können anhand ihrer tatsächlichen Medien-ID, Position und Tonspur den authentifizierten Endpunkt nutzen. |

## Tests

Im separaten Browsertest mit Jellyfin Web 12.4 und Edge 159 unter Windows wurden die Verwaltungsseite, das Speichern, die Titelsuche, die Rollenauswahl und die X-Ray-Schaltfläche am laufenden Testvideo geprüft. Der Test zeigt bei Sekunde zwei die Originalstimme und die zum deutschen Ton passende Synchronstimme. Beim Sprung auf Sekunde acht wechselt der Titel zu „Allgemeine Besetzung“. Die Bilder zeigen synthetische Daten aus dem Import.

Die Screenshots sind in der README des Quellarchivs verlinkt.

Im Verzeichnis `webtests` mit Node.js 20 oder neuer `npm ci --ignore-scripts` und `npm test` ausführen. Für den Test mit dem originalen Webplayer-HTML die Umgebungsvariable `JELLYFIN_VIDEO_HTML` auf `src/apps/legacy/controllers/playback/video/index.html` eines lokalen Jellyfin-Web-12.4-Checkouts setzen. Die 22 Tests simulieren Jellyfins API-Client mit jsdom. Sie prüfen unter anderem Zeitsprünge, Audiowechsel, sichere Textausgabe, Berechtigungsfehler, Bilder, Einstellungen, Import, Korrekturen, die gezielte Anforderung eines Zeitfensters und die Anzeige geschätzter Treffer. Acht Tests gelten dem Hover-Verhalten: Öffnen ohne Klick und ohne Fokusverlust, verzögertes Schließen nach dem Verlassen, Verweilen über Panel und Titelzeile, Anheften und Toggeln per Klick, Schließen per **×** und **Escape** ohne sofortiges Wiederöffnen, Touch und Tastatur sowie ein Player-Neuaufbau. Zwei weitere Tests decken die TMDB-Anzeige ab: Porträts mit dem Marker `tmdb` werden über dieselbe Charakterbild-Route wie lokale Bilder geladen, die bestehenden Bildpfade bleiben erhalten, und der Attributionshinweis erscheint nur bei `tmdb: true`. Die Tests prüfen weder Videodekodierung noch die optische Darstellung im Browser.

Die automatische Anzeige wurde zusätzlich in einem lokalen Jellyfin-Web-12.4-Player mit Edge 159 und einem Testvideo geprüft: Öffnen ohne Klick, Verweilen über Panel und Titelzeile, verzögertes Schließen nach dem Verlassen des Browserfensters, Anheften per Klick, Schließen per **×** und **Escape** ohne sofortiges Wiederöffnen sowie Touch (Wischen öffnet nicht, Tippen auf **X-Ray** öffnet und schließt).

Für die Abnahme auf dem eigenen Server eine bekannte Zeitachse inklusive Lücke importieren. Beim Sprung in die Lücke muss die allgemeine Besetzung erscheinen. Anschließend die Sprache wechseln, das Ergebnis nach dem nächsten Wiedergabebericht prüfen und mit einem Benutzer ohne Zugriff auf die Bibliothek kontrollieren, dass keine Besetzungsdaten verfügbar sind.
