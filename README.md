<img src="icon.png" alt="Smart X-Ray" width="120">

# Smart X-Ray 0.3.0.0

Zeigt, welche Schauspieler in der aktuellen Szene zu sehen sind – für Filme und Serienfolgen in Jellyfin. Die Zuordnung läuft lokal auf dem eigenen Server. Optional lassen sich fehlende Besetzungsangaben und Porträts aus TMDB ergänzen; diese Ergänzung dient ausschließlich der Anzeige.

**Status:** Frühe Version. Szenen aus geprüften Importen werden direkt angezeigt. Die optionale lokale Gesichtserkennung für Titel ohne Szenendaten wurde mit synthetischen Testmedien geprüft; eine belastbare Genauigkeitsmessung für kommerzielle Filme und Serien steht aus. Die optionale TMDB-Anzeige ist implementiert und wird mit einem Fake-HTTP-Handler getestet; ein Live-Lauf mit echtem Schlüssel steht aus.

**Besetzung kann fehlen oder falsch sein.** Ohne ausreichende Belege bleibt die Anzeige bei „Allgemeine Besetzung“. Geschätzte Treffer sind als solche gekennzeichnet und ersetzen keine geprüften Szenendaten. TMDB liefert nur Besetzung und Porträts, keine Szenenzeiten.

