<img src="icon.png" alt="Smart X-Ray" width="120">

# Smart X-Ray 0.4.0.0

Zeigt, welche Schauspieler in der aktuellen Szene zu sehen sind – für Filme und Serienfolgen in Jellyfin. Die Zuordnung läuft lokal auf dem eigenen Server. Optional lassen sich fehlende Besetzungsangaben und Porträts aus TMDB ergänzen; die TMDB-Anzeige dient ausschließlich der Anzeige. Die lokale Gesichtserkennung nutzt standardmäßig Jellyfin-Porträts und den vorhandenen Altbestand als Referenz; eigene Referenzbilder und – nur nach ausdrücklicher schriftlicher TMDB-Freigabe – TMDB-Porträts sind getrennt zuschaltbar.

**Status:** Frühe Version. Szenen aus geprüften Importen werden direkt angezeigt. Die optionale lokale Gesichtserkennung wurde mit synthetischen Testmedien und zugelassenen Fixtures geprüft; eine belastbare Genauigkeitsmessung für kommerzielle Filme und Serien steht aus. Die optionale TMDB-Anzeige und die TMDB-Gesichtsreferenzen werden mit einem Fake-HTTP-Handler getestet; ein Live-Lauf mit echtem Schlüssel und realer schriftlicher TMDB-Freigabe steht aus.

**Besetzung kann fehlen oder falsch sein.** Ohne ausreichende Belege bleibt die Anzeige bei „Allgemeine Besetzung“. Geschätzte Treffer sind als solche gekennzeichnet und ersetzen keine geprüften Szenendaten. TMDB liefert nur Besetzung und Porträts, keine Szenenzeiten.

