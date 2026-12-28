# Messwerte für Smart X-Ray 0.3.0.0

**Bei einer vorhandenen Zeitachse bleiben FFmpeg und Gesichtserkennung aus.** Der wichtigste Leistungsgewinn ist die ausgelassene Arbeit. Die bisherigen Messungen belegen keine allgemeine Beschleunigung der Erkennung. Die Vergleichsprogramme führen unterschiedliche Arbeitsschritte aus und testen die Zuordnung mit bekannten Daten.

Die Messungen in diesem Dokument wurden ohne Modellinferenz, ohne die seit 0.2.0 optionale lokale Gesichtserkennung und ohne die seit 0.3.0.0 optionale TMDB-Anzeige erhoben. Sie beschreiben Anzeige, Speicherung und Bildanker-Aufbereitung, nicht die Gesichtserkennung oder TMDB-Anfragen. Eine Messung von CPU-Zeit, Arbeitsspeicher, Latenz oder Genauigkeit dieser Funktionen liegt nicht vor.

## Vergleich am gleichen Datensatz

Zwei Stunden, zehn erfundene Personen, 240 Intervalle mit jeweils einem belegten Auftritt. Die Eingabedatei stammt aus dem echten `ResultStore` des früheren Plugins. Testumgebung Windows x64, Ryzen 7 9850X3D, acht für den Prozess sichtbare logische CPUs, .NET 10.0.16, Release. Drei getrennte Prozesse je Messreihe. Angegeben ist die Messreihe mit der mittleren Laufzeit für den jeweiligen Schritt und deren CPU-Wert. CPU entspricht der Summe der Prozess-CPU-Zeit geteilt durch die verstrichene Zeit. 100 % entsprechen einem durchgängig belegten logischen Kern. Laufzeitdienste und Garbage Collection können weitere Kerne nutzen.

| Test | Bisheriges X-Ray | Smart X-Ray |
|---|---:|---:|
| JSON lesen und Zeitansicht erzeugen, ohne SQLite-Schreibvorgang, 1.000 Durchläufe | 1,989 ms · 118,6 % CPU | 0,998 ms · 104,8 % CPU |
| 10.000 Positionen in fertiger Ansicht, 100 Durchläufe | 3,999 ms · 140,7 % CPU | 4,094 ms · 141,2 % CPU |
| Korrekte Testpositionen | 10.000 / 10.000 | 10.000 / 10.000 |
| Speicherung eines Titels | 20.728 B JSON | 61.440 B SQLite einschließlich Schema, Indizes und Metadaten |
| Bildaufbereitung eines 65-s-Testclips, 30 Durchläufe | 110,98 ms inkl. FFprobe oder 48,52 ms bei bekannter Bildgröße | 43,68 ms bei bekannter Laufzeit |
| CPU des .NET-Prozesses beim Videotest | 35,2 % oder 23,6 % | 17,9 % |

Der bisherige Client sucht linear in vorbereiteten Daten. Die Smart-X-Ray-Messung konstruiert pro Position zusätzlich das Anzeigeobjekt mit Sprachauswahl und prüft die korrekte Identität. Die CPU-Messung des Videotests schließt Kindprozesse aus. Die Plugins erzeugen verschiedene Zwischenergebnisse, nämlich 26 Bildbeschreibungen bzw. acht Ankerkandidaten. Die Einstellungen des Tests verzichten auf künstliche Pausen. Details und exakte Reproduktion stehen im [Vergleich mit dem Originalcode](Vergleich.md).

Der Test misst weder Netzwerklatenz noch Jellyfin-Rechteprüfung, Browserdarstellung, Modellinferenz oder die tatsächliche Identität einer Person. Alle Zuordnungen sind in der Testdatei vorgegeben. Die 100 % sind ein Konsistenztest für Zeitintervalle. Eine Genauigkeit für echte Filme, unbekannte Schnittfassungen oder Sprachrollen lässt sich daraus nicht ableiten.

## Lokale Gesichtserkennung

Für die Gesichtserkennung gibt es in diesem Dokument keine Messwerte. Die obigen Zahlen und die Speichermessung unten enthalten weder das Starten des Python-Workers noch Gesichtserkennung, Merkmalsextraktion oder die optionale FFmpeg-Stichprobe. Sie belegen daher keine Laufzeit, CPU- oder Speicherauslastung dieser Funktion.

Die Funktion ist implementiert und wird in technischen Tests unter Windows mit synthetischen Testmedien geprüft. Diese Tests belegen die Verdrahtung, weder eine Trefferquote an realen Filmen noch einen nativen Ubuntu-Lauf oder einen Hardwarebeschleunigungslauf der FFmpeg-Stichprobe. Für eine belastbare Einordnung wären getrennte Messungen mit und ohne vorhandene Trickplay-Bilder, mit leerem und warmem Cache sowie während aktiver Wiedergabe nötig. Zu erfassen wären die tatsächlich genutzte Bildquelle, Fensterdauer, CPU-Zeit und Arbeitsspeicher des gesamten Prozessbaums, die Zahl der erkannten Auftritte und eine an annotierten Titeln gemessene Präzision und Trefferquote. Der Kosinuswert der Porträtähnlichkeit ist keine kalibrierte Trefferwahrscheinlichkeit.

