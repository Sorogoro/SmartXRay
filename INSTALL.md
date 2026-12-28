[English](INSTALL.en.md) · **Deutsch** · [Zur Startseite](README.de.md)

# Smart X-Ray 0.4.1.0 auf Ubuntu installieren

**Status: Release-Kandidat 0.4.1.0, noch nicht veröffentlicht.** Tag, Manifest, ZIP und Prüfsummen wurden lokal gebaut; die Dokumentation beschreibt den vorgesehenen Release-Stand. Ein Tag `v0.4.1.0` und ein Push sind zum Redaktionsschluss nicht erfolgt.

**Zielversion ist Jellyfin Server 12.4.0 mit Jellyfin Web 12.4 und .NET 10.** Für Jellyfin 10.11 ist das Paket ungeeignet. Das Plugin nutzt die vom Server mitgelieferten Bibliotheken für SQLite. Für die Installation ist kein SDK nötig. Die lokale Bildanalyse für den Szenenabgleich benötigt Jellyfins FFmpeg und ist standardmäßig aus. Die optionale lokale Gesichtserkennung benötigt einen getrennt eingerichteten Python-Worker mit OpenCV und zwei Modelldateien; sie ist ebenfalls standardmäßig aus. Die vollständige Einrichtung steht in [Gesichter.md](docs/Gesichter.md). Die optionale TMDB-Anzeige ist standardmäßig aus, benötigt einen serverseitigen Schlüssel und liefert nur Besetzung und Porträts; siehe [TMDB.md](docs/TMDB.md). TMDB-Gesichtsreferenzen sind eine davon getrennte, ebenfalls standardmäßig ausgeschaltete Quelle; sie sind nur bei ausdrücklicher schriftlicher Sondervereinbarung außerhalb der Standard-API-Bedingungen zulässig. Die Software prüft diese Vereinbarung nicht; die Serverumgebungsvariable `SMARTXRAY_TMDB_FACE_REFERENCES=1` ist nur eine Selbstauskunft.

