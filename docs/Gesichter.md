# Lokale Gesichtserkennung einrichten und betreiben

Smart X-Ray kann für **Filme und Serienfolgen ohne vorhandene Szenendaten** die bereits in Jellyfin geführte Besetzung lokal wiedererkennen. Die Funktion ist optional und standardmäßig aus. Sie arbeitet ausschließlich auf dem Server, lädt zur Laufzeit nichts aus dem Netz und legt keine Gesichtsbilder, Gesichtsausschnitte oder Merkmalsvektoren in der Datenbank ab.

Die Wiedererkennung ist bewusst begrenzt: Zugeordnet werden nur Personen, die in der Jellyfin-Besetzung stehen und für die ein lokales Porträt existiert. Unbekannte Personen werden nicht identifiziert, neue Rollen oder Synchronstimmen nicht abgeleitet. Der ausgegebene Wert ist eine Kosinus-Ähnlichkeit und keine Wahrscheinlichkeit.

**TMDB bleibt außen vor.** Die optionale [TMDB-Anzeige](TMDB.md) ergänzt zwar Besetzung und Porträts in der Anzeige, fließt aber weder in die Gesichtserkennung noch in den Porträtcache. Als Referenzen dienen ausschließlich lokale Jellyfin-Porträts und der operatorbefüllte `portraits/`-Cache.

## Funktionsweise in Kürze

1. **Nur bei Bedarf.** Ausgelöst wird ein einzelnes 60-Sekunden-Fenster durch **Minute prüfen** in der Verwaltung oder durch Wiedergabeereignisse einer nicht pausierten, nicht automatisierten Sitzung. Ein Abruf des X-Ray-Panels löst keine Gesichtserkennung aus. Es gibt keinen Bibliotheksscan und keine nachträgliche Massenanalyse. Titel mit vorhandenen Szenendaten werden nicht analysiert.
2. **Trickplay zuerst.** Der Dienst verwendet vorhandene Jellyfin-Trickplay-Bilder der passenden Fassung. Er fordert keine neue Trickplay-Erzeugung an. Sind brauchbare Vorschauen vorhanden, wird kein Video dekodiert.
3. **FFmpeg nur bei Bedarf.** Die Option **Bei fehlenden Trickplay-Bildern FFmpeg verwenden** ist standardmäßig aus. Nur wenn sie aktiviert ist und weniger als zwei verwertbare Beobachtungen aus Trickplay vorliegen, werden bis zu vier Einzelbilder aus der lokalen Datei gewonnen. Das erhöht die Serverlast.
4. **Lokaler Abgleich.** Der Python-Worker erkennt Gesichter mit YuNet und vergleicht sie mit bis zu 32 Referenzporträts der Besetzung. Ein Treffer wird nur akzeptiert, wenn er einen Mindestwert erreicht, sich ausreichend vom zweitbesten Porträt unterscheidet und durch eine nahe benachbarte Beobachtung bestätigt wird.
5. **Ergebnis.** Gespeichert werden nur erkannte Auftrittsintervalle mit Besetzungsschlüssel, Kosinuswert und Bildquelle. Die Anzeige bleibt „Allgemeine Besetzung“, wenn keine ausreichende Evidenz vorliegt.

## Voraussetzungen

- Jellyfin Server 12.4.0 mit Smart X-Ray 0.3.0.0 oder neuer.
- **CPython 3.10 bis 3.14** mit `venv` und `pip`. Die mitgelieferten, gehashten Pakete decken glibc-Linux (x86_64/AArch64, z. B. Ubuntu) und Windows x86_64 ab; musl-Systeme, PyPy und Free-Threaded-Builds sind nicht zugesagt.
- Schreibzugriff auf das Einrichtungsziel, während das Skript läuft. Der Jellyfin-Dienst benötigt später nur **Lesezugriff** auf `venv/` und `models/`.
- Netzwerkzugriff **nur während der Einrichtung** für die beiden Modelldateien und die Python-Pakete. Der spätere Betrieb ist vollständig lokal.
- Standardmäßig sind rund 512 MiB Arbeitsspeicher für den Worker vorgesehen. Die Modelle belegen zusammen etwa 37 MiB; Python-Umgebung, Pakete und ein entpackter Trickplay-Bogen benötigen zusätzlichen Platz. Rechnen Sie mit mehreren hundert MiB Speicherbedarf. Der Worker wird nur für die Dauer eines Fensters gestartet und nach 90 Sekunden Leerlauf beendet.
- Der optionale FFmpeg-Rückfall nutzt die in Jellyfin konfigurierte FFmpeg-Datei. Für die reine Trickplay-Nutzung ist kein FFmpeg erforderlich.

Die Modelle sind **nicht** Bestandteil des Installationsarchivs. Das Einrichtungsskript lädt ausschließlich folgende, per SHA-256 fixierte Dateien aus dem offiziellen OpenCV Zoo:

| Datei | Größe | SHA-256 | Lizenz |
|---|---:|---|---|
| `models/face_detection_yunet_2023mar.onnx` | 232.589 Bytes | `8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4` | MIT |
| `models/face_recognition_sface_2021dec.onnx` | 38.696.353 Bytes | `0ba9fbfa01b5270c96627c4ef784da859931e02f04419c829e83484087c34e79` | Apache-2.0 |

