# Smart X-Ray 0.2.0

Server-Plugin für **Jellyfin 12.4.0** mit optionaler Integration in Jellyfin Web. Smart X-Ray zeigt belegte Auftritte aus bereits vorhandenen Szenendaten und kann für Filme und Serienfolgen **ohne Szenendaten** die vorhandene Besetzung lokal per Gesichtserkennung zuordnen. Es läuft vollständig lokal und startet keinen Vollscan. Der optionale Szenenkatalog ist als eigenständig betreibbarer Dienst enthalten. Es gibt keinen mitgelieferten Bestand kommerzieller Filmzeitachsen.

**[Installation unter Ubuntu](INSTALL.md)** · **[Gesichtserkennung einrichten](docs/Gesichter.md)** · **[Webplayer](docs/Web.md)** · **[Beispieldaten](examples/Film.smartxray.json)**

### Was Smart X-Ray kann

- Jellyfin-Besetzung, Serienrollen und Gaststars mit lokalen Szenen zusammenführen. Import von `smart-xray/1` oder passenden X-Ray-v1-Dokumenten. Dateiaustausch erkennen und den SQLite-Cache erneuern.
- **Lokale Gesichtserkennung ohne Szenendaten.** Für Filme und Serienfolgen ohne gespeicherte Szenenzeitachse vergleicht der Server die in Jellyfin vorhandene Besetzung mit vorhandenen Jellyfin-Trickplay-Bildern. Nur wenn die Trickplay-Vorschauen fehlen oder nicht ausreichen und die Option ausdrücklich aktiviert ist, werden einzelne Bilder mit Jellyfin-FFmpeg nachgeladen. Analysiert wird ausschließlich ein angefordertes 60-Sekunden-Fenster, ausgelöst durch eine Administratoranfrage oder die Wiedergabe; es gibt keinen Bibliotheksscan und keine nachträgliche Massenanalyse. Gesichtsmerkmale bleiben im Arbeitsspeicher des lokalen Hilfsprogramms. Einzelheiten und Einrichtung: [Gesichtserkennung](docs/Gesichter.md).
- Verwandte Fassungen über verfügbare Bildanker, Trickplay und gezielte FFmpeg-Stichproben abgleichen. Nur ausreichend bestätigte Abschnitte übernehmen. Ohne belastbare Daten bleibt die Anzeige „Allgemeine Besetzung“.
- Charakterbilder und belegte Original- sowie Synchronstimmen passend zur Audiospur anzeigen. Manuelle Sprachkorrekturen bleiben lokal. Keine Sprecherableitung aus einer Übersetzung.
- Eine X-Ray-Schaltfläche und ein Panel im Webplayer bereitstellen. Die Schaltfläche erfordert eine zusätzliche Skripteinbindung. Die Verwaltungsseite ist in der DLL enthalten.
- Optional eine eigene HTTPS-Quelle mit serverseitigem Token abfragen. Das Plugin sendet keine Bilder, Tonspuren oder biometrischen Profile. Bildanalyse, Gesichtserkennung und Katalog sind anfangs ausgeschaltet.

**Grenzen.** Die Gesichtserkennung ordnet nur Personen zu, die bereits in der Jellyfin-Besetzung geführt werden und für die ein lokales Porträt vorliegt. Sie identifiziert keine unbekannten Personen aus einem Film und lernt keine neuen Darsteller an. Ähnlichkeitswerte sind Kosinuswerte und keine kalibrierten Trefferwahrscheinlichkeiten; abweichende Bildausschnitte, Masken, Trickplay-Abstände und fehlende Porträts begrenzen die Abdeckung. Für fremde Schnittfassungen ist weiterhin ein geprüfter Import oder belegte Vergleichsdaten nötig. Das Plugin ist kein Ersatz für einen Anbieter von Szenen- oder Synchronrechten. Es installiert keine Modelle oder Client-Code auf nativen Drittanbieter-Geräten.

### Dokumentation

