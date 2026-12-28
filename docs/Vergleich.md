[English](Vergleich.en.md) · **Deutsch** · [Zur Startseite](../README.de.md)

# Vergleich mit Jellyfin X-Ray

**Die wesentliche Einsparung entsteht, wenn eine belastbare Zuordnung schon vorliegt.** Im Versuch konnte das bestehende X-Ray eine gespeicherte Zeitachse schnell aufbauen. Smart X-Ray muss nach erfolgreichem Import für Positionsabfragen keine Bilder dekodieren. Für den selteneren Fall eines nötigen Bildabgleichs zeigt die zweite Tabelle die Kosten der jeweiligen Bildaufbereitung. Die [SQLite- und Importmessungen für Smart X-Ray](Benchmarks.md) ergänzen die Werte hier.

## Wie gemessen wurde

- Die [Messanwendung](../benchmarks/Upstream/Program.cs) bindet Originalklassen aus [jobinlawrance/jellyfin-xray, Commit 10faf6c](https://github.com/jobinlawrance/jellyfin-xray/tree/10faf6c87192189620ccaa2fff72ac4cd1fecdea) ein. Für `ResultStore` stellen minimale Testobjekte lediglich die Pfade und die Item-ID bereit. Es werden echte Dateien geschrieben und gelesen. Messungen ohne HTTP, Jellyfin-Prozess, Benutzerprüfung, externe Metadaten oder Browser.
- System mit AMD Ryzen 7 9850X3D, acht vom Prozess sichtbaren logischen CPUs, Windows x64 Build 26300, SDK 10.0.405, .NET 10.0.16, Release. Die Werte stammen aus einem laufenden Desktop-System. Für den Zielserver unter Ubuntu sind eigene Messungen nötig.
- Je Phase ein Aufwärmdurchlauf, anschließend `n` Wiederholungen in einer Schleife. Drei unabhängige Messreihen mit neuen Prozessen. Die Tabellen nennen je Phase die Reihe mit der mittleren Laufzeit und deren CPU-Werte. Die Spanne umfasst die drei Reihenmittel. [Rohdaten als CSV](../benchmarks/Upstream/results.csv)
- `Stopwatch` misst die verstrichene Zeit. `Process.TotalProcessorTime` misst die CPU-Zeit aller Threads des .NET-Prozesses einschließlich Laufzeit, JIT und Garbage Collection. 100 % entsprechen einem dauerhaft beschäftigten logischen Kern. Kleine Werte schwanken durch die Zeitauflösung. **Die Video-Laufzeit umfasst FFmpeg und FFprobe. Deren CPU-Zeit ist in der CPU-Spalte nicht enthalten.**

## Vorhandenes X-Ray-Ergebnis und synthetische Auswertung

Das Testdokument enthält zehn Personen und 240 lückenlose Intervalle à 30 Sekunden, entsprechend zwei Stunden. In Intervall `j` ist einzig Person `j % 10` eingetragen. Die Positionsfolge lautet `(i × 73) % 7200 + 0,5` Sekunden für `i = 0 … 9999`. Der zugehörige Ein-Byte-Platzhalter testet den Dateiabgleich und wird nie dekodiert.

| Operation im bisherigen X-Ray | n | Zeit je Operation | Spanne | CPU-Zeit | CPU |
|---|---:|---:|---:|---:|---:|
| JSON laden und gesamte Zeitachse aufbauen | 1.000 | 1,989 ms | 1,60–2,03 ms | 2,359 ms | 118,6 % |
| 10.000 Positionen in einer bereits geladenen Zeitachse nachschlagen | 100 | 3,999 ms | 2,44–4,05 ms | 5,625 ms | 140,7 % |
| 3.600 synthetische RGB-Bilder aufbereiten und in Szenen einteilen | 3 | 290,28 ms | 285,98–291,01 ms | 286,46 ms | 98,7 % |
| 3.600 bereits vorliegende synthetische Vektoren gruppieren und beschriften | 3 | 382,49 ms | 376,12–390,84 ms | 369,79 ms | 96,7 % |

Die erste Zeile verwendet `ResultStore.LoadAsync` und `Timeline.Build` bei warmer Zusammenfassung und Schwelle 0,4. Die zweite bildet die lineare Suche des Webclients in C# nach. Ein Vergleich mit 10.000 einzelnen Datenbank- oder HTTP-Anfragen wäre irreführend. Im Browser wird die Zeitachse eines Titels üblicherweise einmal geladen.

**Speicher und Zuordnung.** Die JSON-Datei benötigt 20.728 Byte (SHA-256 `4aaa0bd78c45eb74d1a1eed845cf90f8bdf3493ddc6b81e0566cadcce22d6beb`). Sie enthält weder Gesichtsmerkmale noch Vorschaubilder. Verzeichnis- und Dateisystem-Overhead, Modelle und Fortschrittsdateien sind ausgeschlossen. Alle 10.000 Positionen stimmen mit der Vorgabe überein. Das prüft die zeitliche Zuordnung im Testdokument.

In den letzten beiden Zeilen werden vorbereitete, einfarbige Bilder mit 320 × 180 Pixeln und exakt unterscheidbare künstliche 512-dimensionale Vektoren verwendet. `FrameLook` und `SceneDetector` liefern alle 240 erwarteten Szenen exakt. `FaceClusterer` und `CastLabeller` ordnen alle 3.600 Testvektoren den richtigen zehn Gruppen zu. Die Eingaben wurden bewusst eindeutig konstruiert. Die Zeiten erfassen einzelne Verarbeitungsstufen. Sie enthalten keine Gesichtserkennung und lassen keine Aussage über deren reale Genauigkeit zu.

## Gleiches Video, unterschiedliche Bildaufbereitung

65 Sekunden synthetisches H.264-Testbild mit 320 × 240 Pixeln, 24 Bildern/s und maximal 60 Bildern zwischen Schlüsselbildern. Eingesetzt wurde FFmpeg 8.1.3-Jellyfin mit Softwaredekodierung und einem Decoderthread. Smart X-Ray erhält die Laufzeit aus dem Versuch, verwendet 256 MiB Speicherbudget und hat für diese Messung keine künstlichen Wartezeiten.

| Arbeit pro Clip | n | Zeit | Spanne | CPU-Zeit .NET | CPU .NET |
|---|---:|---:|---:|---:|---:|
| X-Ray mit VideoInfo, Wahl der Stichprobe, RGB und FrameLook | 30 | 110,98 ms | 109,83–126,14 ms | 39,06 ms | 35,2 % |
| X-Ray bei bekannter Bildgröße und vorgewähltem Schlüsselbildmodus | 30 | 48,52 ms | 45,25–51,87 ms | 11,46 ms | 23,6 % |
| Smart X-Ray mit FrameProbe.VideoAsync | 30 | 43,68 ms | 43,24–43,86 ms | 7,81 ms | 17,9 % |

X-Ray erstellt 26 detaillierte Bildbeschreibungen. Smart X-Ray behält acht Kandidaten für Zeitanker aus verkleinerten Graustufenbildern. Ein großer Teil des Unterschieds zur ersten Zeile entfällt bei Verzicht auf zwei FFprobe-Aufrufe. Bei einem so kurzen Clip wiegt der Prozessstart besonders schwer. Keine dieser Messungen umfasst den späteren Abgleich mit Referenzdaten, eine Modellinferenz oder die tatsächliche Identifikation von Darstellern. Eine Hochrechnung auf eine ganze Bibliothek wäre daher unzulässig.

## Reproduktion unter Ubuntu

Vorausgesetzt sind Git, .NET SDK 10.0.405 und Jellyfin-FFmpeg mit FFprobe. Die Kommandos laufen im Wurzelverzeichnis des Smart-X-Ray-Quellpakets. Der Benchmark ist vom Plugin-Build getrennt. Er kompiliert ausgewählte GPL-Quelldateien des angegebenen Commits. Die Git-Arbeitskopie und alle generierten Daten bleiben im neu angelegten Testverzeichnis.

```bash
set -eu
d=$(mktemp -d)
rev=10faf6c87192189620ccaa2fff72ac4cd1fecdea
git init -q "$d/upstream"
git -C "$d/upstream" fetch --depth 1 https://github.com/jobinlawrance/jellyfin-xray.git "$rev"
git -C "$d/upstream" checkout --detach FETCH_HEAD
test "$(git -C "$d/upstream" rev-parse HEAD)" = "$rev"
dotnet build benchmarks/Upstream -c Release -p:XRayRoot="$d/upstream" \
  -p:RestoreLockedMode=true --artifacts-path "$d/build"
app="$d/build/bin/Upstream/release/Upstream.dll"
ff=/usr/lib/jellyfin-ffmpeg
"$ff/ffmpeg" -hide_banner -loglevel error -f lavfi -i testsrc2=s=320x240:r=24:d=65 \
  -threads 1 -c:v libx264 -g 60 -pix_fmt yuv420p "$d/clip.mp4"
for run in 1 2 3
do
  dotnet "$app" --video "$d/clip.mp4" "$ff/ffmpeg" "$ff/ffprobe"
  dotnet "$app" "$d/data-$run"
done
printf 'Testdateien in %s\n' "$d"
```

Zum alleinigen Erzeugen des Imports genügt nach dem Build `FIXTURE_ONLY=1 dotnet "$app" "$d/fixture"`. Jedes Zielverzeichnis muss neu sein. Die Parameter erzeugen eine deterministische `movie.xray.json` und den passenden Medienplatzhalter.

Für einen belastbaren Vergleich realer Erkennung ist ein lokal freigegebener Satz annotierter Titel in mehreren Schnittfassungen und Sprachen nötig. Pro Variante dieselben Zeitpunkte abfragen, bestätigte und unbekannte Namen getrennt zählen, Precision, Recall und Anteil mit Szenendaten berichten. Allgemeine Besetzung zählt als Enthaltung. CPU von Server und Kindprozessen zusammen erfassen, GPU-Zeit gesondert messen. Kaltstart ohne Daten, erster Import und Wiederholung mit warmem Cache sind getrennte Versuche. Ein vollständiger Test mit lizenzierten Gesichtsmodellen und realen Filmen steht aus.