Die Modelle stammen aus dem [OpenCV Zoo](https://github.com/opencv/opencv_zoo). Die Lizenztexte liegen dort im jeweiligen Modellverzeichnis. OpenCV Zoo selbst steht unter Apache-2.0; für die Python-Pakete gelten die Lizenzen von OpenCV (Apache-2.0), NumPy (BSD-3-Clause) und CPython (PSF). Die Modelle werden vom Skript direkt von `media.githubusercontent.com` geladen. Die normalen `raw.githubusercontent.com`-Adressen liefern bei diesen Dateien nur Git-LFS-Zeiger und werden deshalb nicht verwendet.

## Einrichtung unter Ubuntu

Die Befehle im Installationsarchiv ausführen und den Server vorher installieren. Das Einrichtungsziel wird mit `sudo` angelegt und liegt getrennt vom Plugin- und Datenordner, standardmäßig `/opt/smart-xray/face`.

1. **Python und venv-Modul installieren**, falls noch nicht vorhanden:

   ```bash
   sudo apt-get update
   sudo apt-get install -y python3 python3-venv
   python3 --version
   ```

2. **In den entpackten Plugin-Ordner wechseln** und das Setup ausführen. Das Skript legt die virtuelle Umgebung an, installiert die gehashten Pakete, lädt die Modelle, prüft Größe und SHA-256 und führt einen kurzen Test des echten Workers aus. Es bricht bei jedem Fehler ab. Ein erneuter Lauf ist möglich und überspringt bereits gültige Modelle.

   ```bash
   cd "/var/lib/jellyfin/plugins/Smart X-Ray_0.3.0.0"
   sudo bash face-worker/setup.sh /opt/smart-xray/face
   ```

   Das Skript verwendet `python3` aus `PATH`. Für eine bestimmte Installation kann `PYTHON` gesetzt werden, beispielsweise `sudo env PYTHON=/usr/bin/python3.12 bash face-worker/setup.sh /opt/smart-xray/face`. Das Zielverzeichnis muss absolut sein und darf kein symbolischer Link sein. Ein bestehendes `venv/` wird nur weiterverwendet, wenn es eine unterstützte Python-Version und `pip` enthält; andernfalls bittet das Skript darum, `venv/` zu entfernen. Ein `sudo`-Lauf ist der einfachste Weg, damit `/opt/smart-xray/face` für den Dienst lesbar ist. Alternativ kann ein berechtigter Benutzer in ein eigenes Verzeichnis installieren; `SMARTXRAY_FACE_HOME` muss dann darauf zeigen.

3. **Prüfen, ob der Dienstbenutzer lesen darf.** Das Skript setzt `umask 022`; bei einem zuvor anders angelegten Zielverzeichnis die Rechte kontrollieren:

   ```bash
   sudo -u jellyfin test -x /opt/smart-xray/face/venv/bin/python
   sudo -u jellyfin test -r /opt/smart-xray/face/models/face_detection_yunet_2023mar.onnx
   sudo -u jellyfin test -r /opt/smart-xray/face/models/face_recognition_sface_2021dec.onnx
   ```

   Jede dieser Prüfungen muss ohne Fehlermeldung enden. Das Skript setzt `umask 022` und legt Dateien und Verzeichnisse damit standardmäßig lesbar bzw. ausführbar an. Wurde das Zielverzeichnis zuvor mit restriktiven Rechten angelegt, genügt in der Regel ein Korrigieren der Verzeichnisrechte, zum Beispiel:

   ```bash
   sudo chmod 755 /opt/smart-xray /opt/smart-xray/face
   ```

   Die Rechte der vom Skript erzeugten Dateien danach erneut prüfen. Ein `chown -R` auf Systembibliotheken oder symbolische Verweise ist weder nötig noch empfohlen.

4. **`SMARTXRAY_FACE_HOME` für den Jellyfin-Dienst setzen.** Die Variable aus der Shell des Administrators erreicht den Dienst nicht. Für die native systemd-Installation:

   ```bash
   sudo systemctl edit jellyfin
   ```

   Im Editor einfügen:

   ```ini
   [Service]
   Environment="SMARTXRAY_FACE_HOME=/opt/smart-xray/face"
   ```

   Speichern, dann:

   ```bash
   sudo systemctl daemon-reload
   sudo systemctl restart jellyfin
   systemctl show jellyfin -p Environment
   ```

   In der Ausgabe muss `SMARTXRAY_FACE_HOME=/opt/smart-xray/face` erscheinen. Wird das Standardziel `/opt/smart-xray/face` verwendet, ist die Variable streng genommen nicht nötig, weil der Code denselben Standardwert hat. Sie explizit zu setzen verhindert aber Verwechslungen bei abweichenden Zielen. Eine leere Variable ist unzulässig. Bei einer älteren Installation mit `/etc/default/jellyfin` kann die Variable alternativ dort gesetzt werden; die tatsächliche Startkonfiguration des Dienstes ist maßgeblich.

5. **In der Verwaltung aktivieren.** Im Dashboard **Plugins → Smart X-Ray** öffnen. Unter **Bibliotheken und Datenquellen** die gewünschte Bibliothek freigeben, **Lokale Gesichtserkennung aktivieren** anhaken und **Einstellungen speichern**. Für den ersten Versuch **Bei fehlenden Trickplay-Bildern FFmpeg verwenden** ausgeschaltet lassen. **Statistik aktualisieren** muss bei **Gesichtserkennung** den Wert **Eingerichtet** zeigen. Ist das nicht der Fall, zuerst die Punkte unter [Fehlerbehebung](#fehlerbehebung) prüfen.

6. **Das Einrichtungsskript erneut laufen lassen**, wenn Python, Pakete oder Modelle aktualisiert werden sollen. Es prüft die Modelle erneut und installiert die in `requirements.txt` fixierten Pakete. Danach Jellyfin neu starten.

### Manueller Modell-Download

Falls der Server keinen Internetzugang hat, können die beiden Dateien auf einem anderen Rechner von den folgenden Adressen geladen, per SHA-256 geprüft und auf den Server in das Zielverzeichnis unter `models/` kopiert werden:

- `https://media.githubusercontent.com/media/opencv/opencv_zoo/48b10fa505aeb51fbd127fc60a5c660040e823b7/models/face_detection_yunet/face_detection_yunet_2023mar.onnx`
- `https://media.githubusercontent.com/media/opencv/opencv_zoo/48b10fa505aeb51fbd127fc60a5c660040e823b7/models/face_recognition_sface/face_recognition_sface_2021dec.onnx`

Auf dem Server anschließend prüfen:

```bash
cd /opt/smart-xray/face/models
sha256sum -c <<'EOF'
8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4  face_detection_yunet_2023mar.onnx
0ba9fbfa01b5270c96627c4ef784da859931e02f04419c829e83484087c34e79  face_recognition_sface_2021dec.onnx
EOF
```

Die Python-Pakete müssen in diesem Fall ebenfalls aus dem Quellpaket auf einen Rechner mit passender Python-Umgebung installiert werden; alternativ wird ein lokaler Paket-Proxy für `pip` verwendet. Die Prüfsummen in `face-worker/requirements.txt` sind dafür bindend. Ohne die passende Umgebung und Modelle meldet die Verwaltung **Einrichtung fehlt**.

## Einrichtung unter Windows

Windows wird vom Plugin und vom Python-Worker unterstützt. Die getestete Konfiguration ist Windows x64 mit CPython 3.12 und der 64-Bit-Windows-Ausgabe der gepinnten Pakete. Für Windows gibt es `face-worker/setup.ps1` (PowerShell 5.1 oder neuer). Es benötigt keine Git-Bash-Installation.

1. **Python 3.10–3.14 (64 Bit)** mit `venv` und `pip` installieren. Der `py`-Launcher oder `python` im `PATH` wird automatisch erkannt; Store-Alias-Stubs werden dabei übersprungen. Alternativ den vollständigen Pfad des echten Interpreters mit `-Python` angeben. Der Testserver dieser Lieferung nutzte CPython 3.12.14.
2. **PowerShell im entpackten Ordner öffnen** und das Setup in ein Verzeichnis außerhalb des Plugin-Ordners ausführen. Standardziel ist `C:\ProgramData\SmartXRay\face`. Für das Ziel und spätere Dienst-Systemvariablen sind Administratorrechte erforderlich; das Skript selbst erhöht die Rechte nicht.

   ```powershell
   Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass
   .\face-worker\setup.ps1 -Target 'C:\ProgramData\SmartXRay\face'
   ```

   Optional einen bestimmten Interpreter verwenden:

   ```powershell
   .\face-worker\setup.ps1 -Target 'D:\SmartXRayFace' -Python 'C:\Python312\python.exe'
   ```

   Das Skript erstellt die venv, installiert die gehashten Pakete, lädt und prüft die Modelle und startet den echten Worker mit einer leeren Anfrage. Der Smoke-Test verwendet `-I -B -u` und schreibt keine Bilddaten auf die Platte. Ein zweiter Lauf ist idempotent. Wenn eine vorhandene venv unvollständig ist oder eine nicht unterstützte Python-Version enthält, verweigert das Skript die Weiterverwendung und nennt das Verzeichnis; dieses Verzeichnis dann nach eigener Prüfung entfernen und neu einrichten.
3. **`SMARTXRAY_FACE_HOME` systemweit setzen.** In einer PowerShell mit Administratorrechten:

   ```powershell
   [Environment]::SetEnvironmentVariable('SMARTXRAY_FACE_HOME', 'C:\ProgramData\SmartXRay\face', 'Machine')
   ```

   Das Ziel muss absolut sein. Die Variable wird vom Jellyfin-Dienst erst nach einem Neustart übernommen. Den Dienstnamen mit `Get-Service *jellyfin*` ermitteln und ihn anschließend in der Dienstverwaltung oder per `Restart-Service` neu starten.
4. **Im Dashboard aktivieren** wie im Ubuntu-Abschnitt beschrieben. Bei einer Deinstallation/Neueinrichtung die Python-Umgebung und die Modelle außerhalb des Plugin-Ordners separat entfernen.

PowerShell 5.1 liest Skripte ohne BOM als ANSI. `setup.ps1` ist deshalb bewusst ASCII-only verfasst und verwendet ASCII-Umlaute in seinen Meldungen. Das Setup unter Git Bash mit `bash face-worker/setup.sh` funktioniert ebenfalls, ist aber nicht der empfohlene Windows-Weg; das Skript erkennt eine Windows-venv mit `Scripts/python.exe`. Bei der Verwendung von Git Bash muss `SMARTXRAY_FACE_HOME` trotzdem ein Windows-Pfad sein (`C:\...`), kein `/c/...`-Pfad.

## Porträts und Besetzung

- Als Besetzung gelten Jellyfin-Darsteller und Gaststars des Titels, bei Serienfolgen zusätzlich die Besetzung der Serie. Die Zuordnung erfolgt ausschließlich über diese lokalen Metadaten.
- Für jede Person wird zuerst ein optionaler lokaler Porträt-Cache geprüft: `<Jellyfin-DataPath>/smart-xray/portraits/<Personen-ID-32-Hex>.jpg`. Ist dort keine Datei vorhanden, wird Jellyfins lokales Personenbild (`PrimaryImagePath`) verwendet. Das ist der normale Weg, sofern Jellyfin die Personenbilder lokal vorhält.
- Ein optionales Porträt muss ein reguläres, nicht verlinktes Bild bis 8 MiB sein. Für den optionalen Cache wird der Dateiname `<32-hex>.jpg` verwendet; akzeptiert werden JPEG, PNG und WebP anhand des Dateiinhalts, unabhängig von der Endung. Die Person-ID ist die Jellyfin-Personen-ID ohne Bindestriche in Kleinbuchstaben. Beispiel für eine manuell ergänzte Datei (nur bei Bedarf, etwa für einen Testtitel mit einem eigenen Porträt):

  ```bash
  install -d -m 0755 /var/lib/jellyfin/data/smart-xray/portraits
  sudo install -m 0644 -o jellyfin -g jellyfin eigenes-portraet.jpg \
    /var/lib/jellyfin/data/smart-xray/portraits/<32-hex-personen-id>.jpg
  ```

  Diesen Cache nur mit vertrauenswürdigen, rechtmäßig nutzbaren Bildern befüllen. Das Plugin lädt keine Porträts aus dem Internet und schreibt keine Bild-URLs in die Datenbank. Besitzer und Rechte müssen dem Jellyfin-Dienst das Lesen erlauben. Wird ein Porträt geändert, erkennt der Worker die Änderung anhand von Größe und Änderungszeit; die Referenzvektoren werden dann neu gebildet. Ein Austausch bei laufendem Worker wird beim nächsten Bedarf wirksam.
- Der Worker akzeptiert ein Porträt nur, wenn genau **ein** Gesicht mit ausreichender Detektorzuverlässigkeit erkannt wird. Gruppenbilder und mehrdeutige Bilder werden verworfen. Teilen sich mehrere Rollen dasselbe Bild, wird dieses Bild nicht verwendet, weil ein Gesicht allein die Rolle nicht bestimmen kann.
- Pro Anfrage werden höchstens 32 eindeutige Porträts verwendet (die ersten geeigneten Kandidaten in der Jellyfin-Reihenfolge, aus maximal 64 Kandidaten). Bei sehr großen Ensembles können später gelistete Personen fehlen. Es werden keine neuen Schauspielerprofile angelegt und keine Porträts von Dritten gesucht.

## Bedienung und was im Player erscheint

1. Im Dashboard unter **Titel prüfen, Szenen importieren und Stimmen bearbeiten** einen Film oder eine Episode suchen und die gewünschte Fassung auswählen. Die Suche und Auswahl startet keine Analyse.
2. Im Bereich **Lokale Gesichtserkennung** eine Position in Sekunden eintragen und **Minute prüfen** wählen. Geprüft wird das halboffene 60-Sekunden-Fenster `floor(Position / 60000) * 60000` bis `min(Fensterbeginn + 60000, Laufzeit)`. HTTP **202** bedeutet vorgemerkt, **204** bedeutet, dass für dieses Fenster bereits ein gültiges Ergebnis vorliegt. **404** bedeutet, dass die Fassung nicht aufgelöst werden kann, **409**, dass die Gesichtserkennung für die aufgelöste Fassung nicht verfügbar ist (Einzelheiten siehe [Fehlerbehebung](#fehlerbehebung)).
3. Nach kurzer Zeit **Statistik aktualisieren**. **Geprüfte Zeitfenster** zählt abgeschlossene 60-Sekunden-Fenster, **Erkannte Auftritte** die darin gespeicherten Intervalle. Ein Fenster ohne Treffer wird mitgezählt, erhöht aber die Auftrittszahl nicht.
4. Im Webplayer an die Stelle springen und **X-Ray** öffnen. Für einen erkannten Auftritt erscheint **Geschätzt · Ähnlichkeit 0,xx**; der Tooltip nennt die Bildquelle (`Lokaler Gesichtsabgleich · Trickplay` oder `… · FFmpeg`). Der Wert ist ein Kosinuswert, keine Prozentangabe zur Erkennungssicherheit. Ohne verlässliche Zuordnung bleibt **Allgemeine Besetzung** sichtbar.
5. Bei einem vorhandenen Szeneneintrag mit Auftritten hat dieser Vorrang; die Gesichtserkennung wird für die Fassung nicht mehr ausgelöst. Eine importierte Zeitachse mit leerer Szenenliste kann mit den Schätzungen zusammengeführt werden. Ein späterer bestätigter Import mit Szenen entfernt die lokalen Gesichtsfenster der Fassung.

Auch die Wiedergabe kann ein Fenster auslösen: beim Wiedergabestart und bei Fortschrittsmeldungen einer nicht pausierten, nicht automatisierten Sitzung, sofern die Gesichtserkennung aktiv ist und die Bibliothek freigegeben ist. Das Panel muss dafür nicht geöffnet sein. Automatisierte Wiedergaben lösen keine Gesichtserkennung aus. Ein Panel-Abruf oder ein reiner Titellookup löst sie ebenfalls nicht aus.

### Wann wird welche Bildquelle verwendet?

- **Trickplay.** Vorhandene Jellyfin-Trickplay-Bilder werden immer zuerst geprüft. Der Dienst fordert keine Erzeugung an und ändert keine Trickplay-Einstellungen. Pro 60-Sekunden-Fenster werden bis zu 12 Kacheln gleichmäßig ausgewählt; der Zeitpunkt ist eine Näherung aus Kachelindex, Intervall und halbem Intervall. Es wird eine Auflösung nahe 480 Pixel Breite bevorzugt; bis zu drei brauchbare Auflösungen werden betrachtet. Veraltete oder unplausible Kacheln werden verworfen. Nicht dekodierbare Kacheln gelten als nicht verwertbar.
- **FFmpeg.** Nur wenn **Bei fehlenden Trickplay-Bildern FFmpeg verwenden** aktiv ist und weniger als zwei verwertbare Trickplay-Beobachtungen vorliegen, werden bis zu vier Einzelbilder aus der lokalen Datei geladen: ein Paar nahe der angefragten Position und ein Paar in der anderen Fensterhälfte, mit höchstens drei Sekunden Abstand innerhalb eines Paares. Das geschieht über bis zu vier FFmpeg-Aufrufe pro Lauf (jeweils ein Bild); bei einem fehlgeschlagenen Hardwareversuch kommt je Bild ein CPU-Versuch hinzu. Die Hardwarebeschleunigung aus den allgemeinen Einstellungen wird bei Bedarf versucht. Das FFmpeg-Budget (`ramMb`, Threads, aktive Zeit) und der Worker (`faceRamMb`) sind getrennte Einstellungen.
- **Live-Wiedergabe.** Bei aktiver Drosselung läuft ein Fenster während der Wiedergabe nur weiter, wenn genau ein Stream aktiv ist und dieser zur angefragten Datei gehört; außerdem höchstens einmal pro 60 Sekunden. Sonst verschiebt der Dienst das Fenster um fünf Sekunden. Während der Wiedergabe erhält der Worker einen Thread, der FFmpeg-Rückfall höchstens 30 % aktive Zeit. Außerhalb von Wiedergaben gelten `cpuThreads` und `dutyPercent`.
- **Warteschlange.** Pro Datei bleibt höchstens ein automatisch vorgemerktes Fenster. Ein Positionssprung merkt keine dazwischenliegenden Minuten vor. Eine manuelle Anfrage übernimmt ein automatisch vorgemerktes Fenster derselben Minute; umgekehrt bleibt ein manuelles Fenster bei späteren automatischen Ereignissen bestehen. Ein manuelles Fenster wird vor automatischen Fenstern bearbeitet. Fehler werden nach 30 und 60 Sekunden erneut versucht, danach wird das Fenster verworfen.

### Schwellwert und Ergebnisdauer

- **Mindestähnlichkeit (Kosinus)** liegt standardmäßig bei **0,55** und ist auf 0,50–0,85 begrenzt. Ein höherer Wert schränkt Treffer ein. Der Wert ist keine kalibrierte Wahrscheinlichkeit. Zusätzlich muss der Abstand zum zweitbesten Porträt mindestens 0,10 betragen, sofern mehrere Referenzen vorliegen; das ist fest im Worker hinterlegt.
- Ein einzelner Treffer genügt nicht. In der unmittelbar benachbarten Beobachtung desselben Fensters muss derselbe Schlüssel ebenfalls verwertbar sein, die Schwelle erreichen und 500 bis 12.000 ms entfernt liegen. Aus jeder bestätigten Beobachtung entsteht ein Auftritt von 2,5 Sekunden davor bis 2,5 Sekunden danach, begrenzt auf das Fenster und die Mittelpunkte zu den Nachbarn. So werden keine Auftritte über große ungesampelte Lücken extrapoliert; zwischen weit auseinanderliegenden Stichproben können sichtbare Lücken bleiben. Kurze Schnitte zwischen zwei Stichproben werden nicht erkannt.
- Ein Fenster mit mindestens einem Auftritt wird **30 Tage**, eines ohne Treffer **24 Stunden** nicht automatisch erneut vorgemerkt. Ein Administrator kann ein Fenster ohne Treffer mit **Minute prüfen** erneut vormerken. Änderungen an `faceThreshold` oder `faceFfmpeg` können ebenfalls eine erneute Prüfung auslösen. Ein unverändertes gültiges Ergebnis liefert bei erneutem manuellen Anfordern HTTP 204.
- **404** bedeutet, dass die Fassung nicht über Bibliotheksfreigabe und Katalog aufgelöst werden kann: etwa bei nicht freigegebener Bibliothek, deaktiviertem Plugin, ungültigen Einstellungen oder unbekannter ID. **409** bedeutet, dass die Fassung aufgelöst wurde, die Gesichtserkennung aber nicht verfügbar ist: Funktion nicht aktiviert, Einrichtung fehlt, keine Besetzung, kein lokales Porträt, Shortcut/keine lokale Datei oder vorhandene Zeitachse. **400** bedeutet eine Position außerhalb der Laufzeit. **401/403** entstehen durch fehlende Anmeldung oder fehlende Administratorrechte.

## Last, Datenschutz und Sicherheit

- **Lokale Verarbeitung.** Der Worker läuft als separater Prozess unter dem Jellyfin-Dienstkonto. Er wird als einzelner Verbraucher vom Hintergrunddienst gestartet, höchstens einmal gleichzeitig betrieben und nach 90 Sekunden Leerlauf beendet. Der Worker erhält lokale Dateipfade zu Porträts und Trickplay-Kacheln; optionale FFmpeg-Einzelbilder werden als Base64-Inhalt in der JSON-Anfrage über die Standardeingabe des Kindprozesses übergeben. Nichts davon geht über das Netzwerk. Der Worker erhält eine auf wenige Systemvariablen reduzierte Umgebung, läuft ohne Shell, mit `-I -B -u` und abgesenkter Prozesspriorität. Sein Fehlerausgabestrom wird verworfen und nicht protokolliert.
- **Keine Biometrie in der Datenbank.** Gesichtsmerkmale (128-dimensionale SFace-Vektoren) existieren nur im Arbeitsspeicher des Workers. Porträts und Videobilder werden weder dauerhaft gespeichert noch an die API, den Katalogdienst oder Dritte gesendet. In SQLite stehen nur Fensterstatus, Zeitpunkte, Besetzungsschlüssel, Kosinuswert und Quellenbezeichnung. Die SQLite-Datei und Sicherungen enthalten damit dennoch personenbezogene Rückschlüsse (wer wann zu sehen ist) und gehören in den geschützten Serverbereich. Die Modell-Hashes werden beim Worker-Start geprüft; der Worker liefert nur Schlüssel, Trefferwerte, Zeitpunkte und Verwertbarkeit zurück. Der Elternprozess validiert die Antwort.
- **Grenzen der Ressourcenkontrolle.** `faceRamMb` (256–2048 MiB, Standard 512) begrenzt das Budget des Workers und die Größe eines dekodierten Trickplay-Bogens. Der Prozess überwacht sich selbst und wird zusätzlich vom Elternprozess überwacht; bei Überschreitung oder Timeout wird der Prozessbaum beendet. Das sind weiche Grenzen für den Worker, keine Zusicherung für den gesamten Jellyfin-Prozess, Treiberspeicher oder VRAM. Modellinferenz läuft auf der CPU; die Hardwareoption betrifft nur den optionalen FFmpeg-Rückfall. Der Worker begrenzt die Zahl der Threads, die Gesichtszahl je Bild (höchstens acht) und die Referenzzahl; es gibt keine zusätzliche künstliche Pausenzeit innerhalb der Inferenz. Während der Wiedergabe wird deshalb ein Thread verwendet.
- **Netzwerk.** Zur Laufzeit baut die Gesichtserkennung keine Netzwerkverbindung auf. Nur das Einrichtungsskript lädt Modelle und Python-Pakete. Die üblichen Regeln für den Szenenkatalog und FFmpeg bleiben davon getrennt.
- **Rechte.** Die manuelle Anfrage ist Administratoren vorbehalten (`RequiresElevation`). Die Anzeige bleibt an die Jellyfin-Benutzerfreigabe und die Fassungsprüfung gebunden. Die optionale Porträt- und Charakterbildablage darf nur von vertrauenswürdigen Betreibern beschrieben werden. Aus Porträts oder Metadaten werden keine URLs geöffnet.
- **Modelllizenzen.** Die Modelle werden nicht mit dem Plugin weitergegeben. Beim Betrieb gelten die Bedingungen der Modelldateien. Eine kommerzielle oder öffentliche Nutzung sollte der Betreiber selbst rechtlich prüfen; die Angabe in dieser Doku ersetzt keine Rechtsberatung.

## Fehlerbehebung

| Befund | Mögliche Ursache und Maßnahme |
|---|---|
| **Gesichtserkennung: Einrichtung fehlt** | `SMARTXRAY_FACE_HOME` fehlt im Dienst oder zeigt auf das falsche Ziel; Jellyfin nach dem Setzen neu starten. Mit `systemctl show jellyfin -p Environment` prüfen. Im Ziel müssen `venv/bin/python` (Windows: `venv\Scripts\python.exe`), `models/` mit beiden Dateien und das vom Plugin mitgelieferte `face-worker/worker.py` vorhanden sein. Die Verwaltung prüft nur das Vorhandensein; die Initialisierung prüft der Worker. `faceReady` ist keine Erfolgsgarantie für einen Lauf. |
| **Einrichtung fehlt trotz Dateien** | Der Dienstbenutzer darf `venv/` oder `models/` nicht lesen/ausführen, das Ziel ist ein relativer oder leerer Pfad, oder der Server wurde nicht neu gestartet. Prüfungen aus dem Ubuntu-Abschnitt wiederholen. Unter Windows braucht der Dienst eine Maschinen-Systemvariable und einen Neustart. |
| **404 bei „Minute prüfen“** | Die Fassung ist für den angemeldeten Benutzer nicht auflösbar: Bibliothek nicht freigegeben, Plugin deaktiviert, Einstellungen ungültig, Fassung entfernt oder fehlende Rechte. Bibliotheksfreigabe und Einstellungen prüfen. |
| **409 bei „Minute prüfen“** | Die Fassung wurde aufgelöst, aber die Gesichtserkennung ist nicht verfügbar: Funktion nicht aktiviert oder nicht eingerichtet, Besetzung leer, kein lokales Porträt, Fassung ist ein Shortcut oder keine lokale Datei, oder es gibt bereits Szenen. Bei vorhandenen Szenen ist 409 gewollt: Der Import hat Vorrang. |
| **202, aber keine Treffer** | Der Worker konnte keine ausreichend bestätigten Treffer erzielen. Bei fehlenden oder unlesbaren Trickplay-Bildern die Option **Bei fehlenden Trickplay-Bildern FFmpeg verwenden** aktivieren oder in Jellyfin Trickplay erzeugen. Porträtqualität, Schwelle, Bildausschnitt und Abstand der Stichproben prüfen. Ein geprüftes Fenster ohne Treffer ist kein Fehler und erscheint in der Statistik. |
| **Worker startet nicht / Einrichtung wurde als vorhanden gemeldet** | Auf dem Server den Smoke-Test ausführen: `printf '%s\n' '{"portraits":[],"frames":[],"threshold":0.55,"margin":0.1}' \| /opt/smart-xray/face/venv/bin/python -I -B -u /pfad/plugin/face-worker/worker.py --models /opt/smart-xray/face/models --threads 1 --memory-mb 512`. Erwartet wird `{"ok":true,...}`. Fehler treten meist bei falscher Architektur, fehlenden Systembibliotheken für OpenCV, falschem Python oder Modell-Hash auf. Das Plugin protokolliert absichtlich nur die Fehlerart (`Smart X-Ray face window failed`), nicht den Worker-Inhalt oder lokale Pfade. |
| **OpenCV-Modul oder venv fehlt** | Auf Ubuntu `python3-venv` installieren und das Setup erneut ausführen. Prüfen, ob der `python3`-Interpreter unterstützt wird (3.10–3.14) und zur Architektur der Pakete passt. Das Skript nutzt ausschließlich Binärpakete mit Hashes; es wird nichts aus Quellen gebaut. |
| **Modell-Download schlägt fehl** | Internetzugang, Proxy oder GitHub-LFS-Medienhost prüfen. Die `raw.githubusercontent.com`-URLs sind ungeeignet (LFS-Zeiger). Alternativ den manuellen Download mit den genannten SHA-256-Werten verwenden. |
| **Speicher-/Zeitbudget überschritten** | `faceRamMb` erhöhen oder weniger speicherhungrige Trickplay-Auflösungen/Titel wählen; während der Wiedergabe ist der Worker absichtlich sparsamer. Parallel laufende Analyseaufträge und Streams berücksichtigen. Bei anhaltenden Timeouts Jellyfin-Log auf die Fehlerart prüfen, nicht auf Worker-Details. |
| **Falsche oder fehlende Zuordnung** | Die Funktion erkennt nur bereits geführte Darsteller mit geeignetem lokalen Porträt. Prüfen, ob das Porträt genau ein Gesicht enthält, ob die Person der richtigen Rolle zugeordnet ist und ob die Schwelle zu streng ist. Bei Trickplay können abweichende Bildausschnitte, Untertitel, Logos, Masken und große Zeitabstände die Trefferquote senken. Der Kosinuswert ist keine Prozentangabe. |
| **Neue Porträtdatei wird nicht verwendet** | Die Person muss in der Jellyfin-Besetzung der Fassung geführt sein und eine gültige Personen-ID haben; die Datei muss unter `<Jellyfin-DataPath>/smart-xray/portraits/<32-hex>.jpg` liegen, regulär und lesbar sein. Bei geändertem Bild Größe/Änderungszeit berücksichtigen. Nur bei vorhandener Jellyfin-Besetzung und nach Neustart ggf. Statistik aktualisieren. |

## Deaktivieren, aktualisieren und zurückbauen

- **Vorübergehend aus:** In der Verwaltung **Lokale Gesichtserkennung aktivieren** abwählen und speichern (bei Bedarf zuvor die Bibliotheksfreigabe prüfen). Vorgemerkte Fenster werden verworfen; abgeschlossene Ergebnisse bleiben gespeichert, werden aber ohne aktive Funktion nicht ausgeliefert. Ein erneutes Aktivieren kann sie wieder anzeigen.
- **Worker dauerhaft entfernen:** Zuerst die Funktion im Dashboard ausschalten und Jellyfin stoppen. Danach das Einrichtungsziel (standardmäßig `/opt/smart-xray/face`) entfernen und `SMARTXRAY_FACE_HOME` aus der Dienstkonfiguration nehmen. Der Plugin-Ordner kann anschließend wie in [INSTALL.md](../INSTALL.md) beschrieben entfernt werden. Gespeicherte Schätzungen in der SQLite-Datenbank bleiben wie andere lokale Daten bestehen; für eine vollständige Löschung die Datei bzw. das Datenverzeichnis nach einer Sicherung entfernen. Die Modell- und Python-Lizenzen gelten unabhängig davon.
- **Aktualisieren:** Neues Plugin-Archiv installieren, das Setup-Skript erneut ausführen (Modelle werden anhand ihrer Hashes geprüft, Python-Pakete erneut installiert) und Jellyfin neu starten. Die Datenbankmigration ergänzt `face_windows` additiv; vorhandene Zeitachsen und Korrekturen bleiben erhalten. Bei einem Konflikt mit einem alten Plugin-Ordner nur eine Kopie derselben Plugin-ID belassen.

## Nachweis und Grenzen dieser Lieferung

- Die Einrichtungsskripte wurden am 28.12.2026 unter Windows x64 mit CPython 3.12.14 in frischen Zielverzeichnissen getestet: venv-Erstellung, Installation der gehashten Pakete, Modell-Downloads von den gepinnten LFS-Medien-URLs, Größen- und SHA-256-Prüfung, Worker-Smoke-Test und ein idempotenter zweiter Lauf; `setup.sh` zusätzlich unter Git Bash. Ein vorhandenes Modell, das durch einen 131-Byte-LFS-Zeiger ersetzt wurde, lehnten beide Skripte ab. Ein nativer Ubuntu-Lauf der Skripte steht aus.
- .NET-Regressionstests prüfen unter anderem Warteschlange, Deduplizierung, Cache-Fristen, Generationenschutz, Schwellenwerttrennung, Import-Vorrang, Evidenzbildung und Stichprobenwahl.
- Python-Tests prüfen Protokollgrenzen, Speicherkontrolle, ablehnende Hash-/Pfadprüfung und die echte Modellinferenz mit lokalen Testbildern (andere Ansicht, kein Gesicht, falsche Person, Gruppenporträt).
- Der Integrationstest mit Jellyfin 12.4 unter Windows nutzt synthetische Testmedien, Testporträts und die echten Modelle. Er prüft unter anderem die Auslösung durch Wiedergabe, den FFmpeg-Rückfall, den Trickplay-Vorrang ohne FFmpeg, die Wiedererkennung einer Serienfolge mit Serienbesetzung, Import-Vorrang und Rechteprüfung. Ein nativer Ubuntu-Lauf, ein GPU-Lauf der Gesichtserkennung und eine kalibrierte Genauigkeitsmessung mit kommerziellen Filmen/Serien stehen aus. Die technische Funktion ist damit belegt, nicht die Trefferquote für reale Inhalte.
- Es werden bewusst keine unbekannten Gesichter geclustert, keine Namen aus dem Bild gelesen, keine Rollen aus einem Porträt geraten, keine Sprache aus dem Gesicht abgeleitet und keine Zeitachse über unsichere Lücken extrapoliert.

## Kurzer manueller Test

```bash
# 1. Worker direkt prüfen (nach der Einrichtung)
printf '%s\n' '{"portraits":[],"frames":[],"threshold":0.55,"margin":0.1}' | \
  /opt/smart-xray/face/venv/bin/python -I -B -u \
  "/var/lib/jellyfin/plugins/Smart X-Ray_0.3.0.0/face-worker/worker.py" \
  --models /opt/smart-xray/face/models --threads 1 --memory-mb 512

# 2. Nach Aktivierung im Dashboard ein Fenster anfragen (Token und Basis-URL anpassen)
curl -sS -o /dev/null -w '%{http_code}\n' -X POST \
  -H 'Authorization: MediaBrowser Client="Test", Device="Test", DeviceId="test", Version="1", Token="<token>"' \
  'http://127.0.0.1:8096/SmartXRay/Items/<itemId>/Faces?positionMs=87000'
```

Die Antwort des Workers erwartet `{"ok":true,"referenceCount":0,"frames":[]}`. Die HTTP-Antwort auf die Anfrage ist 202 (vorgemerkt), 204 (bereits geprüft) oder ein Fehlercode gemäß Tabelle. Für die Durchführung des Python-Tests im Quellarchiv siehe [README](../README.md#build-und-tests).