| Ziel | Unterlagen |
|---|---|
| Bestehendes Plugin und Lizenz prüfen | [Quellanalyse von jellyfin-xray](docs/Bestand.md) |
| Ablauf, Datenbank, Cache und Datenschutz verstehen | [Technische Architektur](docs/Architektur.md) |
| Eine Zeitachse importieren oder einen Client anbinden | [REST-API und JSON-Vertrag](docs/API.md) |
| Andere Schnittfassungen unterstützen | [Bildabgleich und Referenzwerkzeug](docs/Analyse.md) |
| Lokale Gesichtserkennung installieren und betreiben | [Gesichter, Modelle, Last und Grenzen](docs/Gesichter.md) |
| Zentralen Dienst bereitstellen | [Katalog, Tokens und Betrieb](docs/Dienst.md) |
| Client-Unterstützung prüfen | [Jellyfin Web und native Clients](docs/Web.md) |
| Laufzeit, CPU, Zuordnung und Speicher einordnen | [Messwerte](docs/Benchmarks.md) und [Vergleich mit Originalquellen](docs/Vergleich.md) |

### Build aus dem Quellarchiv

Benötigt werden .NET SDK 10.0.405 und für die optionalen Videotests Jellyfin-FFmpeg mit FFprobe. Die Abhängigkeiten sind in den NuGet-Lockdateien fixiert. Der normale Build kompiliert keinen Upstream-Code. Unter Ubuntu im Stammverzeichnis `bash build.sh` ausführen. Die folgenden Einzelbefehle funktionieren auch ohne Bash. Für einen erneuten Packlauf einen unbenutzten Ausgabeordner wählen.

```bash
dotnet restore SmartXRay.slnx -m:1 --configfile NuGet.Config --locked-mode
dotnet build SmartXRay.slnx -m:1 --no-restore -c Release
dotnet test tests -c Release --no-build -m:1
dotnet tools/package/bin/Release/net10.0/Package.dll artifacts
```

Das Paketwerkzeug setzt feste Archivzeiten, Dateirechte und Sortierung und gibt SHA-256-Prüfsummen aus. Die Plugin-DLL ist plattformneutral. Sie verwendet die zum Server gehörenden Versionen von Jellyfin.Controller und Microsoft.Data.Sqlite. Das Installationsarchiv enthält zusätzlich das Webplayer-Skript, den Python-Worker und die Einrichtungsskripte für Linux und Windows. Die Python-Umgebung und die Modelle werden auf dem Server getrennt eingerichtet und sind nicht Teil des Archivs. Nur das Installationsarchiv gehört auf den Server. Quellarchiv, Testabhängigkeiten und der Katalogdienst gehören außerhalb des Plugin-Verzeichnisses abgelegt.

### Prüfungen

**Lokal ausgeführt** unter Windows x64 mit SDK 10.0.405, Jellyfin Server 12.4.0, Jellyfin Web 12.4, FFmpeg 8.1.3, Node 24 und Edge 159. Der .NET-Testlauf umfasst 36 Tests einschließlich Videoproben, gescheiterter Hardwareinitialisierung mit CPU-Fallback, Trickplay-Auflösung und Gesichtserkennungslogik. Die neun Python-Tests prüfen Protokollgrenzen, Speicherbudget und die echte Modellinferenz mit lokalen Testbildern; ein Integrationstest prüft die Auslösung durch Wiedergabe, den FFmpeg-Fallback, den Import-Vorrang sowie die Rechteprüfung mit dem echten Jellyfin-Server. Die zwölf DOM-Tests prüfen unter anderem die Gesichtserkennungs-Einstellungen und die Anzeige geschätzter Treffer. Trickplay-Vorrang und Serienfolge werden im Integrationstest gesondert geprüft. [Adminansicht](docs/admin.png) · [Szenenanzeige](docs/player.png) · [Allgemeine Besetzung](docs/gap.png)

