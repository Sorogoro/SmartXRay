[English](Analyse.en.md) · **Deutsch** · [Zur Startseite](../README.de.md)

# Schnittfassungen lokal abgleichen

Smart X-Ray kann **bereits belegte Auftritte** einer Referenzfassung auf andere Dateien desselben Werks übertragen. Dafür vergleicht es kurze Bildsignaturen des gesamten Bildausschnitts. Bei unklarer Zuordnung bleibt die Lücke in der Zeitachse bestehen. Die Oberfläche zeigt dort die allgemeine Besetzung. Aus Bildähnlichkeit allein lassen sich weder ein Schauspieler noch eine Sprachrolle bestimmen.

Dieses Dokument beschreibt den Bildabgleich zwischen Schnittfassungen. Die lokale Gesichtserkennung ist ein getrenntes Verfahren für Fassungen ohne Szenendaten: Sie ordnet Gesichter bereits belegter Besetzungsporträts zu und erzeugt Schätzungen für das jeweilige 60-Sekunden-Fenster. Einrichtung und Grenzen stehen in [Gesichter.md](Gesichter.md).

Für den Abgleich muss die lokale Analyse im Dashboard aktiviert sein. Die zentrale API ist optional. Ein eigener Import für genau die vorliegende Datei funktioniert auch ohne Analyse. Bei fremden Fassungen mit zufällig gleicher Laufzeit im Import ausdrücklich `"requireSync": true` setzen. Angaben aus der zentralen Schnittstelle erfordern immer einen Abgleich. Bei abweichenden Laufzeiten über 250 ms fordert ihn der Import ebenfalls an.

## Referenz vorbereiten

Als Grundlage dient eine geprüfte Zeitachse im Format `smart-xray/1` für die **Referenzdatei**. Vor dem Anreichern müssen Rollen, Auftrittszeiten in Millisekunden und Schnittfassung zu dieser Datei passen. Der lokale Helfer im Quellpaket benötigt das .NET-SDK aus `global.json` sowie `ffmpeg` und `ffprobe` aus demselben Verzeichnis. Beispiel im Projektverzeichnis unter Ubuntu

```bash
dotnet restore tools/anchors --locked-mode
dotnet run --no-restore -c Release --project tools/anchors -- \
  /usr/lib/jellyfin-ffmpeg/ffmpeg /media/Referenz.mkv \
  eingabe.json referenz-mit-ankern.json
```

Der Helfer liest die Laufzeit aus dem Mediencontainer, prüft die Abweichung und erzeugt die Anker abschnittsweise für genau diese Datei. Die Ausgabe ersetzt das Feld `anchors`. Eine bestehende Ausgabedatei wird abgelehnt. Alle übrigen Felder bleiben inhaltlich erhalten. Die vollständige Strukturprüfung samt Medien-ID erfolgt beim Plugin-Import. Ein erfolgreicher Selbstvergleich bestätigt lediglich, dass die Bildfolge unterscheidbar ist. Er prüft die inhaltliche Richtigkeit der Rollen nicht.

Ein Anker hat beispielsweise die Form `{"atMs":15000,"hash":"ffc0ff03e03cce66"}`. Das Array muss aufsteigende, eindeutige Zeiten kleiner als `durationMs` enthalten. Zulässig sind höchstens 20.000 Anker bei insgesamt maximal 4 MiB JSON. Die Referenz mit `requireSync` als Administrator beim Zieltitel importieren oder als `Film.smartxray.json` neben `Film.mkv` ablegen. Das Plugin kann eine bereits im gleichen Bibliotheksordner importierte Zeitachse mit passender externer Medienkennung und Ankern auch als lokale Referenz verwenden.

## Auswertung