**Schnellstart:** [In Jellyfin installieren](#in-jellyfin-installieren) · [Ein-Kommando-Installer](deploy/README.md) · [TMDB-Anzeige](docs/TMDB.md) · [Gesichtserkennung](docs/Gesichter.md) · [Webplayer](docs/Web.md) · [Dokumentation](#dokumentation)

## In Jellyfin installieren

Smart X-Ray benötigt **Jellyfin Server 12.4.0** mit .NET 10. Für Jellyfin 10.11 ist dieses Paket nicht geeignet. Die optionale Gesichtserkennung richtet sich nach [docs/Gesichter.md](docs/Gesichter.md); die optionale TMDB-Anzeige nach [docs/TMDB.md](docs/TMDB.md).

### Ein-Kommando-Installer (native Ubuntu/Debian, systemd)

Für native Jellyfin-Installationen mit systemd steht [`deploy/install.sh`](deploy/install.sh) bereit. Das Skript ergänzt das Plugin-Repository, installiert oder aktualisiert Smart X-Ray 0.3.0.0 über die Jellyfin-API, sichert alte Plugin-Ordner, richtet den optionalen Gesichts-Worker unter `/opt/smart-xray/face` ein, setzt `SMARTXRAY_FACE_HOME` per systemd-Drop-in, startet Jellyfin neu und prüft Status, Version, `faceReady` sowie einen Worker-Smoke-Test.

Der Installer **aktiviert die Gesichtserkennung nicht**, ändert keine Plugin-Einstellungen und setzt **keinen TMDB-Schlüssel**. Docker/Container werden abgelehnt. Der Admin-Benutzername wird sichtbar und das Passwort verdeckt (ohne Echo) über `/dev/tty` abgefragt; es gibt keine Passwort- oder Schlüsselargumente. `--dry-run`, alle Optionen, Rückbau und Testgrenzen stehen in [deploy/README.md](deploy/README.md).

Nach Veröffentlichung des Release-Tags `v0.3.0.0`:

```bash
curl -fsSL https://raw.githubusercontent.com/Sorogoro/SmartXRay/v0.3.0.0/deploy/install.sh | sudo bash
```

Die URL setzt den Tag `v0.3.0.0` voraus. Für einen vorher geprüften Lauf das Skript zuerst herunterladen, ansehen und mit `--dry-run` starten; die Befehle stehen in [deploy/README.md](deploy/README.md#ein-befehl).

### Über das Plugin-Repository (manuell)

1. **Plugin-Repository in Jellyfin hinzufügen.** Im Dashboard unter **Plugins → Repositories** diese URL eintragen und speichern:

   ```text
   https://raw.githubusercontent.com/Sorogoro/SmartXRay/main/repository/manifest.json
   ```

   Falls der Katalog die neue Quelle nicht sofort zeigt, Jellyfin einmal neu starten. Im Plugin-Katalog unter **Verfügbar** erscheint **Smart X-Ray 0.3.0.0** als aktuelle Version; 0.2.0.0 bleibt als ältere Version im Manifest. Installieren und Jellyfin anschließend neu starten.

2. **Bibliotheken freigeben und Funktionen einschalten.** Im Dashboard unter **Plugins → Smart X-Ray** die gewünschten Bibliotheken auswählen und speichern. Die lokale Bildanalyse für andere Schnittfassungen, die lokale Gesichtserkennung und die TMDB-Anzeige sind getrennt schaltbar und anfangs aus. Die TMDB-Anzeige benötigt zusätzlich einen serverseitigen Schlüssel; sie bleibt reine Anzeige.

3. **Szenen bereitstellen oder Gesichtserkennung einrichten.** Für bereits geprüfte Szenen eine `smart-xray/1`-Datei importieren, eine passende Begleitdatei neben die Mediendatei legen oder den optionalen Szenenkatalog anbinden. Für Titel ohne Szenendaten kann stattdessen die [lokale Gesichtserkennung](docs/Gesichter.md) eingerichtet werden. Sie benötigt einmalig Python-Umgebung und Modelle auf dem Server; die Modelle sind nicht Teil des Plugin-Pakets. Die optionale TMDB-Anzeige ergänzt nur Besetzung und Porträts und ist kein Ersatz für Szenendaten; vor der Aktivierung die [TMDB-API-Bedingungen](https://www.themoviedb.org/api-terms-of-use) prüfen.

4. **X-Ray im Webplayer öffnen.** Die Schaltfläche **X-Ray** erscheint im HTML5-Player, wenn `src/Web/player.js` in Jellyfin Web eingebunden ist – entweder über die Datei `smart-xray.js` oder über den JavaScript Injector. Beide Wege stehen in [docs/Web.md](docs/Web.md). Das Plugin verändert Jellyfin Web nicht von selbst und aktualisiert einen Injector-Eintrag nicht automatisch.

Die manuelle Installation aus dem ZIP-Archiv, ein Funktionstest und die TMDB-Schlüsseloptionen sind in [INSTALL.md](INSTALL.md) beschrieben. Ein Beispiel für eine Zeitachse liegt unter [examples/Film.smartxray.json](examples/Film.smartxray.json).

## Was Smart X-Ray kann

- **Bestätigte Auftritte anzeigen.** Geprüfte Szenen aus Importen, Begleitdateien oder dem eigenen Szenenkatalog werden mit Besetzung, Rollen und belegten Stimmen dargestellt.
- **Lokale Gesichtserkennung ohne Szenendaten.** Für Filme und Serienfolgen ohne Zeitachse vergleicht der Server die vorhandene Jellyfin-Besetzung mit lokalen Porträts. Bevorzugt werden vorhandene Trickplay-Bilder; FFmpeg wird nur bei ausdrücklich aktivierter Option und fehlenden oder unzureichenden Vorschauen verwendet.
- **Nur bei Bedarf.** Die Gesichtserkennung prüft ausschließlich ein angefordertes 60-Sekunden-Fenster, ausgelöst durch **Minute prüfen** oder Wiedergabeereignisse. Ein Bibliotheksscan, ein Titellookup oder das Öffnen des X-Ray-Panels löst sie nicht aus. Titel mit vorhandenen Szenen werden nicht analysiert.
- **X-Ray per Hover.** Im Webplayer öffnet sich das Panel automatisch, sobald die Maus über Video, Bedienleiste oder Titelzeile bewegt wird. Ein Klick auf **X-Ray** heftet es an; Touch und Tastatur verwenden den Klick. Die Details stehen in [docs/Web.md](docs/Web.md#bedienung-und-grenzen).
- **TMDB-Anzeige (optional).** Fehlende Personen und Porträts können aus Film- oder Episoden-Credits ergänzt werden. Lokale Jellyfin- und Zeitachsen-Credits haben Vorrang. TMDB liefert keine Szenen, keine Sprachbelegung und keine Gesichtsreferenzen; die TMDB-API-Bedingungen untersagen die Nutzung im Zusammenhang mit ML/KI. Einzelheiten in [docs/TMDB.md](docs/TMDB.md).
- **Andere Schnittfassungen.** Belegte Auftritte lassen sich über Bildanker auf andere Fassungen übertragen; nur ausreichend bestätigte Abschnitte werden übernommen.
- **Stimmen nach Tonspur.** Originalstimmen und belegte Synchronstimmen werden passend zur erkannten Audiospur angezeigt. Manuelle Korrekturen bleiben lokal.
- **Standalone-Katalog.** Der optionale zentrale Szenendienst ist getrennt vom Plugin betreibbar und nutzt eigene Tokens. Er ist standardmäßig nicht angebunden.

<img width="1200" height="836" alt="Screenshot 2026-12-28 022104" src="https://github.com/user-attachments/assets/5274822a-9b31-4549-b5c3-75f7a45a61ff" />
<img width="1201" height="1111" alt="Screenshot 2026-12-28 022121" src="https://github.com/user-attachments/assets/657a6b2f-4ad6-46a3-bc8a-4e4ba2f3e6f2" />



## So arbeitet es

1. **Lokale Daten zuerst.** Ein bestätigter Import hat Vorrang. Danach prüft der Hintergrunddienst Begleitdateien und den optionalen Szenenkatalog. Ohne belastbare Zuordnung bleibt die allgemeine Besetzung sichtbar.
2. **Szenen statt Raten.** Die lokale Gesichtserkennung ordnet nur Personen zu, die bereits in der Jellyfin-Besetzung stehen und für die ein lokales Porträt existiert. Es werden keine unbekannten Personen benannt, keine Rollen aus mehrdeutigen Porträts abgeleitet und keine Synchronstimmen aus Gesichtern erraten.
3. **Trickplay zuerst.** Vorhandene Jellyfin-Trickplay-Kacheln liefern die Bildproben, ohne neue Trickplay-Erzeugung anzufordern. Jellyfin-FFmpeg wird nur als optionaler Rückfall für einzelne Bilder verwendet, wenn die Voraussetzungen dafür aktiviert sind.
4. **Evidenz statt Einzeltreffer.** Ein Gesichtstreffer zählt nur, wenn er die Schwelle erreicht, sich ausreichend vom zweitbesten Porträt unterscheidet und durch eine nahe benachbarte Beobachtung bestätigt wird. Kurze oder weit auseinanderliegende Stichproben werden nicht überbrückt.
5. **Lokale Verarbeitung.** Der Python-Worker läuft getrennt vom Jellyfin-Prozess, mit reduzierter Umgebung und begrenztem Speicher. Gesichtsmerkmale existieren nur im Arbeitsspeicher; in der Datenbank stehen lediglich Zeitintervalle, Besetzungsschlüssel, Kosinuswert und Bildquelle.
6. **TMDB getrennt von Szenen und Gesicht.** Die TMDB-Anzeige wird nur bei aktivierter Funktion und vorhandenem Schlüssel tätig. Sie fragt die festen TMDB-Hosts für geöffnete oder gespielte Titel ab, hält die Antworten im eigenen Cache und ergänzt nur fehlende Personen in der Anzeige. Sie verändert weder `Media.Cast` noch Zeitachsen oder die Gesichtserkennung. TMDB-Credits werden nach 30 Tagen aktualisiert; nach 180 Tagen werden sie nicht mehr verwendet und bei der nächsten Bereinigung entfernt.

## Grenzen

- Die Gesichtserkennung ist eine Wiedererkennung der bereits geführten Besetzung, keine automatische Identifikation unbekannter Personen.
- Ähnlichkeitswerte sind Kosinuswerte und keine kalibrierten Trefferwahrscheinlichkeiten. Maske, Blickrichtung, Licht, kleine Gesichter, fehlende Porträts und weite Trickplay-Abstände können Treffer verhindern.
- Die Analyse ist absichtlich konservativ: Sie prüft nur angeforderte Fenster, nicht die ganze Bibliothek. Fehlende Szenen führen zur allgemeinen Besetzung statt zu einer Vermutung.
- Für fremde Schnittfassungen ist weiterhin ein Bildabgleich mit ausreichenden Ankern nötig. Die Gesichtserkennung synchronisiert keine Fassungen.
- Die TMDB-Anzeige liefert **keine Szenenzeiten** und **keine Gesichtsreferenzen**. Sie kann fehlende Namen oder Rollen nur ergänzen, wenn die TMDB-Daten vorhanden und gültig sind; sie garantiert keine vollständige oder richtige Besetzung. Ein bestehender lokaler Eintrag wird nicht um ein TMDB-Bild ergänzt. Bei aktiven Szeneneinträgen werden keine TMDB-Zusatzpersonen in die Szenenliste gemischt.
- Die TMDB-API-Bedingungen untersagen die Nutzung von TMDB-Daten im Zusammenhang mit maschinellem Lernen oder KI, einschließlich Training. Deshalb bleiben TMDB-Porträts und -Credits aus der Gesichtserkennung heraus. Attributionspflichten, die Cache-Grenze von sechs Monaten und die Regelung für kommerzielle Nutzung trägt der Betreiber.
- Das Plugin installiert keinen Client-Code auf nativen Drittanbieter-Apps. Für Jellyfin Android, Swiftfin, Streamyfin und weitere Clients ist eine eigene Integration nötig; die geprüften Grenzen stehen in [docs/Web.md](docs/Web.md).

## Last und Datenschutz

- **Kein Vollscan.** Bildanalyse, Gesichtserkennung und TMDB-Anfragen starten nur bei Bedarf; es gibt keinen automatischen Lauf über die gesamte Bibliothek. Die TMDB-Anzeige nutzt die vorhandenen normalen Jobs und hat keine eigene Warteschlange.
- **Wiedergabe hat Vorrang.** Während aktiver Wiedergaben verschiebt der Dienst neue Bildaufträge; der Gesichts-Worker erhält dann einen Thread und der FFmpeg-Rückfall höchstens 30 % aktive Zeit. Einzelne Einstellungen begrenzen Threads, Arbeitsspeicher, aktive FFmpeg-Zeit, GPU-Zugriff und Stream-Drosselung.
- **Lokal.** Der Gesichts-Worker startet nur aus dem Hintergrunddienst, erhält lokale Dateipfade und kommuniziert über eine lokale Pipe. Gesichtserkennung und Bildabgleich senden nichts an den Szenenkatalog oder an Dritte. Externe Abrufe erfolgen nur über den ausdrücklich aktivierten Szenenkatalog und die ausdrücklich aktivierte TMDB-Anzeige.
- **TMDB-Egress und Cache.** Bei aktiver TMDB-Anzeige gehen nur die TMDB-Kennung des Titels und der serverseitige Schlüssel an die festen Hosts `api.themoviedb.org` und `image.tmdb.org`; keine Jellyfin-Benutzer-ID, Wiedergabezeit, Mediendatei, kein Porträt und keine Gesichtserkennungsdaten. Der Server lädt Porträts nur bei Bedarf und liefert sie über die geschützte Charakterbild-Route aus; TMDB-Bild-URLs werden nicht an den Client gegeben. TMDB-Credits und -Status liegen in der Tabelle `tmdb_cache` der SQLite-Datei, Porträts unter `<DataPath>/smart-xray/tmdb/portraits/`. Der Schlüssel steht nur in der Dienstumgebung oder der Jellyfin-TMDB-Konfiguration, nie in Einstellungen, API-Antworten oder Logs. Nach 180 Tagen werden TMDB-Daten nicht mehr verwendet und bei der nächsten Bereinigung entfernt. [docs/TMDB.md](docs/TMDB.md)
- **Vertrauliche Daten.** Die SQLite-Datei enthält Besetzung, Szenen, TMDB-Anzeigedaten und lokale Gesichtsergebnisse, aber keine Videos, Gesichtsausschnitte, Gesichtserkennungsporträts oder Einbettungsvektoren. TMDB-Porträts liegen als Dateien im Datenordner. Datenbank, lokale Bilder, TMDB-Cache und Sicherungen gehören in den geschützten Serverbereich.
- **Geheimnisse.** TMDB-Schlüssel, Admin-Passwörter und Sitzungstoken gehören nicht in Argumente, Logs, Issues oder Screenshots. Der Installer liest den Benutzernamen sichtbar und das Passwort verdeckt von `/dev/tty` und setzt keinen TMDB-Schlüssel.

## Dokumentation

| Ziel | Unterlage |
|---|---|
| Ein-Kommando-Installer (native Ubuntu/Debian, systemd) | [deploy/README.md](deploy/README.md) |
| Tests des Installers | [tests/installer/README.md](tests/installer/README.md) |
| TMDB-Besetzung und -Porträts (nur Anzeige) | [TMDB.md](docs/TMDB.md) |
| Gesichtserkennung installieren und betreiben | [Gesichter, Modelle, Last und Grenzen](docs/Gesichter.md) |
| Jellyfin-Plugin-Repository und Aktualisierung | [repository/README.md](repository/README.md) |
| Webplayer einrichten, Bedienung und geprüfte Clients | [Jellyfin Web](docs/Web.md) |
| Ablauf, Datenbank, Cache und Datenschutz | [Technische Architektur](docs/Architektur.md) |
| Zeitachse importieren, API und JSON-Vertrag | [API](docs/API.md) |
| Andere Schnittfassungen abgleichen | [Bildabgleich und Referenzwerkzeug](docs/Analyse.md) |
| Zentralen Szenenkatalog bereitstellen | [Katalog, Tokens und Betrieb](docs/Dienst.md) |
| Bestehendes Plugin und Herkunft einordnen | [Quellanalyse](docs/Bestand.md) |
| Laufzeit, Speicher und Vergleich | [Messwerte](docs/Benchmarks.md) und [Vergleich](docs/Vergleich.md) |
| Installation aus dem Archiv | [INSTALL.md](INSTALL.md) |

## Build und Tests

Benötigt werden .NET SDK 10.0.405 und für die optionalen Videotests Jellyfin-FFmpeg mit FFprobe. Die NuGet-Abhängigkeiten sind über Lockdateien fixiert. Im Stammverzeichnis:

```bash
dotnet restore SmartXRay.slnx -m:1 --configfile NuGet.Config --locked-mode
dotnet build SmartXRay.slnx -m:1 --no-restore -c Release
X_RAY_FFMPEG=/usr/lib/jellyfin-ffmpeg/ffmpeg dotnet test tests -c Release --no-build -m:1
dotnet tools/package/bin/Release/net10.0/Package.dll artifacts
```

**Lokal ausgeführt** unter Windows x64 mit SDK 10.0.405, Jellyfin Server 12.4.0, Jellyfin Web 12.4, FFmpeg 8.1.3 und Node 24:

- 66 .NET-Tests mit FFmpeg, darunter 36 bestehende und 30 neue TMDB-Tests; ohne FFmpeg werden 2 optionale FFmpeg-Tests übersprungen
- 22 DOM-Tests für Verwaltungsseite, Player, Hover, Berechtigungen, geschätzte Treffer und TMDB-Anzeige
- 9 Python-Tests, darunter Protokollgrenzen, Speicherbudget und echte Modellinferenz mit lokalen Testbildern
- Integrationstest mit Jellyfin 12.4: Wiedergabe-Auslösung, FFmpeg-Rückfall, Trickplay-Vorrang ohne FFmpeg, Serienfolge mit Serienbesetzung, Import-Vorrang und Rechteprüfung
- Die 30 TMDB-Tests verwenden einen Fake-HTTP-Handler und senden keine echten Anfragen an TMDB; die Anzeige-Marker werden zusätzlich in den DOM-Tests geprüft.

Die Installer-Tests sind separat und benötigen Node.js 20+ sowie Bash (Windows: Git Bash). Sie umfassen Syntaxprüfung, einen API-Helfer-Mock, eine Bash-Sandbox und einen Test des eingebetteten API-Helfers gegen eine echte lokale Jellyfin-12.4.0-Instanz. Ein nativer Ubuntu-/systemd-Lauf mit echtem `jellyfin-server`-Paket, echtem `face-worker/setup.sh` und echtem `runuser` steht aus; Details und Testbefehle stehen in [tests/installer/README.md](tests/installer/README.md).

Ein nativer Ubuntu-/systemd-Installer-Lauf, ein Hardwarebeschleunigungslauf der optionalen FFmpeg-Stichprobe und die Genauigkeit an realen kommerziellen Filmen und Serien wurden nicht geprüft. Die 30 TMDB-Tests nutzen einen Fake-HTTP-Handler; ein Live-Lauf mit echtem Schlüssel ist nicht Teil der automatisierten Tests. Die Messung mit 10.000 Fassungen prüft die Speicherung, keine vollständige Jellyfin-Installation dieser Größe.

Der isolierte Jellyfin-Integrationstest liegt unter `integration/jellyfin.mjs` und wird nach dem Release-Build so gestartet:

```bash
node integration/jellyfin.mjs /usr/lib/jellyfin/bin/jellyfin \
  "$X_RAY_FFMPEG" src/bin/Release/net10.0/Jellyfin.Plugin.SmartXRay.dll
```

Mit `SXR_FACE_FIXTURES` werden zusätzlich Trickplay-Vorrang, FFmpeg-Rückfall und Serienfolge geprüft; die lokalen Testbilder und Modelle sind nicht Teil des Repositorys. Weitere Testanleitungen stehen in [docs/Web.md](docs/Web.md#tests), [docs/Analyse.md](docs/Analyse.md#integrationstest), [docs/Gesichter.md](docs/Gesichter.md) und [docs/TMDB.md](docs/TMDB.md#tests-und-nicht-geprüfte-grenzen).

## Mitwirken

Fehlerberichte und Verbesserungen sind willkommen. Bitte keine Tokens, TMDB-Schlüssel, Admin-Passwörter, lokalen Pfade, Porträts oder Medieninhalte in Issues, Logs oder Berichten veröffentlichen.

## Lizenz und Herkunft

Code und eigene Grafiken stehen unter **GPL-3.0-only**, siehe [LICENSE](LICENSE). Smart X-Ray ist eine eigenständige Implementierung. Die [Quellanalyse](docs/Bestand.md) nennt die untersuchten Projekte und Commits. Der getrennte Benchmark kompiliert bei Bedarf Originalquellen aus einem zusätzlich ausgecheckten GPL-Projekt; dessen Binärdatei, fremde Modelle und Medien werden nicht mitgeliefert. Ein Bestand kommerzieller Filmzeitachsen wird nicht mitgeliefert.

Die optionale TMDB-Anzeige nutzt die TMDB-API. Smart X-Ray ist **nicht von TMDB unterstützt oder zertifiziert**. TMDB-Daten und -Bilder unterliegen den [TMDB-API-Bedingungen](https://www.themoviedb.org/api-terms-of-use); sie dürfen laut diesen Bedingungen nicht im Zusammenhang mit maschinellem Lernen oder KI genutzt werden und höchstens sechs Monate gespeichert werden. Attributionspflichten und die Regelung für kommerzielle Nutzung trägt der Betreiber; siehe [docs/TMDB.md](docs/TMDB.md).

Die optionalen Gesichtsmodelle werden vom Einrichtungsskript aus dem OpenCV Zoo geladen und unterliegen eigenen Lizenzen: YuNet unter MIT, SFace unter Apache-2.0. Sie sind nicht Bestandteil der Smart-X-Ray-Archive. Die fiktive Beispieldatei ist als CC0-1.0 gekennzeichnet. Die Rechte an Medien, Metadaten, Porträts und einzelnen Datensätzen sind gesondert zu prüfen.