## TMDB-Anzeige

Auch für die optionale TMDB-Anzeige gibt es in diesem Dokument keine Messwerte. Die obigen Zahlen und die Speichermessung enthalten keine TMDB-Anfragen, keine Netzwerklatenz, keine TMDB-Porträts und keinen `tmdb_cache`. Die 30 TMDB-Tests prüfen die Implementierung mit einem Fake-HTTP-Handler; ein Last- oder Latenztest gegen die echte TMDB-API ist nicht Teil der Messungen. Zu erfassen wären bei einer späteren Messung unter anderem die Zahl der externen Credits- und Bildanfragen je geöffnetem Titel, die Antwortzeiten und Fehlerraten einschließlich Backoff, die Größe von `tmdb_cache` und Porträtordner sowie die zusätzliche Zeit, um die ein normaler Worker-Job durch einen TMDB-Abruf später fertig wird. TMDB-Inhalte dürfen laut API-Bedingungen höchstens sechs Monate gespeichert werden; die harte Cache-Grenze beträgt 180 Tage. [TMDB.md](TMDB.md)

## SQLite bei großen Beständen

Das [Messprogramm](../benchmarks/Smart/Program.cs) legt die Einträge ausdrücklich an. Im normalen Serverbetrieb geschieht das nur für angeforderte Titel. Für jede Datei werden zehn kurze Besetzungsdatensätze gespeichert. Das erste Medium und jedes zehnte weitere Medium erhalten die oben genannte vollständige Zeitachse. Der Datenbankumfang gilt nach dem Schließen der Verbindung, ohne aktives Journal und ohne separate Bilddateien.

| Erfasste Fassungen | Zeitachsen | SQLite | Anlegen je zusätzlicher Fassung | Import je zusätzlicher Zeitachse |
|---:|---:|---:|---:|---:|
| 1.500 | 151 | 5.316.608 B · 5,07 MiB | 0,429 ms · 36,4 % CPU | 1,407 ms · 66,6 % CPU |
| 10.000 | 1.001 | 35.086.336 B · 33,46 MiB | 0,433 ms · 13,6 % CPU | 1,505 ms · 36,6 % CPU |

Die zweite Stufe ergänzt 8.500 Fassungen und 850 Zeitachsen. Die Importdauer umfasst Dateilesen, Prüfung, Erzeugung der Zeitansicht, Serialisierung und SQLite-Transaktion für den schon bekannten Titel. Der Cachetest mit einer Million Wiederholungen am letzten Titel lag in beiden Stufen bei etwa 0,19 µs je Aufruf im selben Prozess. Dabei wird immer derselbe Zeitpunkt im bereits geladenen Eintrag abgefragt. Für 10.000 wechselnde Positionen inklusive Zugriff auf den Speicher-Cache ergaben sich 3,608 ms pro Serie. Schwankungen der Laufzeitoptimierung erklären, warum Einzelreihen trotz zusätzlicher Arbeit kürzer ausfallen können. Diese Zahlen sind keine API-Antwortzeiten. Ein Kaltstart mit gleichzeitigen Clients oder eine Sammlung ausschließlich mit Zeitachsen wird andere Werte ergeben.

Die Bestandsmessung erzeugt ausschließlich `media`- und `timelines`-Einträge; `face_windows` und `tmdb_cache` werden nicht befüllt. Der Speicherbedarf gespeicherter Gesichtsergebnisse, des TMDB-Caches und der TMDB-Porträts sowie die Kosten ihrer Abfrage sind darin nicht enthalten.

Rohdaten für Smart X-Ray liegen in [Durchlauf 1](../benchmarks/Smart/run1.csv), [Durchlauf 2](../benchmarks/Smart/run2.csv) und [Durchlauf 3](../benchmarks/Smart/run3.csv). Die ursprünglichen Vergleichsdaten stehen in [results.csv](../benchmarks/Upstream/results.csv).

## Reproduktion

Im Stammverzeichnis der Quellen zunächst wie in [Vergleich.md](Vergleich.md#reproduktion-unter-ubuntu) das Originalprojekt und die Testdaten erzeugen. Danach im selben Terminal mit der dort gesetzten Variable `d` ausführen.

```bash
dotnet restore benchmarks/Smart --locked-mode
dotnet build benchmarks/Smart -c Release --no-restore
for run in 1 2 3
do
  dotnet benchmarks/Smart/bin/Release/net10.0/Smart.dll \
    "$d/data-1/movie.xray.json" "$d/smart-$run" | tee "$d/smart-$run.csv"
done
```

Ein nativer Ubuntu-Vergleich mit manuell annotierten, rechtmäßig verfügbaren Filmen und eingeschalteter Modellinferenz des bisherigen Plugins steht aus. Für diese Prüfung gesondert Anteil abgedeckter Zeit, Präzision, Recall und falsche Treffer pro Schnittfassung und Tonspur erfassen. CPU und Speicher des gesamten Prozessbaums einschließlich FFmpeg und GPU-Worker messen. Den Fall ohne Referenz als Enthaltung ausweisen.