**Schnellstart:** [In Jellyfin installieren](#in-jellyfin-installieren) · [Ein-Kommando-Installer](deploy/README.md) · [TMDB-Anzeige und -Referenzen](docs/TMDB.md) · [Gesichtserkennung](docs/Gesichter.md) · [Änderungsbericht 0.4.0.0](docs/Änderungsbericht-0.4.0.0.md) · [Webplayer](docs/Web.md) · [Dokumentation](#dokumentation)

## In Jellyfin installieren

Smart X-Ray benötigt **Jellyfin Server 12.4.0** mit .NET 10. Für Jellyfin 10.11 ist dieses Paket nicht geeignet. Die optionale Gesichtserkennung richtet sich nach [docs/Gesichter.md](docs/Gesichter.md); die optionale TMDB-Anzeige und die davon getrennte TMDB-Gesichtsreferenzquelle nach [docs/TMDB.md](docs/TMDB.md).

### Ein-Kommando-Installer (native Ubuntu/Debian, systemd)

Für native Jellyfin-Installationen mit systemd steht [`deploy/install.sh`](deploy/install.sh) bereit. Das Skript ergänzt das Plugin-Repository, installiert oder aktualisiert Smart X-Ray 0.4.0.0 über die Jellyfin-API, sichert alte Plugin-Ordner, richtet den optionalen Gesichts-Worker unter `/opt/smart-xray/face` ein, setzt `SMARTXRAY_FACE_HOME` per systemd-Drop-in, startet Jellyfin neu und prüft Status, Version, `faceReady` sowie einen Worker-Smoke-Test.

Der Installer **aktiviert die Gesichtserkennung nicht**, ändert keine Plugin-Einstellungen, setzt **keinen TMDB-Schlüssel** und setzt **nicht** `SMARTXRAY_TMDB_FACE_REFERENCES`. Er richtet nur den optionalen Gesichts-Worker ein und aktiviert keine Referenzquelle. Docker/Container werden abgelehnt. Der Admin-Benutzername wird sichtbar und das Passwort verdeckt (ohne Echo) über `/dev/tty` abgefragt; es gibt keine Passwort- oder Schlüsselargumente. `--dry-run`, alle Optionen, Rückbau und Testgrenzen stehen in [deploy/README.md](deploy/README.md).

Nach Veröffentlichung des Release-Tags `v0.4.0.0`:

```bash
curl -fsSL https://raw.githubusercontent.com/Sorogoro/SmartXRay/v0.4.0.0/deploy/install.sh | sudo bash
```

Die URL setzt den Tag `v0.4.0.0` voraus. Für einen vorher geprüften Lauf das Skript zuerst herunterladen, ansehen und mit `--dry-run` starten; die Befehle stehen in [deploy/README.md](deploy/README.md#ein-befehl). Der Installer ist für 0.4.0.0 unverändert: Er arbeitet manifestbasiert und enthält keine 0.4-spezifischen Schritte.

### Über das Plugin-Repository (manuell)

1. **Plugin-Repository in Jellyfin hinzufügen.** Im Dashboard unter **Plugins → Repositories** diese URL eintragen und speichern:

   ```text
   https://raw.githubusercontent.com/Sorogoro/SmartXRay/main/repository/manifest.json
   ```

   Falls der Katalog die neue Quelle nicht sofort zeigt, Jellyfin einmal neu starten. Nach Veröffentlichung des Release-Tags `v0.4.0.0` erscheint im Plugin-Katalog unter **Verfügbar** **Smart X-Ray 0.4.0.0** als aktuelle Version; 0.3.0.0 und 0.2.0.0 bleiben als ältere Versionen in der Historie. Manifest und Paket `SmartXRay-0.4.0.0.zip` werden mit dem Release gebaut und veröffentlicht; bis dahin ist im Repository noch 0.3.0.0 die aktuelle Version. Installieren und Jellyfin anschließend neu starten.

2. **Bibliotheken freigeben und Funktionen einschalten.** Im Dashboard unter **Plugins → Smart X-Ray** die gewünschten Bibliotheken auswählen und speichern. Die lokale Bildanalyse für andere Schnittfassungen, die lokale Gesichtserkennung und die TMDB-Anzeige sind getrennt schaltbar und anfangs aus. Die TMDB-Anzeige benötigt zusätzlich einen serverseitigen Schlüssel; sie bleibt reine Anzeige. Die Gesichtserkennung nutzt zusätzlich Referenzquellen: standardmäßig Jellyfin-Porträts und Altbestand (Herkunft **nicht verifiziert**, abschaltbar); eigene Referenzbilder werden nur mit ausdrücklicher Rechtebestätigung angenommen; TMDB-Referenzen nur nach schriftlicher TMDB-Freigabe, gesetztem `FaceTmdbReferences` und `SMARTXRAY_TMDB_FACE_REFERENCES=1`.

3. **Szenen bereitstellen oder Gesichtserkennung einrichten.** Für bereits geprüfte Szenen eine `smart-xray/1`-Datei importieren, eine passende Begleitdatei neben die Mediendatei legen oder den optionalen Szenenkatalog anbinden. Für Titel ohne Szenendaten kann stattdessen die [lokale Gesichtserkennung](docs/Gesichter.md) eingerichtet werden. Sie benötigt einmalig Python-Umgebung und Modelle auf dem Server; die Modelle sind nicht Teil des Plugin-Pakets. Fehlende Referenzen zeigt die Verwaltung mit Gründen an; Referenzen werden unter **Gesichtsreferenzen** hochgeladen, gelöscht oder – nur bei bestätigter TMDB-Freigabe – aus TMDB geladen. Ob ein Referenzbild für den Worker geeignet ist (z. B. genau ein Gesicht), wird erst beim Abgleich geprüft und im Dashboard nicht angezeigt. Die optionale TMDB-Anzeige ergänzt nur Besetzung und Porträts und ist kein Ersatz für Szenendaten; vor der Aktivierung die [TMDB-API-Bedingungen](https://www.themoviedb.org/api-terms-of-use) prüfen.

4. **X-Ray im Webplayer öffnen.** Die Schaltfläche **X-Ray** erscheint im HTML5-Player, wenn `src/Web/player.js` in Jellyfin Web eingebunden ist – entweder über die Datei `smart-xray.js` oder über den JavaScript Injector. Beide Wege stehen in [docs/Web.md](docs/Web.md). Das Plugin verändert Jellyfin Web nicht von selbst und aktualisiert einen Injector-Eintrag nicht automatisch.

Die manuelle Installation aus dem ZIP-Archiv, ein Funktionstest und die TMDB-Schlüsseloptionen sind in [INSTALL.md](INSTALL.md) beschrieben. Ein Beispiel für eine Zeitachse liegt unter [examples/Film.smartxray.json](examples/Film.smartxray.json).

**Upgrade von 0.3.0.0.** Die Datenbankmigration ist additiv (`face_references`, `user_version=4`); Szenen, Stimmenkorrekturen, Gesichtsfenster, TMDB-Anzeige-Cache und Metadaten bleiben erhalten. Vor dem Upgrade den Datenordner und die Plugin-Konfiguration sichern. Ein Rückbau auf 0.3.0.0 nach der Migration ist nicht als unterstützter Weg geprüft. Die Worker-Einrichtung bleibt unverändert; `face-worker/setup.sh` bzw. `setup.ps1` und die Modelle müssen nicht neu eingerichtet werden. Weitere Schritte stehen in [INSTALL.md](INSTALL.md).

## Was Smart X-Ray kann

- **Bestätigte Auftritte anzeigen.** Geprüfte Szenen aus Importen, Begleitdateien oder dem eigenen Szenenkatalog werden mit Besetzung, Rollen und belegten Stimmen dargestellt.
- **Lokale Gesichtserkennung ohne Szenendaten.** Für Filme und Serienfolgen ohne Zeitachse vergleicht der Server die vorhandene Jellyfin-Besetzung mit lokalen Referenzbildern. Jellyfin-Personenbilder werden bei Bedarf mit `ConvertImageToLocal` lokalisiert; der vorhandene Altbestand wird beim ersten Bedarf als Kopie übernommen. Pro Schauspieler können mehrere Referenzen genutzt werden. Bevorzugt werden vorhandene Trickplay-Bilder; FFmpeg wird nur bei ausdrücklich aktivierter Option und fehlenden oder unzureichenden Vorschauen verwendet.
- **Referenzen mit Herkunft und Rechten.** Die Verwaltung zeigt je Titel und Schauspieler Quellen, Rechte, Ablauf und fehlende Referenzen. Standardmäßig sind Jellyfin-Porträts und Altbestand aktiv; ihre Herkunft ist **nicht verifiziert** und die Quelle ist abschaltbar. Eigene Referenzbilder werden nur mit ausdrücklicher Rechtebestätigung angenommen. TMDB-Porträts sind als Referenz standardmäßig **aus** und nur nach schriftlicher TMDB-Freigabe, gesetzter Umgebungsvariable `SMARTXRAY_TMDB_FACE_REFERENCES=1` und vorhandenem Schlüssel nutzbar.
- **Referenzen verwalten.** Unter **Gesichtsreferenzen** werden Quellen, Rechte, Ablauf und fehlende Gründe je Schauspieler angezeigt. Operator-Uploads (JPEG/PNG/WebP, max. 8 MiB, Rechtebestätigung), Löschen von Operator-/TMDB-Referenzen, **Alle TMDB-Referenzen löschen** (auch ohne Freigabe nutzbar), **TMDB-Referenzen laden** (nur bei Freigabe) und **Gesichtsergebnisse verwerfen** stehen bereit. Pro Identität werden höchstens 8 Referenzen gespeichert; pro Analyse werden bis zu 64 Referenzbilder von bis zu 64 Schauspielern genutzt.
- **Nur bei Bedarf.** Die Gesichtserkennung prüft ausschließlich ein angefordertes 60-Sekunden-Fenster, ausgelöst durch **Minute prüfen** oder Wiedergabeereignisse. Ein Bibliotheksscan, ein Titellookup oder das Öffnen des X-Ray-Panels löst sie nicht aus. Titel mit vorhandenen Szenen werden nicht analysiert.
- **X-Ray per Hover.** Im Webplayer öffnet sich das Panel automatisch, sobald die Maus über Video, Bedienleiste oder Titelzeile bewegt wird. Ein Klick auf **X-Ray** heftet es an; Touch und Tastatur verwenden den Klick. Die Details stehen in [docs/Web.md](docs/Web.md#bedienung-und-grenzen).
- **TMDB-Anzeige (optional).** Fehlende Personen und Porträts können aus Film- oder Episoden-Credits ergänzt werden. Lokale Jellyfin- und Zeitachsen-Credits haben Vorrang. TMDB liefert keine Szenen und keine Sprachbelegung; die TMDB-API-Bedingungen untersagen die Nutzung im Zusammenhang mit ML/KI. Die TMDB-Gesichtsreferenzquelle ist deshalb ein getrennter, standardmäßig ausgeschalteter Weg. Einzelheiten in [docs/TMDB.md](docs/TMDB.md).
- **Andere Schnittfassungen.** Belegte Auftritte lassen sich über Bildanker auf andere Fassungen übertragen; nur ausreichend bestätigte Abschnitte werden übernommen.
- **Stimmen nach Tonspur.** Originalstimmen und belegte Synchronstimmen werden passend zur erkannten Audiospur angezeigt. Manuelle Korrekturen bleiben lokal.
- **Standalone-Katalog.** Der optionale zentrale Szenendienst ist getrennt vom Plugin betreibbar und nutzt eigene Tokens. Er ist standardmäßig nicht angebunden.

<img width="1200" height="836" alt="Screenshot 2026-12-28 022104" src="https://github.com/user-attachments/assets/5274822a-9b31-4549-b5c3-75f7a45a61ff" />
<img width="1201" height="1111" alt="Screenshot 2026-12-28 022121" src="https://github.com/user-attachments/assets/657a6b2f-4ad6-46a3-bc8a-4e4ba2f3e6f2" />

Die Aufnahmen stammen aus 0.3.0.0; die neuen Bereiche **Gesichtsreferenzen** und **Quellen und Lizenzen** sind darauf noch nicht abgebildet.

## So arbeitet es

1. **Lokale Daten zuerst.** Ein bestätigter Import hat Vorrang. Danach prüft der Hintergrunddienst Begleitdateien und den optionalen Szenenkatalog. Ohne belastbare Zuordnung bleibt die allgemeine Besetzung sichtbar.
2. **Szenen statt Raten.** Die lokale Gesichtserkennung ordnet nur Personen zu, die in der Jellyfin-Besetzung stehen und für die eine nutzbare Referenz existiert. Es werden keine unbekannten Personen benannt, keine Rollen aus mehrdeutigen Porträts abgeleitet und keine Synchronstimmen aus Gesichtern erraten. TMDB-Zusatzpersonen erscheinen nur mit einem Gesichtstreffer und nicht automatisch als anwesend; sie gelangen nur bei vollständig freigegebener TMDB-Referenzquelle in den Gesichtspfad.
3. **Trickplay zuerst.** Vorhandene Jellyfin-Trickplay-Kacheln liefern die Bildproben, ohne neue Trickplay-Erzeugung anzufordern. Jellyfin-FFmpeg wird nur als optionaler Rückfall für einzelne Bilder verwendet, wenn die Voraussetzungen dafür aktiviert sind.
4. **Evidenz statt Einzeltreffer.** Pro Schauspieler zählt das Maximum seiner Referenzwerte; die Top-1-Marge von 0,10 wird zwischen Schauspielern berechnet, nicht zwischen Bildern desselben Schauspielers. Ein Gesichtstreffer zählt nur, wenn er die Schwelle erreicht, sich ausreichend vom zweitbesten Schauspieler unterscheidet und durch eine nahe benachbarte Beobachtung (0,5–12 s) bestätigt wird. Kurze oder weit auseinanderliegende Stichproben werden nicht überbrückt.
5. **Lokale Verarbeitung.** Der Python-Worker läuft getrennt vom Jellyfin-Prozess, mit reduzierter Umgebung, ohne Netzwerkzugriff und begrenztem Speicher. Gesichtsmerkmale existieren nur im Arbeitsspeicher; in der Datenbank stehen lediglich Zeitintervalle, Besetzungsschlüssel, Kosinuswert, Bildquelle sowie die Metadaten der Referenzen. Referenzbilder liegen als Dateien im geschützten Datenordner.
6. **TMDB getrennt von Szenen und Gesicht.** Die TMDB-Anzeige wird nur bei aktivierter Funktion und vorhandenem Schlüssel tätig. Sie fragt die festen TMDB-Hosts für geöffnete oder gespielte Titel ab, hält die Antworten im eigenen Cache und ergänzt nur fehlende Personen in der Anzeige. Sie verändert weder `Media.Cast` noch Zeitachsen; TMDB-Anzeigedaten werden nicht zur Gesichtsreferenz. TMDB-Credits werden nach 30 Tagen aktualisiert; nach 180 Tagen werden sie nicht mehr verwendet und bei der nächsten Bereinigung entfernt.
7. **TMDB-Referenzen nur mit Freigabe.** Zusätzlich zur Anzeige gibt es einen getrennten, standardmäßig ausgeschalteten Weg für TMDB-Personenbilder als Gesichtsreferenzen. Er benötigt Einstellung, Serverumgebungsvariable `SMARTXRAY_TMDB_FACE_REFERENCES=1` und Schlüssel; ohne beides bleibt er wirkungslos. Der Abruf läuft nur auf ausdrückliche Admin-Anfrage, maximal 6 Bilder pro Person, 150 Tage gültig, in einem eigenen Speicher. Der Anzeige-Cache wird niemals als Referenz gelesen; TMDB-Referenzen erscheinen niemals als Anzeige-Porträts. Auch TMDB-Zusatzpersonen aus den Anzeige-Credits gelangen nur bei vollständig offenem Gate in den Gesichtspfad; ohne Freigabe bleiben sie reine Anzeige.

## Grenzen

- Die Gesichtserkennung ist eine Wiedererkennung der bereits geführten Besetzung, keine automatische Identifikation unbekannter Personen. Ohne nutzbare Referenz erscheint eine Person nicht als Gesichtstreffer; eine Referenz allein belegt keine Anwesenheit.
- Ähnlichkeitswerte sind Kosinuswerte und keine kalibrierten Trefferwahrscheinlichkeiten. Maske, Blickrichtung, Licht, kleine Gesichter, fehlende oder ungeeignete Referenzen und weite Trickplay-Abstände können Treffer verhindern. Ob eine Referenz für den Worker geeignet ist (z. B. genau ein Gesicht), zeigt das Dashboard nicht an; ein Gruppenporträt kann gespeichert sein und wird beim Abgleich übersprungen.
- **Referenzen werden nur einmalig übernommen.** Jellyfin-Personenbilder und Altbestand werden beim ersten Bedarf als verwaltete Kopien unter `<DataPath>/smart-xray/references/` abgelegt. Spätere Änderungen am Jellyfin-Bild oder Altbestand werden in 0.4.0.0 nicht automatisch erkannt; eine Aktualisierung erfordert das Entfernen der verwalteten Zeile/Datei bei gestopptem Dienst. Die Kopien zählen zum 8er-Limit und sind nicht über das Dashboard löschbar.
- Die Analyse ist absichtlich konservativ: Sie prüft nur angeforderte Fenster, nicht die ganze Bibliothek. Fehlende Szenen führen zur allgemeinen Besetzung statt zu einer Vermutung.
- **Referenzen sind nicht automatisch rechtegeklärt.** Jellyfin-Personenbilder und der Altbestand unter `smart-xray/portraits/` können aus fremden Quellen stammen, etwa von TMDB. Die Herkunft wird als „nicht verifiziert“ angezeigt; der Betreiber prüft die Rechte und kann die Quelle abschalten. Der Standard „an“ erhält das bisherige Verhalten und ist keine Empfehlung. Für TMDB-Referenzen ist eine ausdrückliche schriftliche TMDB-Freigabe erforderlich; die Umgebungsvariable ist eine Selbstauskunft und kein Nachweis. Die Software prüft keine Rechte und keine Freigabe.
- **Biometrie.** Die Verarbeitung von Gesichtsbildern und -merkmalen zum Abgleich kann besondere Kategorien personenbezogener Daten betreffen (Art. 9 DSGVO). Lokale Verarbeitung und fehlende Einbettungs-Persistenz mindern das Risiko, beseitigen die Einordnung aber nicht. Die rechtliche Bewertung ist ein offener Punkt und obliegt dem Betreiber; diese Doku ist keine Rechtsberatung.
- **TMDB.** Die TMDB-API-Bedingungen untersagen die Nutzung von TMDB-Daten und -Bildern im Zusammenhang mit maschinellem Lernen oder KI, einschließlich Training. Deshalb bleibt die TMDB-Gesichtsreferenzquelle standardmäßig aus und ist zusätzlich an die Umgebungsfreigabe gebunden; ohne vollständige Freigabe bleiben TMDB-Zusatzpersonen reine Anzeige. Attributionspflichten (Logo und Pflichttext), die Cache-Grenze von sechs Monaten, die Löschung nach Beendigung und die Regelung für kommerzielle Nutzung trägt der Betreiber. TMDB-Inhalte können über Jellyfin-Personenbilder oder den Altbestand auch ohne aktive TMDB-Referenzquelle in den lokalen Abgleich gelangen; auch das ist ein Restrisiko.
- Für fremde Schnittfassungen ist weiterhin ein Bildabgleich mit ausreichenden Ankern nötig. Die Gesichtserkennung synchronisiert keine Fassungen.
- Die TMDB-Anzeige liefert **keine Szenenzeiten**; sie kann fehlende Namen oder Rollen nur ergänzen, wenn die TMDB-Daten vorhanden und gültig sind. Sie garantiert keine vollständige oder richtige Besetzung. Ein bestehender lokaler Eintrag wird nicht um ein TMDB-Bild ergänzt. Bei aktiven Szeneneinträgen werden keine TMDB-Zusatzpersonen in die Szenenliste gemischt.
- Das Plugin installiert keinen Client-Code auf nativen Drittanbieter-Apps. Für Jellyfin Android, Swiftfin, Streamyfin und weitere Clients ist eine eigene Integration nötig; die geprüften Grenzen stehen in [docs/Web.md](docs/Web.md).

## Last und Datenschutz

- **Kein Vollscan.** Bildanalyse, Gesichtserkennung und TMDB-Anfragen starten nur bei Bedarf; es gibt keinen automatischen Lauf über die gesamte Bibliothek. Die TMDB-Anzeige nutzt die vorhandenen normalen Jobs und hat keine eigene Warteschlange. TMDB-Gesichtsreferenzen werden nur durch eine ausdrückliche Admin-Anfrage geladen.
- **Wiedergabe hat Vorrang.** Während aktiver Wiedergaben verschiebt der Dienst neue Bildaufträge; der Gesichts-Worker erhält dann einen Thread und der FFmpeg-Rückfall höchstens 30 % aktive Zeit. Einzelne Einstellungen begrenzen Threads, Arbeitsspeicher, aktive FFmpeg-Zeit, GPU-Zugriff und Stream-Drosselung.
- **Lokal.** Der Gesichts-Worker startet nur aus dem Hintergrunddienst, erhält lokale Dateipfade und kommuniziert über eine lokale Pipe. Gesichtserkennung und Bildabgleich senden nichts an den Szenenkatalog oder an Dritte; der Worker hat keinen Netzwerkzugriff. Jellyfin kann ein Personenbild über `ConvertImageToLocal` aus dem Netz holen, wenn es noch nicht lokal vorliegt. Externe Abrufe erfolgen nur über den ausdrücklich aktivierten Szenenkatalog, die ausdrücklich aktivierte TMDB-Anzeige und die ausdrücklich freigegebene TMDB-Referenzquelle.
- **Referenzbilder.** Operator-Uploads, TMDB-Referenzen und die Kopien von Jellyfin-/Altbestandsbildern liegen unter `<DataPath>/smart-xray/references/`; die Metadaten in der Tabelle `face_references`. Die Originale in Jellyfin und unter `smart-xray/portraits/` bleiben unberührt. Referenzbilder sind personenbezogene Daten und gehören in den geschützten Serverbereich und in ein kontrolliertes Backup. **Gesichtsergebnisse verwerfen** verwirft alle Gesichtsfenster (auch vorgemerkte und laufende), aber keine Referenzen.
- **TMDB-Egress und Cache (Anzeige).** Bei aktiver TMDB-Anzeige gehen nur die TMDB-Kennung des Titels und der serverseitige Schlüssel an die festen Hosts `api.themoviedb.org` und `image.tmdb.org`; keine Jellyfin-Benutzer-ID, Wiedergabezeit, Mediendatei, kein Porträt und keine Gesichtserkennungsdaten. Der Server lädt Porträts nur bei Bedarf und liefert sie über die geschützte Charakterbild-Route aus; TMDB-Bild-URLs werden nicht an den Client gegeben. TMDB-Credits und -Status liegen in der Tabelle `tmdb_cache` der SQLite-Datei, Porträts unter `<DataPath>/smart-xray/tmdb/portraits/`. Nach 180 Tagen werden TMDB-Daten nicht mehr verwendet und bei der nächsten Bereinigung entfernt. [docs/TMDB.md](docs/TMDB.md)
- **TMDB-Egress (Gesichtsreferenzen).** Nur wenn `FaceTmdbReferences` aktiv, `SMARTXRAY_TMDB_FACE_REFERENCES=1` gesetzt und ein Schlüssel vorhanden ist, und nur nach **TMDB-Referenzen laden**: Der Server sendet die TMDB-Personen-ID (und den Schlüssel im Header oder in der Anfrage-URL) an `api.themoviedb.org` und lädt bis zu 6 Personenbilder je Person von `image.tmdb.org` (Größe `h632`). Benutzer-ID, Wiedergabezeit, Jellyfin-Sitzung, Mediendateien, Gesichtsbilder aus Videos, Gesichtsausschnitte oder Einbettungsvektoren werden nicht an TMDB gesendet. Ablage: `<DataPath>/smart-xray/references/` und `face_references`, Gültigkeit 150 Tage; getrennt vom Anzeige-Cache. Der Schlüssel und die Fehlerdetails werden nicht geloggt. Die Anzeige- und die Referenzdaten teilen nur die 24-Stunden-Sperre nach 401/403.
- **Vertrauliche Daten.** Die SQLite-Datei enthält Besetzung, Szenen, TMDB-Anzeigedaten, Referenz-Metadaten (Herkunft, Rechte, Ablauf, Prüfsumme, Notiz) und lokale Gesichtsergebnisse, aber keine Videos, Gesichtsausschnitte, Referenzbild-Bytes oder Einbettungsvektoren. Referenzbilder und TMDB-Porträts liegen als Dateien im Datenordner. Datenbank, lokale Bilder, Referenzbilder, TMDB-Cache und Sicherungen gehören in den geschützten Serverbereich.
- **Geheimnisse.** TMDB-Schlüssel, Admin-Passwörter und Sitzungstoken gehören nicht in Argumente, Logs, Issues oder Screenshots. Der Installer liest den Benutzernamen sichtbar und das Passwort verdeckt von `/dev/tty`, setzt keinen TMDB-Schlüssel und setzt **nicht** `SMARTXRAY_TMDB_FACE_REFERENCES`. Der Schlüssel steht nur in der Dienstumgebung oder der Jellyfin-TMDB-Konfiguration, nie in Einstellungen, API-Antworten oder Logs. Beim Prüfen der Dienstumgebung keine vollständige Umgebungsliste mit Schlüsselwerten ausgeben; siehe [INSTALL.md](INSTALL.md#keine-schlüsselausgabe).

## Dokumentation

| Ziel | Unterlage |
|---|---|
| Ursachen, Maßnahmen, Original-Referenz, Rechtsrahmen und Grenzen von 0.4.0.0 | [Änderungsbericht 0.4.0.0](docs/Änderungsbericht-0.4.0.0.md) |
| Ein-Kommando-Installer (native Ubuntu/Debian, systemd) | [deploy/README.md](deploy/README.md) |
| Tests des Installers | [tests/installer/README.md](tests/installer/README.md) |
| TMDB-Besetzung, -Porträts und optionale TMDB-Gesichtsreferenzen | [TMDB.md](docs/TMDB.md) |
| Gesichtserkennung, Referenzquellen, Rechte, Verwaltung und Grenzen | [Gesichter, Modelle, Last und Grenzen](docs/Gesichter.md) |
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

- **106 .NET-Tests:** Mit gesetztem `X_RAY_FFMPEG` sowie `SXR_FACE_PROOF_HOME`/`SXR_FACE_PROOF_SCRIPT` **106/106 bestanden** (0 übersprungen, 0 Fehler). Ohne diese Umgebungsvariablen 103 bestanden und 3 umgebungsabhängig übersprungen (die beiden optionalen FFmpeg-Tests in Analysis und FaceFrames sowie RealFaceProof). Neu sind 40 Tests: 8 FaceEngine, 17 Referenzen, 10 TMDB-Referenzen, 3 View-Extras, 1 Purge und 1 Realmodell-Proof.
- **33 DOM-Tests** (11 neue, 22 bestehende): **33/33 bestanden**. Sie decken Verwaltungsseite, Player, Hover, Berechtigungen, geschätzte Treffer, Gesichtsreferenzen, TMDB-Anzeige und den Bereich **Quellen und Lizenzen** ab.
- **16 Python-Tests mit Fixtures** (`SXR_FACE_FIXTURES`): **16/16 bestanden** – 12 Offline-/Protokolltests und 4 Modellinferenztests mit lokalen Testbildern. Ohne Fixtures: 12 bestanden, 4 übersprungen.
- **Integrationstest mit Jellyfin 12.4 einschließlich Web-Browser-E2E:** vollständig grün. Er umfasst einen FFmpeg-Treffer (Kosinus 0,774), einen Trickplay-Treffer (0,784), eine Serienfolge mit Serienbesetzung, Import-Vorrang, Rechteprüfung, die Referenz-Admin-API (Rechte, Upload, Löschen, Gates, Reset) und das Hover-Panel im Browser.
- Die TMDB- und Referenztests verwenden einen Fake-HTTP-Handler und senden keine echten Anfragen an TMDB; die Anzeige-Marker und die Referenz-Gates werden zusätzlich in den DOM-Tests geprüft.

Die Installer-Tests sind separat und benötigen Node.js 20+ sowie Bash (Windows: Git Bash). Stand des abschließenden Laufs ohne echten Jellyfin: **8/8 Checks**, API-Helfer-Mock mit **160** Prüfungen, Bash-Sandbox mit **473** Prüfungen und **5× `bash -n`**. Der reale Installer-Test gegen das Repository folgt nach der Veröffentlichung; ein nativer Ubuntu-/systemd-Lauf mit echtem `jellyfin-server`-Paket, echtem `face-worker/setup.sh` und echtem `runuser` steht aus. Details und Testbefehle stehen in [tests/installer/README.md](tests/installer/README.md).

Ein nativer Ubuntu-/systemd-Installer-Lauf, ein Hardwarebeschleunigungslauf der optionalen FFmpeg-Stichprobe und die Genauigkeit an realen kommerziellen Filmen und Serien wurden nicht geprüft. Die TMDB-Tests nutzen einen Fake-HTTP-Handler; ein Live-Lauf mit echtem Schlüssel, realer schriftlicher TMDB-Freigabe und realen Titeln ist nicht Teil der automatisierten Tests. Die Software prüft keine Rechte an Referenzbildern und keine TMDB-Freigabe. Die Messung mit 10.000 Fassungen prüft die Speicherung, keine vollständige Jellyfin-Installation dieser Größe. Für die neuen Referenz- und Workerpfade (mehrere Referenzen, Jellyfin-Lokalisierung, TMDB-Referenzabruf) liegen keine Laufzeit- oder Genauigkeitsmessungen vor; siehe [docs/Benchmarks.md](docs/Benchmarks.md).

Der isolierte Jellyfin-Integrationstest liegt unter `integration/jellyfin.mjs` und wird nach dem Release-Build so gestartet:

```bash
node integration/jellyfin.mjs /usr/lib/jellyfin/bin/jellyfin \
  "$X_RAY_FFMPEG" src/bin/Release/net10.0/Jellyfin.Plugin.SmartXRay.dll
```

Mit `SXR_FACE_FIXTURES` werden zusätzlich Trickplay-Vorrang, FFmpeg-Rückfall und Serienfolge geprüft; die lokalen Testbilder und Modelle sind nicht Teil des Repositorys. Weitere Testanleitungen stehen in [docs/Web.md](docs/Web.md#tests), [docs/Analyse.md](docs/Analyse.md#integrationstest), [docs/Gesichter.md](docs/Gesichter.md) und [docs/TMDB.md](docs/TMDB.md#tests-und-nicht-geprüfte-grenzen).

## Mitwirken

Fehlerberichte und Verbesserungen sind willkommen. Bitte keine Tokens, TMDB-Schlüssel, Admin-Passwörter, lokalen Pfade, Porträts, Referenzbilder oder Medieninhalte in Issues, Logs oder Berichten veröffentlichen.

## Lizenz und Herkunft

Code und eigene Grafiken stehen unter **GPL-3.0-only**, siehe [LICENSE](LICENSE). Smart X-Ray ist eine eigenständige Implementierung. Die [Quellanalyse](docs/Bestand.md) und der [Änderungsbericht 0.4.0.0](docs/Änderungsbericht-0.4.0.0.md) nennen die untersuchten Projekte und Commits, insbesondere [jobinlawrance/jellyfin-xray, Commit 10faf6c](https://github.com/jobinlawrance/jellyfin-xray/tree/10faf6c87192189620ccaa2fff72ac4cd1fecdea) als technische Inspirationsquelle für die Referenzbeschaffung. Eine wörtliche Codeübernahme wurde in der Stichprobe nicht festgestellt; die Konzepte sind in eigenem Code umgesetzt. Der getrennte Benchmark kompiliert bei Bedarf Originalquellen aus einem zusätzlich ausgecheckten GPL-Projekt; dessen Binärdatei, fremde Modelle und Medien werden nicht mitgeliefert. Ein Bestand kommerzieller Filmzeitachsen wird nicht mitgeliefert.

Die optionale TMDB-Anzeige und die optionalen TMDB-Gesichtsreferenzen nutzen die TMDB-API. Smart X-Ray ist **nicht von TMDB unterstützt oder zertifiziert**. Im Dashboard unter **Quellen und Lizenzen** stehen das TMDB-Logo und der Pflichttext; bei TMDB-Inhalten im Player erscheint zusätzlich der Hinweis. TMDB-Daten und -Bilder unterliegen den [TMDB-API-Bedingungen](https://www.themoviedb.org/api-terms-of-use); sie dürfen laut diesen Bedingungen nicht im Zusammenhang mit maschinellem Lernen oder KI genutzt werden und höchstens sechs Monate gespeichert werden. Attributionspflichten, die Regelung für kommerzielle Nutzung und die Prüfung der Rechte an einzelnen Bildern trägt der Betreiber; siehe [docs/TMDB.md](docs/TMDB.md). TMDB-Zusatzpersonen gelangen nur bei vollständig freigegebener TMDB-Referenzquelle in den Gesichtspfad; die schriftliche TMDB-Freigabe sollte diesen Umfang einschließen.

Die optionalen Gesichtsmodelle werden vom Einrichtungsskript aus dem OpenCV Zoo geladen und unterliegen eigenen Lizenzen: YuNet unter MIT, SFace unter Apache-2.0. Sie sind nicht Bestandteil der Smart-X-Ray-Archive. Die fiktive Beispieldatei ist als CC0-1.0 gekennzeichnet. Die Rechte an Medien, Metadaten, Porträts, Referenzbildern und einzelnen Datensätzen sind gesondert zu prüfen. Der Betreiber ist für Rechtsgrundlage, Transparenz und Rechte der abgebildeten Personen verantwortlich; die Doku ist keine Rechtsberatung.