Die Schritte gelten für die [native Paketinstallation](https://jellyfin.org/docs/general/server/plugins/#manual) mit dem Benutzer `jellyfin` und dem Standardverzeichnis `/var/lib/jellyfin/plugins`. Bei einem abweichenden Datenverzeichnis den tatsächlich konfigurierten Pfad verwenden. Für die Installation einen Zeitpunkt ohne laufende Wiedergaben wählen.

**Update von 0.4.0.0 oder 0.3.0.0.** Die Datenbankmigration ist additiv: `face_reference_fetches` sowie die Spalten `face_windows.ref_sources` und `face_windows.diag` kommen hinzu, `PRAGMA user_version` wird auf 5 gesetzt; Szenen, Stimmenkorrekturen, Gesichtsfenster, TMDB-Anzeige-Cache und Metadaten bleiben erhalten. Vor dem Upgrade den Datenordner (insbesondere `<DataPath>/smart-xray/`) und die Plugin-Konfiguration sichern. Die Worker-Einrichtung (venv, Modelle, `SMARTXRAY_FACE_HOME`) bleibt unverändert und muss nicht wiederholt werden. Beim ersten Start nach dem Upgrade werden abgeschlossene Fenster mit Treffern entfernt, die auf einer jetzt deaktivierten Quelle beruhen; Altzeilen ohne Herkunftsangabe werden dann konservativ entfernt. Ein Rückbau auf 0.4.0.0 oder 0.3.0.0 nach der Migration ist nicht als unterstützter Weg geprüft.

## Ein-Kommando-Installer (native Ubuntu/Debian, systemd)

Für einen nativen Jellyfin-Server mit systemd kann [`deploy/install.sh`](deploy/install.sh) die Installation übernehmen. Der Installer ergänzt das Plugin-Repository, installiert oder aktualisiert Smart X-Ray über die Jellyfin-API, sichert alte Plugin-Ordner, richtet den Gesichts-Worker unter `/opt/smart-xray/face` ein, setzt `SMARTXRAY_FACE_HOME` per systemd-Drop-in, startet Jellyfin neu und prüft Status, Version, `faceReady` und einen Worker-Smoke-Test. Er aktiviert die Gesichtserkennung **nicht**, ändert keine Plugin-Einstellungen, setzt **keinen TMDB-Schlüssel** und setzt **nicht** `SMARTXRAY_TMDB_FACE_REFERENCES`. Er aktiviert keine Referenzquelle. Docker/Container werden abgelehnt. Der Installer ist für 0.4.1.0 unverändert: Er arbeitet manifestbasiert und enthält keine versionsspezifischen Schritte.

Voraussetzungen, Optionen wie `--dry-run`, Rückbau und Testgrenzen stehen in [deploy/README.md](deploy/README.md). Der Installer liest den Admin-Benutzernamen sichtbar und das Passwort verdeckt (ohne Echo) über `/dev/tty`; es gibt keine Passwort-, Token- oder Schlüsselargumente.

Der Tag `v0.4.1.0` ist für diesen Release-Kandidaten vorgesehen, aber noch nicht veröffentlicht. Erst nach dem Release ist die folgende URL verfügbar; bis dahin das Skript aus dem geprüften Kandidaten-Quellstand verwenden. Das Installerskript selbst ist gegenüber 0.4.0.0 unverändert.

```bash
curl -fsSL -o /tmp/smartxray-install.sh \
  https://raw.githubusercontent.com/Sorogoro/SmartXRay/v0.4.1.0/deploy/install.sh
less /tmp/smartxray-install.sh
sudo bash /tmp/smartxray-install.sh --dry-run
sudo bash /tmp/smartxray-install.sh
```

Der Tag pinnt das Installerskript; die Plugin-Version kommt aus dem Manifest. Mit `--plugin-version 0.4.1.0` lässt sich die Version festlegen. Weitere Schritte und Optionen stehen in [deploy/README.md](deploy/README.md#installer-herunterladen-und-ausführen). Das Skript nicht direkt per Pipe an eine Shell übergeben.

## Manuelle Installation aus dem Repository-Paket

Für den Release-Kandidaten 0.4.1.0 wurden das Paket `SmartXRay-0.4.1.0.zip`, `manifest.json` und `SHA256SUMS` lokal gebaut; sie sind noch nicht veröffentlicht. Die konkreten Prüfsummen stehen in `manifest.json` und `SHA256SUMS`; diese Anleitung wiederholt sie nicht. Das lokale Manifest führt 0.4.1.0 bereits als aktuelle Version; das öffentliche Manifest folgt erst mit dem Push, und 0.4.0.0, 0.3.0.0 sowie 0.2.0.0 bleiben als Historie. Die Dateien liegen an der Archivwurzel; das ZIP enthält keinen übergeordneten Plugin-Ordner. Lade ZIP und `SHA256SUMS` aus dem Repository-Verzeichnis herunter und prüfe die SHA-256-Summe. Die MD5-Prüfsumme im Manifest verwendet Jellyfin bei der Installation über den Plugin-Katalog.

1. Serverversion über das Dashboard oder `dpkg-query -W jellyfin-server` prüfen. Das ZIP herunterladen und die SHA-256-Summe prüfen.
2. **Vor dem Upgrade sichern:** Jellyfin stoppen und den Datenordner (insbesondere `<DataPath>/smart-xray/`) sowie die Plugin-Konfiguration sichern. Die Datenbankmigration ist additiv, ein Rückbau auf 0.4.0.0 oder 0.3.0.0 nach der Migration ist aber nicht als unterstützter Weg geprüft.
3. Als normaler Benutzer entpacken und den Inhalt in den Plugin-Ordner `Smart X-Ray_0.4.1.0` kopieren. Bei einem Update alte Plugin-Ordner vorher außerhalb von `plugins` sichern. Nur eine Kopie derselben Plugin-ID im Plugin-Verzeichnis belassen.
4. Jellyfin neu starten. Ab dem Neustart steht die Verwaltungsseite zur Verfügung.

```bash
(
  set -eu
  pkg=SmartXRay-0.4.1.0.zip
  grep -F "  $pkg" SHA256SUMS | sha256sum --check -
  staging=$(mktemp -d)
  unzip -q "$pkg" -d "$staging"
  test -f "$staging/Jellyfin.Plugin.SmartXRay.dll"
  plugin="Smart X-Ray_0.4.1.0"
  target=/var/lib/jellyfin/plugins
  sudo test ! -e "$target/$plugin"
  sudo mkdir -p "$target/$plugin"
  sudo cp -R "$staging/." "$target/$plugin/"
  sudo chown -R jellyfin:jellyfin "$target/$plugin"
  sudo systemctl restart jellyfin
  sudo systemctl is-active jellyfin
  printf 'Installiertes Plugin in %s\n' "$target/$plugin"
)
```

Im Dashboard unter **Plugins → Smart X-Ray** den Status prüfen. Falls das Plugin fehlt, die Meldungen mit `sudo journalctl -u jellyfin -n 150 --no-pager` prüfen. Insbesondere auf die geladene Version, Schreibrechte des Dienstkontos für den Datenordner und doppelte Plugin-Ordner achten. Für ein Update von 0.4.0.0 alte Plugin-Ordner (z. B. `Smart X-Ray_0.4.0.0`) vor dem Neustart aus `plugins` entfernen oder außerhalb sichern. Die lokale Datenbank bleibt im Datenordner erhalten und wird beim Start additiv ergänzt (`face_reference_fetches`, `face_windows.ref_sources`, `face_windows.diag`, `user_version=5`; `face_references`, `face_windows` und `tmdb_cache` bleiben). Vorhandene Referenzen bleiben erhalten; abgeschlossene Gesichtsergebnisse können beim Start entfernt werden, wenn sie auf einer deaktivierten Quelle beruhen. Altzeilen ohne Herkunftsangabe werden nur dann konservativ entfernt, wenn mindestens eine Quelle deaktiviert ist. Ein Rückbau auf 0.4.0.0 oder 0.3.0.0 ist nicht als unterstützter Weg geprüft.

## Player und erster Test

Für das X-Ray-Panel ist ein separater Webschritt nötig. Entweder `src/Web/player.js` als `smart-xray.js` neben `index.html` einbinden wie in [Web.md](docs/Web.md#webplayer-unter-ubuntu-aktivieren) beschrieben, oder das Skript in der Instanz über den [JavaScript Injector](docs/Web.md#javascript-injector) laden. Der Jellyfin-Dienst selbst schreibt keine Dateien im Webverzeichnis. Nach einer Aktualisierung von Jellyfin Web oder von Smart X-Ray die Einbindung prüfen.

Das Plugin startet ohne Vollscan. Anfangs gelten alle Bibliotheken mit den jeweiligen Jellyfin-Rechten. Nebenliegende Szenendateien werden gelesen. **Externer Abruf, lokale Bildanalyse, lokale Gesichtserkennung, TMDB-Anzeige und TMDB-Gesichtsreferenzen sind ausgeschaltet.** Bibliotheken, Quellen und Limits lassen sich in der Verwaltung einschränken. Den optionalen Szenenkatalog erst nach Festlegung der Datenfreigabe einrichten; die Anleitung steht in [Dienst.md](docs/Dienst.md).

Für einen Funktionstest lässt sich ein künstlicher 40-Sekunden-Clip mit stiller, deutsch markierter Tonspur erstellen. Die Beispielrollen sind vollständig fiktiv. Die Dateien in einen eigenen Testordner einer freigegebenen Filmbibliothek kopieren. Keine bestehende Videodatei überschreiben.

```bash
demo=$(mktemp -d)
/usr/lib/jellyfin-ffmpeg/ffmpeg -v error -f lavfi -i testsrc2=s=640x360:r=12:d=40 \
  -f lavfi -i anullsrc=d=40 -metadata:s:a:0 language=deu \
  -c:v libx264 -threads 1 -c:a aac "$demo/Film.mp4"
cp examples/Film.smartxray.json "$demo/Film.smartxray.json"
printf 'Beide Dateien in %s\n' "$demo"
```

Nach dem normalen Jellyfin-Bibliotheksscan den Clip im Webplayer öffnen. Den ersten asynchronen Import einige Sekunden abwarten. Bei 5 Sekunden ist Mira mit Original- und deutscher Synchronstimme sichtbar. Bei 10 Sekunden kommt Kai dazu. Bei 20 Sekunden steht „Allgemeine Besetzung“. Fehlen bei einem echten Film Belege für eine Szene, bleibt dieser Hinweis korrekt. Der Testclip prüft Szenenimport und Anzeige, nicht die Gesichtserkennung.

## Optionale Gesichtserkennung

Die lokale Gesichtserkennung ist unabhängig von Szenenimport, Bildabgleich und TMDB-Anzeige und wird nur für Titel ohne vorhandene Szenendaten verwendet. Sie ordnet bereits in Jellyfin geführte Darsteller anhand von Referenzbildern zu; unbekannte Personen werden nicht erkannt. Welche Referenzquellen gelten und welche Rechte gelten, steht unter [Gesichtsreferenzen einrichten](#gesichtsreferenzen-einrichten-0400) und in [Gesichter.md](docs/Gesichter.md).

Für die Einrichtung auf dem Server liegen `face-worker/setup.sh`, `face-worker/setup.ps1`, `face-worker/requirements.txt` und `face-worker/worker.py` im Installationsordner; `setup.sh` ist für Linux und `setup.ps1` für Windows vorgesehen. Das Skript richtet unter einem getrennten Zielverzeichnis eine Python-Umgebung samt geprüften Modellen ein; diese Dateien gehören nicht in das Plugin-Verzeichnis. Anschließend `SMARTXRAY_FACE_HOME` für den Jellyfin-Dienst setzen, im Dashboard die Bibliotheksfreigabe und **Lokale Gesichtserkennung aktivieren** wählen und die Einrichtung mit **Statistik aktualisieren** prüfen. Schritt-für-Schritt-Anleitung, Rechte, Datenschutz, Speicherbedarf und Rückbau: [Gesichter.md](docs/Gesichter.md).

Ohne eingerichtetes Hilfsprogramm meldet die Verwaltungsseite **Einrichtung fehlt**; das Plugin bleibt vollständig nutzbar. Die Gesichtserkennung startet keinen Bibliotheksscan. Sie prüft nur ein angefordertes 60-Sekunden-Fenster, bevorzugt vorhandene Trickplay-Bilder und nutzt Jellyfins FFmpeg nur bei ausdrücklich aktivierter Option und fehlenden oder unzureichenden Vorschauen.

## Gesichtsreferenzen einrichten (0.4.0.0)

Seit 0.4.0.0 nutzt die Gesichtserkennung Referenzbilder aus mehreren Quellen. Die Einrichtung ist optional; ohne Referenz erscheint eine Person nicht als Gesichtstreffer. Die Quellen sind getrennt schaltbar:

| Quelle | Standard | Was der Admin tun muss |
|---|---|---|
| Jellyfin-Porträts und Altbestand | **an** | Rechte prüfen; bei ungeklärter Herkunft im Dashboard abwählen. |
| Eigene Referenzbilder (Admin-Upload) | möglich | Nur rechtegeprüfte Bilder hochladen und die Rechtebestätigung setzen. |
| TMDB-Porträts | **aus** | Ausdrückliche schriftliche Sondervereinbarung außerhalb der Standard-API-Bedingungen einholen; `SMARTXRAY_TMDB_FACE_REFERENCES=1` als Selbstauskunft setzen; Schalter aktivieren; Schlüssel vorhanden; im Dashboard **TMDB-Referenzen laden**. |

Pro Identität werden höchstens **8 Referenzen** gespeichert – quellenübergreifend; Jellyfin-/Altbestandskopien zählen mit. Pro Analyse werden bis zu **64 Referenzbilder** von bis zu **64 Schauspielern** genutzt (fair per Round-Robin verteilt). Die Marge von 0,10 gilt zwischen Schauspielern.

### 1. Jellyfin-Porträts und Altbestand (Standard an)

- Die Quelle ist standardmäßig aktiv (`FaceJellyfinReferences=true`) und erhält das bisherige Verhalten. Jellyfin-Personenbilder werden bei Bedarf mit `ConvertImageToLocal` lokalisiert; der Altbestand `<DataPath>/smart-xray/portraits/<personGuidN>.jpg` wird gelesen.
- **Die Herkunft ist nicht verifiziert.** Jellyfin-Personenbilder und der Altbestand können aus fremden Quellen stammen, etwa von TMDB. Der Betreiber prüft die Rechte vor der Nutzung. Wer die Herkunft nicht klären kann, wählt im Dashboard **Jellyfin-Porträts und Altbestand als Referenzen verwenden** ab (oder setzt `faceJellyfinReferences=false` über die Einstellungen) und nutzt nur eigene Uploads.
- Smart X-Ray legt beim ersten Bedarf **verwaltete Kopien** unter `<DataPath>/smart-xray/references/` an (`face_references` mit Quelle `jellyfin` bzw. `jellyfin-cache`). Die Originale in Jellyfin und unter `smart-xray/portraits/` bleiben unberührt. Die Kopien zählen zum 8er-Limit und sind nicht über den **Löschen**-Button der Verwaltung löschbar.
- **Einmalige Übernahme:** Spätere Änderungen am Jellyfin-Bild oder am Altbestand werden in 0.4.1.0 nicht automatisch übernommen. Für eine Aktualisierung die betreffende Zeile in `face_references` und die Datei unter `references/` bei gestopptem Dienst entfernen; beim nächsten Bedarf wird das aktuelle Bild erneut kopiert.
- **Herkunft und Abschalten:** Beim Start entfernt der Dienst abgeschlossene Fenster mit Treffern, die auf einer deaktivierten Quelle beruhen (TMDB-Gate zu oder Jellyfin/Altbestand aus); Altzeilen ohne Herkunftsangabe werden dann konservativ entfernt. Die Bereinigung arbeitet fensterweise: Weitere Treffer im selben Fenster entfallen mit. Das Abschalten per Dashboard verwirft wie bisher alle Gesichtsfenster. Die Herkunft wird nur je Akteursschlüssel als Quellenlabel gespeichert, nicht je Einzelbild; sie kann daher eine Quelle mitführen, deren Bild nicht tatsächlich verwendet wurde.

### 2. Eigene Referenzbilder hochladen (optional)

- Im Dashboard unter **Plugins → Smart X-Ray** einen Titel wählen; im Bereich **Gesichtsreferenzen** den Schauspieler suchen.
- Datei (JPEG, PNG oder WebP, max. 8 MiB; der Worker akzeptiert nur Bilder mit genau einem erkannten Gesicht) wählen, optional eine Notiz erfassen und die Pflichtbestätigung setzen: „Ich habe die Rechte für dieses Bild geprüft und bestätige, dass ich es für den biometrischen Abgleich verwenden darf. Bei TMDB-Inhalten ist zusätzlich die schriftliche TMDB-Sondervereinbarung erforderlich; ein Upload umgeht die TMDB-Bedingungen nicht.“ Ein Upload von TMDB-Inhalten ohne diese Sondervereinbarung ist damit ausdrücklich nicht gestattet.
- **Referenz hochladen**. Ohne Bestätigung nimmt der Server nichts an (400; die Oberfläche meldet „Ohne bestätigte Rechte kein Upload. Bitte die Rechteprüfung bestätigen.“). Pro Schauspieler sind höchstens 8 Referenzen zulässig. Die Datei wird unter `<DataPath>/smart-xray/references/` gespeichert; in API-Antworten und Logs erscheinen keine Pfade oder Bildbytes.
- **Löschen** entfernt Operator- und TMDB-Referenzen samt verwalteter Datei; Jellyfin-/Altbestandskopien sind nicht über das Dashboard löschbar. Nach erfolgreichem Upload oder Löschen werden **alle** Gesichtsfenster – auch vorgemerkte und laufende – verworfen; betroffene Fenster müssen erneut geprüft werden.
- Das Dashboard markiert ein gespeichertes Bild nicht als unbrauchbar. Gruppenbilder oder ungeeignete Ausschnitte werden erst im Worker übersprungen; ein fehlender Treffer ist dann kein Fehler.
- Diese Bestätigung ist eine Selbstauskunft. Sie ersetzt keine Rechteprüfung; der Betreiber bleibt für die Rechte an den Bildern verantwortlich.

### 3. TMDB-Gesichtsreferenzen (nur mit ausdrücklicher schriftlicher Sondervereinbarung)

**Nur durchführen, wenn eine ausdrückliche schriftliche Sondervereinbarung mit TMDB außerhalb der Standard-API-Bedingungen für den biometrischen Abgleich vorliegt.** Die TMDB-Standardbedingungen untersagen in §1.C die Nutzung von TMDB-Inhalten im Zusammenhang mit ML/KI und sehen dafür keine Standardfreigabe vor. Öffentlich dokumentiert ist kein ML-Freigabeverfahren; die Bedingungen nennen eine schriftliche Vereinbarung ausdrücklich nur für kommerzielle Nutzung. §1.C untersagt zudem Ableitungen/Derivate; ob Embeddings, Ausschnitte oder ähnliche abgeleitete Nutzungen zulässig wären, ist unklar. Die Software prüft die Sondervereinbarung nicht; die Umgebungsvariable ist eine Selbstauskunft des Betreibers, kein Nachweis.

1. **Sondervereinbarung einholen und aufbewahren.** Form und Umfang mit TMDB klären; sie sollte ausdrücklich den biometrischen Abgleich mit TMDB-Personenbildern, die Verwendung von TMDB-Credits als Gesichtskandidaten und den Umgang mit Cache-Kopien umfassen. Ohne ausdrückliche schriftliche Sondervereinbarung diesen Abschnitt nicht durchführen.
2. **Serverumgebungsvariable setzen.** Sie ist kein Geheimnis, aber eine ausdrückliche Bestätigung:

   ```bash
   sudo install -d /etc/systemd/system/jellyfin.service.d
   printf '%s\n' '[Service]' 'Environment="SMARTXRAY_TMDB_FACE_REFERENCES=1"' | \
     sudo tee /etc/systemd/system/jellyfin.service.d/smart-xray-face-refs.conf >/dev/null
   sudo systemctl daemon-reload
   sudo systemctl restart jellyfin
   ```

   Alternativ die Zeile `SMARTXRAY_TMDB_FACE_REFERENCES=1` in die bereits vorhandene, nur für root lesbare Umgebungsdatei `/etc/smart-xray/tmdb.env` aufnehmen (siehe [TMDB.md](docs/TMDB.md)). Die Variable muss den exakten Wert `1` haben. Sie allein bewirkt nichts; die Einstellung und der Schlüssel müssen hinzukommen.
3. **TMDB-Schlüssel.** Ein Schlüssel muss gemäß [Optionale TMDB-Anzeige](#optionale-tmdb-anzeige-nur-anzeige) vorhanden sein. Der Installer setzt keinen Schlüssel. Schlüssel niemals ausgeben (siehe [Keine Schlüsselausgabe](#keine-schlüsselausgabe)).
4. **Im Dashboard aktivieren.** Unter **Lokale Gesichtserkennung** die Option **TMDB-Porträts zusätzlich als Referenzen verwenden (Standard: aus)** anhaken und **Einstellungen speichern**. Die Verwaltung zeigt bei fehlender Freigabe oder fehlendem Schlüssel eine Warnung; der Button **TMDB-Referenzen laden** bleibt dann deaktiviert.
5. **Referenzen laden.** Einen Titel wählen und im Bereich **Gesichtsreferenzen** auf **TMDB-Referenzen laden** klicken. Der Server lädt für höchstens 16 Kandidaten mit TMDB-ID je Aufruf fehlende oder unvollständige TMDB-Referenzen, höchstens 6 Bilder pro Person, 150 Tage gültig. Je Person gilt ein Budget von 30 Sekunden, je Aufruf zusätzlich 60 Sekunden. Leere oder 404-Galerien werden 24 Stunden nicht erneut kontaktiert, unvollständige Bilddownloads 1 Stunde; Transport- und Auth-Fehler brechen den Lauf ab. Die Antwort meldet `saved`, `skipped`, `contacted`, `waiting` und `retryAfterSeconds`; die Verwaltung zeigt „kontaktiert“ und „warten“ an. Bei Bedarf später erneut laden; ein Teilabruf wird nach dem Cooldown aufgefahren und gilt nicht als fertig. Ohne vollständige Voraussetzungen antwortet die Route mit 409 und sendet kein HTTP an TMDB. TMDB-Zusatzpersonen werden nur bei vollständigem Gate und aktiver TMDB-Anzeige zu Kandidaten; sonst bleiben sie reine Anzeige.
6. **Prüfen.** **Minute prüfen** ausführen und die Statistik aktualisieren. Nach dem Laden neuer Referenzen werden **alle** Gesichtsfenster – auch vorgemerkte und laufende – verworfen und müssen erneut geprüft werden. **Gesichtsergebnisse verwerfen** verwirft alle Fenster, aber keine Referenzen.
7. **Freigabe entziehen.** `SMARTXRAY_TMDB_FACE_REFERENCES=1` aus der Dienstkonfiguration entfernen und die Einstellung ausschalten; Jellyfin neu starten. Beim Start werden abgeschlossene Fenster mit `tm-`-Treffern verworfen und Fenster entfernt, deren Treffer nachweislich TMDB-Referenzen verwendet haben; Altzeilen ohne Herkunftsangabe werden konservativ entfernt. Die Bereinigung arbeitet fensterweise. Lokale Treffer ohne TMDB-Herkunft bleiben. Alternativ **Gesichtsergebnisse verwerfen** ausführen. Bei Widerruf oder unklarer Herkunft müssen **alle** Referenzen samt Dateien und Sicherungen gelöscht werden, nicht nur die Zeilen mit `source='tmdb'`; siehe [TMDB.md](docs/TMDB.md#löschung-und-rückbau).

Details zu Ablauf, Grenzen, getrennten Speichern, Löschung und offenen Rechtsfragen stehen in [TMDB.md](docs/TMDB.md#tmdb-gesichtsreferenzen-0400) und [Gesichter.md](docs/Gesichter.md#referenzquellen-und-rechte).

## Optionale TMDB-Anzeige (nur Anzeige)

Die TMDB-Anzeige ergänzt für Filme und Episoden fehlende Personen und Porträts. Sie ist standardmäßig aus und liefert keine Szenenzeiten; Anzeige-Porträts werden nie als Gesichtsreferenz verwendet. Die optionale TMDB-Referenzquelle ist ein getrennter Weg (siehe oben). Die [TMDB-API-Bedingungen](https://www.themoviedb.org/api-terms-of-use) untersagen eine Nutzung im Zusammenhang mit ML/KI und sehen dafür keine Standardfreigabe vor; außerdem gelten Attributionspflichten, eine Cache-Grenze von sechs Monaten und besondere Regeln für kommerzielle Nutzung. **Attribution ist nicht automatisch für jeden Client erledigt:** API-Clients, die TMDB-Daten anzeigen, müssen TMDB-Logo und Pflichttext selbst dauerhaft sichtbar einbinden; die dauerhaft sichtbare Attribution ist in Smart X-Ray derzeit nur im Admin-Bereich umgesetzt, was ein Risiko für Player und Drittclients bleibt. Einzelheiten: [TMDB.md](docs/TMDB.md).

**Attribution.** Das Dashboard zeigt unter **Quellen und Lizenzen** das TMDB-Logo und den nach den API-Bedingungen erforderlichen Pflichttext; bei TMDB-Inhalten im Player erscheint der Pflichttext zusammen mit dem deutschen Hinweis. Die Attribution darf nicht entfernt oder verändert werden. Die FAQ von TMDB verlangt die Attribution in einem „About“-/„Credits“-Bereich und nennt eine abweichende Kurzformel; Smart X-Ray verwendet den Wortlaut der API-Bedingungen. Smart X-Ray ist nicht von TMDB unterstützt oder zertifiziert. Die dauerhaft sichtbare Attribution ist derzeit nur im Admin-Bereich umgesetzt; für den Player und andere Clients, die TMDB-Daten anzeigen, muss der Betreiber Logo und Pflichttext selbst dauerhaft sichtbar einbinden. Siehe [TMDB.md](docs/TMDB.md#rechtliche-grenzen-und-attribution).

Der Schlüssel wird in dieser Reihenfolge serverseitig aufgelöst:

1. Umgebungsvariable `SMARTXRAY_TMDB_TOKEN` (TMDB-v4-Bearer-Token),
2. Umgebungsvariable `SMARTXRAY_TMDB_KEY` (TMDB-v3-API-Schlüssel, 32 Hexzeichen),
3. Feld `TmdbApiKey` in `<PluginConfigurationsPath>/Jellyfin.Plugin.Tmdb.xml` (32 Hexzeichen).

Ein fest eingebauter Fallback-Schlüssel des Jellyfin-TMDB-Plugins wird nicht verwendet. Der Schlüssel erscheint nicht in den Plugin-Einstellungen, API-Antworten oder Logs. Der Installer setzt keinen Schlüssel; seine read-only Prüfung der Jellyfin-TMDB-XML ist kein Ersatz für die Konfiguration. Die TMDb-Konfigurationsseite in Jellyfin 12.4.0 bietet kein Schlüsselfeld; setze den Schlüssel in diesem Fall über `SMARTXRAY_TMDB_KEY` in der Dienstumgebung. Die konkreten Schritte stehen in [TMDB.md](docs/TMDB.md) im Abschnitt „Schlüssel auf einem nativen Ubuntu-/systemd-Server setzen“. Nach dem Setzen einer Umgebungsvariablen Jellyfin neu starten. Anschließend im Dashboard **TMDB-Besetzung und -Porträts ergänzen (nur Anzeige)** aktivieren, speichern und **Statistik aktualisieren**. Der Status zeigt **Aus**, **Bereit**, **Schlüssel fehlt** oder **ungültig**; **Bereit** ist kein Live-Test.

TMDB nutzt die vorhandenen Hintergrundjobs für geöffnete oder gespielte Titel; es gibt keinen Vollscan und keine eigene Warteschlange. Credits werden 30 Tage ohne neuen Abruf verwendet; bei Fehlern bleibt ein gültiger Stand bis zur harten Grenze von 180 Tagen nutzbar. 404/leere Antworten werden 24 Stunden negativ gespeichert, 401/403 sperren die Schlüsselquelle 24 Stunden. Cache und Porträts liegen unter `<DataPath>/smart-xray/tmdb/` und gehören in die Sicherung. Details zu Fristen, Fehlern, Bildroute, Attribution und Rückbau stehen in [TMDB.md](docs/TMDB.md).

## Keine Schlüsselausgabe

TMDB-Schlüssel, Admin-Passwörter und Sitzungstoken dürfen nicht in Argumenten, Logs, Fehlerberichten, Screenshots oder der Shell-History erscheinen. Für Einrichtung und Betrieb gilt:

- **Schlüssel verdeckt einlesen.** `read -rsp 'TMDB-v3-API-Key: ' K; echo` (ohne Echo), danach schreiben und `unset K`. Kein `--key`/`--api-key`-Argument, kein `export` in eine geteilte Shell, kein `set -x` in Skripten mit Schlüsselexport.
- **Schlüssel in einer geschützten Datei.** `/etc/smart-xray/tmdb.env` mit `umask 077` (Modus 600) für root anlegen und per systemd `EnvironmentFile=` einbinden. Die Datei nicht in Backups, Tickets oder Chat kopieren.
- **Keine vollständige Umgebungsliste ausgeben.** `systemctl show jellyfin -p Environment`, `ps e`, `/proc/<pid>/environ`, `env` oder `printenv` können Schlüsselwerte anzeigen, wenn sie per `Environment=` gesetzt wurden. Solche Ausgaben nicht in Logs, Tickets oder Screenshots übernehmen. Für die Face-Einrichtung genügt es, im Dashboard zu prüfen, ob `SMARTXRAY_FACE_HOME` wirkt; den TMDB-Status zeigt das Dashboard als **Bereit / Schlüssel fehlt / ungültig** ohne Schlüsselwert.
- **Ziel nur prüfen, nicht ausgeben.** Statt `systemctl show ... Environment` die systemd-Konfiguration mit `systemctl cat jellyfin` ansehen (sie enthält bei `EnvironmentFile=` keinen Schlüsselwert) und die Wirkung im Dashboard prüfen.
- **Installer und Plugin geben nichts aus.** Der Installer setzt keinen Schlüssel und keine Referenzfreigabe; er fragt nur Admin-Benutzername (sichtbar) und Passwort (verdeckt) ab. Das Plugin schreibt keine Schlüssel, Tokens, Bildpfade oder Bildbytes in Antworten oder Logs. Die Referenzverwaltung zeigt nur Metadaten (Herkunft, Rechte, Größe, Ablauf, Notiz).
- **Widerruf.** Nach Verdacht auf Offenlegung den Schlüssel beim Anbieter widerrufen, die Datei bzw. Umgebungsvariable entfernen, Jellyfin neu starten und die 24-Stunden-Sperre durch Speichern der Einstellungen zurücksetzen.

## Betrieb und Rückbau

- **Datenordner.** Der Cache liegt unter `<DataPath>/smart-xray/cache.db`, häufig `/var/lib/jellyfin/data/smart-xray/cache.db`. Das Verzeichnis enthält lokale Korrekturen, optionale Charakterbilder, den TMDB-Anzeige-Cache (`tmdb/portraits/`, `tmdb_cache`), den Altbestand für Gesichtsreferenzen (`portraits/`, Originale werden nur gelesen) und die verwalteten Referenzbilder (`references/`, `face_references`). Die Tabellen `face_reference_fetches` und `face_windows.ref_sources` speichern Abruf- und Herkunftsmetadaten (keine Bilder, Einbettungen, Schlüssel oder Pfade). Es ist kein Wegwerfverzeichnis. Für ein konsistentes Backup bei gestopptem Server das gesamte Verzeichnis und die zugehörige Plugin-XML unter `plugins/configurations` sichern. Schreibrechte auf das Dienstkonto begrenzen. Ältere Sicherungen können gelöschte Referenzen oder TMDB-Inhalte noch enthalten.
- **Ressourcen.** Für kleine Systeme zunächst einen Decoderthread, 256 MiB FFmpeg-Budget, 60 % aktive Zeit, CPU und aktivierte Stream-Drosselung wählen. Für die Gesichtserkennung sind standardmäßig 512 MiB Budget und eine Mindestähnlichkeit von 0,55 vorgesehen; während einer Wiedergabe läuft der Worker mit einem Thread. Pro Analyse sind höchstens 64 Referenzbilder von höchstens 64 Schauspielern zulässig; pro Identität sind bis zu 8 Referenzen gespeichert. Bei GPU-Betrieb den Zugriff des Dienstkontos auf das freigegebene Gerät prüfen. Die Datenbank gehört auf ein lokales Dateisystem. Die Filmdateien dürfen schreibgeschützt sein.
- **Vorübergehend deaktivieren.** Gesichtserkennung im Dashboard ausschalten: **alle** Gesichtsfenster werden verworfen; es bleiben keine alten Schätzungen erhalten. Nach erneutem Aktivieren müssen Fenster neu geprüft werden; Referenzen und Einstellungen bleiben erhalten. Referenzquelle **Jellyfin/Altbestand** abwählen: deren Kopien werden nicht mehr genutzt, bleiben aber gespeichert; alle Gesichtsfenster werden verworfen. TMDB-Referenzen: Einstellung ausschalten **und** `SMARTXRAY_TMDB_FACE_REFERENCES=1` aus der Dienstkonfiguration entfernen und Jellyfin neu starten; beim Start werden abgeschlossene Fenster mit `tm-`-Treffern verworfen und Fenster entfernt, die Treffer mit TMDB-Herkunft oder ohne Herkunftsangabe enthalten. Die Bereinigung arbeitet fensterweise; lokale Treffer ohne TMDB-Herkunft in anderen Fenstern bleiben. Die TMDB-Anzeige stoppt neue Abrufe und blendet Zusatzeinträge aus; beim Abschalten werden abgeschlossene Fenster mit `tm-`-Treffern verworfen. Ihr Cache bleibt bis zur Bereinigung oder manuellen Löschung erhalten. Bereits gespeicherte TMDB-Referenzen werden nach Ablauf von 150 Tagen beim Start oder im Hintergrund (gedrosselt, etwa alle zehn Minuten) samt Dateien entfernt; wurden Referenzen entfernt, werden alle abgeschlossenen Fenster verworfen.
- **Referenzen löschen.** Einzelne Operator-/TMDB-Referenzen über **Löschen** entfernen (nur sichtbar, solange die Referenz als nutzbar gelistet ist). **Gesichtsergebnisse verwerfen** verwirft alle Gesichtsfenster (auch vorgemerkte und laufende), aber keine Referenzen. Für eine vollständige Löschung aller Referenzen Jellyfin stoppen, `<DataPath>/smart-xray/references/` entfernen und die Tabelle `face_references` leeren. Solange Jellyfin-/Altbestand aktiv ist, werden diese Quellen beim nächsten Bedarf erneut importiert. Den Altbestand `portraits/` und Jellyfin-Personenbilder nur nach eigener Prüfung entfernen. Jellyfin-/Altbestandskopien lassen sich für eine Aktualisierung einzeln entfernen (Zeile und Datei bei gestopptem Dienst); ein Dashboard-Knopf dafür existiert nicht.
- **TMDB-Daten löschen.** Für den Anzeige-Cache `tmdb/portraits/` und `tmdb_cache` entfernen. Alle TMDB-Referenzen lassen sich über den Dashboard-Knopf **Alle TMDB-Referenzen löschen** bzw. die Admin-Route `POST /SmartXRay/References/Tmdb/Delete` löschen (`{"deleted":n}`; ohne Selbstauskunft nutzbar, entfernt alle Zeilen mit `source='tmdb'` samt Dateien, leert `face_reference_fetches` und verwirft alle Gesichtsfenster; Operator/Jellyfin bleiben). Alternativ bei gestopptem Dienst die TMDB-Zeilen in `face_references` und die zugehörigen Dateien unter `references/` entfernen. **Nach einer TMDB-Kündigung, einem Widerruf oder bei unklarer Herkunft reicht das Löschen von `source='tmdb'` nicht:** Dann müssen alle Referenzen samt Dateien unter `references/` und `portraits/` sowie alle Sicherungen gelöscht werden, unabhängig von ihrer Quellenkennzeichnung; auch Admin-Uploads und Jellyfin-/Altbestandskopien können TMDB-Inhalte enthalten. Das Plugin erkennt eine Kündigung nicht automatisch. Die vollständige Schrittfolge steht in [TMDB.md](docs/TMDB.md#löschung-und-rückbau).
- **Schlüssel und Selbstauskunft entfernen.** `SMARTXRAY_TMDB_KEY`/`SMARTXRAY_TMDB_TOKEN` aus der Dienstkonfiguration entfernen, Schlüssel beim Anbieter widerrufen und `SMARTXRAY_TMDB_FACE_REFERENCES=1` entfernen; Jellyfin neu starten.
- **Worker entfernen.** Zuerst die Gesichtserkennung im Dashboard ausschalten und Jellyfin stoppen. Danach das Einrichtungsziel (standardmäßig `/opt/smart-xray/face`) entfernen und `SMARTXRAY_FACE_HOME` aus der Dienstkonfiguration nehmen. Der Plugin-Ordner kann anschließend wie oben beschrieben entfernt werden. Gespeicherte Schätzungen, Referenzen und Daten bleiben erhalten, solange der Datenordner nicht entfernt wird; für eine vollständige Löschung das Datenverzeichnis nach einer Sicherung entfernen. Die Modell- und Python-Lizenzen gelten unabhängig davon.
- **Installer-Backups.** Der Installer sichert alte Plugin-Ordner vor dem Verschieben; sein Backup-Verzeichnis, die Rückbau-Schritte und die Optionen stehen in [deploy/README.md](deploy/README.md).
- **Upgrade/Rückbau.** Die Migration auf `user_version=5` ist additiv (`face_reference_fetches`, `face_windows.ref_sources`, `face_windows.diag`); vor dem Upgrade sichern. Ein Rückbau auf 0.4.0.0 oder 0.3.0.0 nach der Migration ist nicht als unterstützter Weg geprüft. Die Datei- und Datenbankstände gehören in ein kontrolliertes Backup; ältere Sicherungen können gelöschte Referenzen oder TMDB-Inhalte noch enthalten.

Der Server- und Webtest erfolgte unter Windows mit Jellyfin 12.4, Testmedien, synthetischen Gesichtsbildern und dem lokalen Worker. Die TMDB-Tests verwenden einen Fake-HTTP-Handler; ein Live-Lauf gegen TMDB mit echtem Schlüssel, realer schriftlicher Sondervereinbarung und realen Titeln ist nicht Teil der automatisierten Tests. Die Ubuntu-Kommandos sind für die native Paketstruktur geschrieben. Ein nativer Ubuntu-/systemd-Lauf des Installers, ein Hardwarebeschleunigungslauf und die Gesichtserkennung mit realen Filmen und kommerziellen Inhalten wurden nicht auf Genauigkeit geprüft. Die Software prüft keine Rechte an Referenzbildern und keine TMDB-Vereinbarung. Der Stand 0.4.1.0 ist ein Release-Kandidat; eine produktive Installation wurde nicht geprüft. Weitere Testzahlen und -grenzen stehen im [Änderungsbericht 0.4.1.0](docs/Änderungsbericht-0.4.1.0.md#tests-und-nachweise) und im [Änderungsbericht 0.4.0.0](docs/Änderungsbericht-0.4.0.0.md#tests-und-nachweise).