1. Der Hintergrunddienst arbeitet in Abschnitten von 60 Sekunden. Nach jedem Abschnitt speichert er die Bildsignaturen und die nächste Position in SQLite. Nach einem Abbruch kann der letzte angefangene Abschnitt erneut anfallen.
2. Der Sampler prüft vorhandene Jellyfin-Trickplay-Kacheln. Er bevorzugt die kleinste passende Auflösung und verwirft veraltete oder unplausible Daten. Er lädt höchstens eine dekodierte Kachel dauerhaft in den Arbeitsspeicher. Er fordert keine neue Trickplay-Erzeugung an.
3. Ohne brauchbare Kacheln wertet FFmpeg vorrangig Schlüsselbilder aus. Bei Lücken ab 18 Sekunden sucht der Sampler zusätzlich in der Mitte der Lücke nach einem Einzelbild, höchstens dreimal pro Abschnitt. Die Zeitwerte stammen aus FFmpegs Ausgabestatistik. [FFmpeg dokumentiert die Zeitstempel](https://ffmpeg.org/ffmpeg.html#stats_005fenc_005fpre) und [das Überspringen von Bildern](https://ffmpeg.org/ffmpeg-all.html#Codec-Options).
4. Jedes Bild wird auf 9 × 8 Grauwerte skaliert. Für jede Zeile liefert der Vergleich zweier benachbarter Pixel ein Bit. Ist der rechte Wert größer, wird eine Eins gesetzt. Die 64 Bits laufen zeilenweise von links oben ab dem höchstwertigen Bit. Die Darstellung verwendet 16 Hexziffern. Bilder mit sehr schwachen Kontrasten scheiden aus. Üblich sind zehn Sekunden Abstand. Bei größeren Bildwechseln ab 16 verschiedenen Bits sind Abstände bis hinunter zu zwei Sekunden möglich.
5. Zwei Anker zählen nur, wenn beide einander als jeweils besten Treffer wählen. Die Hamming-Distanz darf höchstens vier betragen. Der zweitbeste Kandidat muss mindestens drei weitere Bitfehler aufweisen. Wiederholte Einstellungen und Rückblenden können dadurch absichtlich unberücksichtigt bleiben.
6. Mindestens drei konsistente Paare über mindestens acht Sekunden bilden ein Intervall. Auf der Referenzseite dürfen die Paare höchstens 30 Sekunden auseinanderliegen. Der lineare Zeitfaktor muss zwischen 0,95 und 1,05 liegen. Vorherige Anker dürfen nach einer Erweiterung maximal 250 ms von der neuen Geraden abweichen. Damit können sich Versätze vor und nach einem Einspieler unterscheiden. Die Projektion schneidet Auftritte auf belegte Intervalle zu. Es gibt keine Extrapolation in Intro oder Abspann.

Die Vertrauenszahl eines Intervalls ist ein heuristischer Wert von 0,98 abzüglich 0,03 pro abweichendem Bit beim schlechtesten akzeptierten Treffer. Der kleinere Wert aus Referenz und Intervall bestimmt die Anzeige. Diese Zahl ist keine empirisch gemessene Trefferwahrscheinlichkeit. Abweichender Bildausschnitt, andere Schlüsselbilder, schwarze Balken, Senderlogos, statische Animationen und neue Montagen können die Abdeckung reduzieren. Kurze Schnitte zwischen zwei Ankern können unentdeckt bleiben.

## Last und Datenschutz

Die Analyse arbeitet lokal und startet FFmpeg ohne Shell mit einer Liste erlaubter Mediencontainer. Die einzige zugelassene Eingabe ist eine lokale Datei. Die Bildsignaturen sind keine Gesichtsprofile. Sie verbleiben in der lokalen Datenbank oder der ausdrücklich erzeugten JSON-Datei. Ein Server lädt weder eigene Anker noch Bilder hoch.

Für die Hintergrundarbeit sind die Decoder- und Filterthreads einstellbar. Der Sampler begrenzt die Einzelallokation von FFmpeg und prüft während längerer Aufrufe etwa alle 100 ms den residenten Speicher des Kindprozesses. Er bricht bei Überschreitung ab. Kurzzeitige Spitzen, Treiberspeicher, VRAM und der Jellyfin-Hauptprozess fallen außerhalb dieser weichen Grenze. Jeder gestartete FFmpeg-Aufruf hat ein Zeitlimit von 60 Sekunden. Die Standardpause nach einem Aufruf beträgt zwei Drittel seiner Laufzeit. Dies ergibt etwa 60 Prozent aktive Zeit je Aufruf. Es ist keine feste CPU-Quote.

Unter Linux wählt die Hardwareoption für den GPU-Index 0 zunächst VAAPI über `/dev/dri/renderD128`, wenn das Gerät vorhanden ist. Andernfalls versucht sie CUDA mit diesem Index. Weitere Indizes erhöhen die jeweilige Gerätenummer. Ein gescheiterter Hardwareaufruf wird auf der CPU wiederholt. Gerätezugriff und Codec-Unterstützung hängen vom Server ab. Es gibt keine GPU-Prozent- oder VRAM-Garantie. [FFmpeg erläutert die Geräteauswahl und Grenzen](https://ffmpeg.org/ffmpeg.html#Advanced-Video-options). Bei aktiver Stream-Drosselung verschiebt der Dienst den nächsten Abschnitt, solange ein Stream läuft.

Die Angaben zu Threads, Speichergrenze, Pausen und GPU in diesem Abschnitt betreffen den Bildabgleich. Die Gesichtserkennung hat eigene Grenzen: Sie nutzt bevorzugt vorhandene Trickplay-Bilder und startet FFmpeg nur bei ausdrücklich aktivierter Option und zu wenigen verwertbaren Vorschauen. Der optionale Python-Worker hat ein eigenes Speicher- und Zeitbudget. Einzelheiten stehen in [Gesichter.md](Gesichter.md) und [Architektur](Architektur.md#lokale-gesichtserkennung).

## Abgrenzung zur Gesichtserkennung

Bildanker und Gesichtserkennung beantworten verschiedene Fragen und werden getrennt gesteuert. Der Bildabgleich vergleicht Signaturen des gesamten Bildausschnitts, um bekannte Auftrittszeiten zwischen Fassungen zu übertragen. Er erzeugt keine Personenidentität und benötigt eine Referenz mit Ankern. Die optionale Gesichtserkennung nutzt Referenzbilder der Jellyfin-Besetzung (standardmäßig lokale Jellyfin-Porträts und der Altbestand, dazu optional Admin-Uploads und – nur bei ausdrücklicher schriftlicher Sondervereinbarung mit TMDB außerhalb der Standard-API-Bedingungen – TMDB-Referenzen; die Software prüft die Vereinbarung nicht) und sucht in einem angeforderten Film- oder Episodenfenster nach deren Wiedererkennung. Sie ist auch ohne Referenz und ohne externen Katalog nutzbar, liefert aber nur Schätzungen für bereits bekannte Besetzung und keine Identität unbekannter Personen.

Gesichtsergebnisse werden nicht als Anker gespeichert, nicht in `timelines` übernommen und nicht auf andere Schnittfassungen übertragen; sie dienen ausschließlich der Anzeige. Umgekehrt fließen Bildanker nicht in die Gesichtserkennung ein. Für den Bildabgleich bleibt `requireSync` unverändert erforderlich, auch wenn die Gesichtserkennung aktiv ist. Eine Zeitachse mit Auftritten hat Vorrang vor Gesichtsergebnissen.

Die optionale [TMDB-Anzeige](TMDB.md) ist ebenfalls kein Bestandteil des Bildabgleichs. Sie liefert nur Besetzung und Porträts, keine Szenen, keine Auftrittszeiten, keine Bildanker und keine Gesichtsreferenzen. Weder ihr Erscheinen noch ihre Abwesenheit verändert die hier beschriebene Synchronisation oder die Anforderungen an `requireSync`. Die optionale TMDB-**Gesichtsreferenzquelle** ist ein davon getrennter Weg (nur bei ausdrücklicher schriftlicher Sondervereinbarung außerhalb der Standard-API-Bedingungen, Einstellung, Umgebungs-Selbstauskunft und Schlüssel; siehe [Gesichter.md](Gesichter.md) und [TMDB.md](TMDB.md)) und ebenfalls kein Bestandteil des Bildabgleichs.

## Integrationstest

Die Einstellung „Aktive FFmpeg-Zeit“ verändert die Pausen zwischen den Aufrufen für CPU und GPU. Bei 100 Prozent entfällt die künstliche Pause. Bei 10 Prozent beträgt sie das Neunfache der Aufrufdauer. Die Stream-Drosselung kann weiterhin ganze Abschnitte verschieben.

```bash
X_RAY_FFMPEG=/usr/lib/jellyfin-ffmpeg/ffmpeg \
  dotnet test tests -c Release --filter FullyQualifiedName~AnalysisTests
```

Der optionale FFmpeg-Test erzeugt selbst 40 Sekunden geometrische Muster, eine zweite Fassung mit drei Sekunden Vorspann und verdoppelter Auflösung sowie ein JPEG-Raster. Er prüft, dass die 20. Sekunde auf Sekunde 23 fällt, auch mit einer unlesbaren Videodatei und nutzbaren Trickplay-Bildern. Die Jellyfin-Manager sind im Test simuliert. Weitere Prüfungen betreffen Mehrdeutigkeit, Unterbrechung, Zeitfenster und Schnittwechsel. Die Prüfung deckt keine echte GPU oder Filmgenauigkeit ab.

Die Abnahme der Gesichtserkennung mit lokalen Testmedien, Porträts und Modellen ist in [Gesichter.md](Gesichter.md) beschrieben.