Ein nativer Ubuntu-Lauf, ein echter beschleunigter GPU-Decoder und die Genauigkeit bei kommerziellen Filmen wurden nicht geprüft. Die Gesichtserkennung wurde nur mit synthetischen Testmedien und lokalen Testporträts geprüft; Aussagen zu Präzision oder Recall realer Film- und Serieninhalte sind damit nicht verbunden. Die synthetische Messung mit 10.000 Fassungen testet die Speicherung, keine komplette Jellyfin-Installation dieser Größe.

Weitere Tests aus dem Stammverzeichnis nach dem Release-Build

```bash
export X_RAY_FFMPEG=/usr/lib/jellyfin-ffmpeg/ffmpeg
dotnet test tests -c Release --no-build -m:1
node service/test.mjs
npm --prefix webtests ci --ignore-scripts
npm --prefix webtests test

# Lokaler Python-Worker; Modelle und Testbilder werden nicht mitgeliefert.
SXR_FACE_FIXTURES=/pfad/zu/face-test /pfad/zu/face-test/venv/bin/python \
  -m unittest discover -s face-worker -p 'test_worker.py' -v

# Isolierter Server mit eigener Testdatenbank und dynamischem Loopback-Port.
node integration/jellyfin.mjs /usr/lib/jellyfin/bin/jellyfin "$X_RAY_FFMPEG" \
  src/bin/Release/net10.0/Jellyfin.Plugin.SmartXRay.dll

# Optional mit Gesichtserkennung und echter Weboberfläche.
SXR_FACE_FIXTURES=/pfad/zu/face-test \
SXR_WEB_DIR=/usr/share/jellyfin/web SXR_BROWSER_PATH=/usr/bin/chromium \
  node integration/jellyfin.mjs /usr/lib/jellyfin/bin/jellyfin "$X_RAY_FFMPEG" \
  src/bin/Release/net10.0/Jellyfin.Plugin.SmartXRay.dll
```

Die Programmpfade können je nach Distribution abweichen. Den Test als normalen Benutzer mit einer separaten Jellyfin-Programmdatei ausführen. Der Test startet eine eigene Instanz, erzeugt ein zufälliges Testpasswort und arbeitet nur mit einem neu angelegten Serververzeichnis. Über `SXR_PLUGIN_DIR` lässt sich zusätzlich der entpackte Installationsordner mit der DLL und allen Begleitdateien testen. Beim optionalen Webtest wird eine Kopie des Webverzeichnisses angepasst. Logs, temporäre Datenbank und Bildschirmaufnahmen verbleiben im ausgegebenen Testverzeichnis. Für den FFmpeg-Test muss `X_RAY_FFMPEG` auf eine lokale ausführbare Datei zeigen. Ohne die Variable wird genau dieser Test übersprungen. `SXR_FACE_FIXTURES` verweist auf einen lokalen Ordner mit `venv`, `models`, `david1.jpg` und `david2.jpg`; ohne diese Variable laufen die Gesichtsteile des Integrationstests nicht.

### Lizenz und Herkunft

GPL-3.0-only, siehe [LICENSE](LICENSE). Smart X-Ray ist eine eigenständige Implementierung. Die [Quellanalyse](docs/Bestand.md) nennt die Projekte und den untersuchten Commit. Der getrennte Benchmark kompiliert bei Bedarf Originalquellen aus einem zusätzlich ausgecheckten GPL-Projekt. Dessen Binärdatei, fremde Modelle und Medien werden nicht mitgeliefert. Zum Plugin-Archiv gehört das gleichzeitig ausgegebene Quellarchiv derselben Version. Bei Weitergabe des Plugins den zugehörigen Quelltext und die Lizenz mit bereitstellen. Die fiktive Beispieldatei ist als CC0-1.0 gekennzeichnet. Die Rechte an Medien, Metadaten, Bildern und einzelnen Datensätzen sind gesondert zu prüfen. Die optionalen Gesichtsmodelle werden vom Einrichtungsskript aus dem OpenCV Zoo geladen und unterliegen eigenen Lizenzen (YuNet: MIT, SFace: Apache-2.0); sie sind nicht Bestandteil der Smart-X-Ray-Archive.
