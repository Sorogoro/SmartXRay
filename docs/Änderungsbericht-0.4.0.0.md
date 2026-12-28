# Änderungsbericht Smart X-Ray 0.4.0.0

**Version:** 0.4.0.0 (Basis 0.3.0.0) · **Stand:** 28.12.2026

Dieser Bericht beschreibt, warum 0.4.0.0 entstanden ist, was sich gegenüber 0.3.0.0 ändert, welche Rechte- und Herkunftsgrenzen gelten und wo die Grenzen der Lieferung liegen. Er ist eine technische und organisatorische Einordnung, **keine Rechtsberatung**. Die rechtliche Bewertung von Referenzbildern, TMDB-Nutzung und biometrischer Verarbeitung bleibt Aufgabe des Betreibers und gegebenenfalls qualifizierter Beratung.

## Kurzfassung

0.3.0.0 hat in zwölf geprüften 60-Sekunden-Fenstern keine Schauspieler erkannt. Die Ursachen lagen nicht in der Schwelle oder den Evidenzregeln, sondern in der zu schwachen Referenzbeschaffung: Jellyfin-Personenbilder wurden nur lokal gelesen, Schauspieler mit mehreren Credits für dieselbe Person wurden verworfen, der Worker nutzte nur ein Referenzbild pro Person, und zusätzliche Porträts wurden nicht als Referenz genutzt.

0.4.0.0 erweitert deshalb die Referenzseite:

- Jellyfin-Personenbilder werden bei Bedarf mit Jellyfins `ConvertImageToLocal` lokalisiert; der vorhandene Altbestand unter `<DataPath>/smart-xray/portraits/` wird beim ersten Bedarf als verwaltete Kopie übernommen. Die Originale bleiben unberührt.
- Pro Schauspieler können bis zu 8 Referenzbilder gespeichert und im Abgleich genutzt werden; pro Analyse sind bis zu 64 Referenzbilder von bis zu 64 Schauspielern zulässig. Die Verteilung erfolgt fair per Round-Robin.
- Der Worker bildet pro Schauspieler das Maximum seiner Referenzwerte und berechnet die Top-1-Marge von 0,10 zwischen Schauspielern. Schwelle (Standard 0,55) und Evidenzregeln (zwei bestätigende Beobachtungen im Abstand von 0,5–12 s, Mindestabstand 0,10) bleiben unverändert.
- Zusätzlich können Administratoren Referenzbilder mit ausdrücklicher Rechtebestätigung hochladen und verwalten.
- TMDB-Porträts können als weitere Referenzquelle genutzt werden – **standardmäßig aus** und nur, wenn zusätzlich die Serverumgebungsvariable `SMARTXRAY_TMDB_FACE_REFERENCES=1` gesetzt ist und der Betreiber eine ausdrückliche schriftliche TMDB-Freigabe für den biometrischen Abgleich bestätigt. Ohne beides gibt es keinen TMDB-Abruf für Gesichter; TMDB-Zusatzpersonen bleiben reine Anzeige.
- Für die TMDB-Nutzung werden das TMDB-Logo und der Pflichttext im Dashboard unter **Quellen und Lizenzen** sowie im Player bei TMDB-Inhalten angezeigt.

Bewusst **nicht** übernommen wurden die automatische TMDB-Zweifelsabfrage des Originals, GPU-/Cluster-Verarbeitung, die Übernahme fremder Daten oder Modelle und die Nutzung des TMDB-Anzeige-Caches als Referenz. Das Projekt bleibt GPL-3.0-only. Original-X-Ray diente als technische Inspirationsquelle; eine wörtliche Codeübernahme wurde in der Stichprobe nicht festgestellt.

## Ausgangslage und Ursachen

Die 0.3.0.0-Referenzbeschaffung hatte vier Schwächen:

1. **Nur lokale Porträts.** Jellyfin speichert Personenbilder häufig zunächst nur als Remote-Link. Der alte Code las nur `PrimaryImagePath`; ohne lokale Datei gab es keine Referenz.
2. **Verworfene Schauspieler mit mehreren Credits.** Die Kandidatenbildung verwarf Schauspieler, die mit mehr als einem Credit für dieselbe Personen-ID geführt wurden.
3. **Nur ein Referenzbild pro Schlüssel.** Zusätzliche Porträts einer Person wurden nicht genutzt, obwohl mehrere Ansichten die Trefferquote erhöhen können.
4. **Unsichtbare Rechte und Herkunft.** TMDB-Zusatzpersonen waren keine Gesichtskandidaten; Herkunft, Rechte und fehlende Referenzen waren in der Verwaltung nicht sichtbar.

Schwelle und Evidenzregeln waren nicht die Ursache und wurden nicht abgesenkt. Die zwölf Fenster aus 0.3.0.0 sind die dokumentierte Ausgangslage; eine erneute Genauigkeitsmessung an realen Filmen mit 0.4.0.0 liegt nicht vor.

## Änderungen im Einzelnen

### 1. Referenzquellen und Rechte

| Quelle | Standard | Freigabe/Voraussetzung | Rechtekennzeichnung | Ablauf | Ablage |
|---|---|---|---|---|---|
| `operator` (Admin-Upload) | möglich | `rightsConfirmed=true` bei jedem Upload; ohne Bestätigung kein Upload | `operator-confirmed` | kein Ablauf | `<DataPath>/smart-xray/references/` (Zufallsname) + Tabelle `face_references` |
| `tmdb` | **aus** | Einstellung `FaceTmdbReferences=true` **und** Umgebung `SMARTXRAY_TMDB_FACE_REFERENCES=1` **und** TMDB-Schlüssel; zusätzlich schriftliche TMDB-Freigabe des Betreibers (Selbstauskunft) | `tmdb-written-permission-attested` | 150 Tage, danach nicht mehr genutzt und bereinigt | derselbe Referenzspeicher, getrennt vom Anzeige-Cache |
| `jellyfin` (Jellyfin-Personenbild) | **an** | wird bei Bedarf mit `ConvertImageToLocal` lokalisiert; abschaltbar über `FaceJellyfinReferences` | `library-origin-unverified` | kein Ablauf | beim ersten Bedarf als verwaltete Kopie unter `references/`; Original in Jellyfin bleibt unberührt |
| `jellyfin-cache` (Altbestand) | **an** | `<DataPath>/smart-xray/portraits/<personGuidN>.jpg`, nur lesen | `library-origin-unverified` | kein Ablauf | beim ersten Bedarf als verwaltete Kopie unter `references/`; Original bleibt unberührt |

Die Quellen `jellyfin`/`jellyfin-cache` sind **nicht rechtegeklärt**: Jellyfin-Personenbilder und der Altbestand können aus fremden Quellen stammen, etwa aus einem Metadaten-Plugin oder von TMDB. Die Herkunft wird als „nicht verifiziert“ ausgewiesen; der Betreiber prüft die Rechte vor der Nutzung und kann die Quelle abschalten. Der Standard „an“ erhält das bisherige Verhalten von 0.3.0.0 und ist kein Unbedenklichkeitsnachweis.

### 2. Jellyfin-Porträts lokalisieren und Altbestand übernehmen

- Ist das Jellyfin-Personenbild noch nicht lokal, wird es über `ILibraryManager.ConvertImageToLocal` in den lokalen Jellyfin-Bildspeicher geholt und als Referenz übernommen. Das ist derselbe Mechanismus, den auch das Original verwendet.
- Der Altbestand `<DataPath>/smart-xray/portraits/<personGuidN>.jpg` (Personen-ID als 32 Hexzeichen) wird gelesen, aber nicht neu befüllt und nicht von Smart X-Ray gelöscht. Smart X-Ray legt davon eine verwaltete Kopie unter `<DataPath>/smart-xray/references/` an (Quelle `jellyfin-cache`, nicht über das Dashboard löschbar). Er ist mit nicht verifizierter Herkunft gekennzeichnet.
- **Einmalige Übernahme:** Jellyfin- und Altbestandsbilder werden nur übernommen, solange keine verwaltete Referenz derselben Quelle existiert. Spätere Änderungen an Quelle oder Altbestand werden in 0.4.0.0 nicht automatisch erkannt. Eine Aktualisierung erfordert das Entfernen der Zeile und der Kopie bei gestopptem Dienst; ein Dashboard-Knopf dafür existiert nicht.
- Akzeptiert werden reguläre, nicht verlinkte Dateien bis 8 MiB; JPEG, PNG und WebP werden am Dateiinhalt erkannt.

### 3. Mehrfache Referenzen pro Schauspieler

- Neue additive Tabelle `face_references` mit `id`, `identity`, `name`, `source`, `file_name`, `sha256`, `bytes`, `added`, `expires`, `rights`, `note`; Schema `PRAGMA user_version=4`.
- Höchstens **8 Referenzen pro Identität** – quellenübergreifend; Jellyfin-/Altbestandskopien zählen mit. Höchstens 8 MiB pro Bild, höchstens **64 Schauspieler** und **64 Referenzbilder** pro Analyse. Die Verteilung auf die Schauspieler erfolgt fair (Round-Robin, bis zu 8 Runden), damit nicht ein Schauspieler mit vielen Bildern alle anderen verdrängt. Weitere gespeicherte Referenzen bleiben für spätere Analysen erhalten.
- Gespeicherte Referenzen liegen unter `<DataPath>/smart-xray/references/` mit Zufallsdateinamen; geschrieben wird atomar. Antworten und Logs enthalten keine Pfade, keine Bildbytes und keine Schlüssel.
- Identitäten: `tmdb:<personId>` (bevorzugt, wenn die Jellyfin-Person eine gültige TMDB-ID hat), sonst `jf:<32hex>` (Jellyfin-Person), sonst `name:<32hex>` (stabiler Name-Hash). TMDB-Zusatzpersonen haben `tmdb:<personId>`.
- **Löschen** entfernt den Datensatz und die vom Plugin verwaltete Datei. `jellyfin`- und `jellyfin-cache`-Referenzen sind schreibgeschützt und werden nicht über die Referenzverwaltung gelöscht.
- Die Eignung eines Bilds (genau ein Gesicht ab Detektorwert 0,90) prüft erst der Worker. Ein gespeichertes Gruppenporträt wird im Dashboard nicht als unbrauchbar markiert, sondern beim Abgleich übersprungen.

### 4. Kandidaten und Worker

- Die lokale Besetzung wird nach Schauspieler gruppiert, nicht mehr wegen mehrerer Credits verworfen. Der erste Credit (Episodencredit vor Seriencredit) liefert den kanonischen Schlüssel; alle Credits bleiben für die Anzeige erhalten.
- Zusätzliche TMDB-Extras werden aus dem vorhandenen Anzeige-Cache übernommen, sofern sie nicht lokal vorhanden sind – **nur bei vollständiger TMDB-Referenzfreigabe** (Einstellung + Umgebungsfreigabe + Schlüssel) und nur, wenn die Anzeige-Credits bereits im Cache liegen. Ohne Freigabe bleiben TMDB-Extras reine Anzeige und gelangen nicht in den Gesichtserkennungspfad; lokale Jellyfin-Schauspieler mit TMDB-ID bleiben normale lokale Kandidaten. Die Extras erhalten den Schlüssel `tm-<personId>-<roleHash>` und erscheinen nur mit einem Gesichtstreffer in der Szene, nicht automatisch als anwesend.
- Der Worker akzeptiert bis zu 64 Referenzbilder von bis zu 64 Schauspielern, mehrere Bilder pro Schlüssel. Pro Schauspieler wird das Maximum seiner Referenzwerte gebildet; die Top-1-Marge von 0,10 wird zwischen Schauspielern, nicht zwischen Bildern desselben Schauspielers berechnet.
- Unverändert: Schwelle (Standard 0,55), zwei bestätigende Beobachtungen im Abstand von 0,5–12 s, Trickplay zuerst, FFmpeg nur als Fallback, max. 16 Frames, 45 s Zeitbudget, Speicher-/Thread-Grenzen, keine Persistenz von Bildern oder Einbettungsvektoren durch den Worker, keine Netzwerkzugriffe im Worker.

### 5. Anzeige

- `Store.FaceEstimates` löst lokale Schlüssel wie bisher auf importierte Schlüssel auf und akzeptiert zusätzlich TMDB-Extra-Schlüssel, sofern ein TMDB-Credit vorhanden ist.
- TMDB-Extras werden als geschätzte Treffer mit Bild und Attributionshinweis (`CharacterImageId="tmdb"`) markiert; importierte Metadaten bleiben unmarkiert. Allgemeine Besetzung, geschätzte Gesichtstreffer und bestätigte importierte Szenen bleiben getrennt.
- Kein Treffer ohne zwei bestätigende Beobachtungen; widersprüchliche oder fehlende Referenzen ergeben keinen Namen. Bei gesetzten Extras bleibt `tmdb=true`; die UI zeigt den TMDB-Hinweis (Logo, deutscher Hinweis, englischer Pflichttext).
- Referenzen allein belegen keine Anwesenheit. Ein Fenster ohne nutzbare Referenz oder mit ausschließlich ungeeigneten Referenzbildern läuft ohne Treffer durch und zählt als geprüft.

### 6. Verwaltung, API und Invalidierung

Neue Admin-Routen (alle mit Elevation):

| Route | Zweck |
|---|---|
| `GET /SmartXRay/Items/{itemId}/References` | Referenzstatus je Schauspieler: Quellen, Rechte, Ablauf, fehlende Gründe, Freigabe-/Schlüsselstatus |
| `POST /SmartXRay/References/{identity}` | Upload mit `rightsConfirmed=true`; Erfolg 204; 400/413/409/404 bei ungültig/Rechte fehlen, zu groß, Grenze, unbekannt |
| `DELETE /SmartXRay/References/{identity}/{id}` | Referenz löschen (204/404); nur `operator` und `tmdb` |
| `POST /SmartXRay/Items/{itemId}/References/Tmdb` | fehlende TMDB-Referenzen laden; ohne Freigabe 409 und garantiert ohne HTTP |
| `POST /SmartXRay/References/Reset` | alle Gesichtsfenster verwerfen (204) |
| `POST /SmartXRay/References/Tmdb/Delete` | alle TMDB-Referenzen samt Dateien löschen (200 `{deleted:n}`); im Dashboard als **Alle TMDB-Referenzen löschen** (ohne Freigabe nutzbar) für Lizenzwiderruf |

- `GET /SmartXRay/Admin` liefert zusätzlich `faceReferences: { tmdbPermitted, tmdbConfigured, maxPerActor }`; `POST /SmartXRay/Admin` speichert `faceJellyfinReferences` und `faceTmdbReferences`. `tmdbPermitted` meldet nur die Umgebungs-Selbstauskunft, `tmdbConfigured` den Schlüsselstatus; die vollständige Freigabe liegt nur vor, wenn zusätzlich die Einstellung aktiv ist.
- Bei aktiver TMDB-Anzeige aktualisiert `GET …/References` zuvor die Anzeige-Credits (`Tmdb.EnsureAsync`), damit TMDB-Zusatzpersonen als Kandidaten erscheinen. Bei ausgeschalteter TMDB-Anzeige bleiben nur lokale Jellyfin-Akteure Kandidaten; lokale TMDb-IDs können weiterhin Referenzen erhalten. TMDB-Referenzbilder werden dabei nie geladen.
- Nach erfolgreichem Upload, Löschen (einzeln oder als TMDB-Batch), TMDB-Abruf mit mindestens einem gespeicherten Bild oder geänderter Quellenfreigabe werden **alle** Gesichtsfenster – auch vorgemerkte und laufende – verworfen und Ansichten invalidiert, damit widerrufene Referenzen keine alten positiven Schätzungen stehen lassen. Die erstmalige automatische Übernahme von Jellyfin-/Altbestandsbildern verwirft nur abgeschlossene Fenster; vorgemerkte und laufende bleiben. Das Abschalten der Gesichtserkennung verwirft alle Gesichtsfenster; es bleiben keine alten Schätzungen erhalten, Referenzen und Einstellungen bleiben.
- Die Verwaltung zeigt Quellenstatus, Rechte, Ablauf, Fehlgründe und Warnungen; sie zeigt keine Serverpfade, Bildbytes oder Schlüssel. Ein `FaceTmdbReferences=true` ohne Umgebungsfreigabe bleibt wirkungslos und wird erklärt. Der Knopf **Gesichtsergebnisse verwerfen** verwirft alle Fenster, keine Referenzen und keine Einstellungen. Der Knopf **Alle TMDB-Referenzen löschen** entfernt ausschließlich TMDB-Referenzen samt Dateien und setzt alle Fenster zurück; er ist auch ohne Freigabe nutzbar (nur Titelauswahl nötig) und damit der Weg nach einem Lizenzwiderruf. Das Einzel-Löschen im Dashboard ist nur für als nutzbar gelistete Referenzen sichtbar.

### 7. TMDB-Referenzen nur mit Freigabe

- **Dreifache Sperre:** Einstellung `FaceTmdbReferences` (Default aus), Serverumgebung `SMARTXRAY_TMDB_FACE_REFERENCES=1` und vorhandener TMDB-Schlüssel. Fehlt eine Voraussetzung, bleibt die Quelle wirkungslos; es werden keine TMDB-Referenzbilder geladen und TMDB-Zusatzpersonen werden nicht zu Kandidaten.
- Der Abruf erfolgt nur auf ausdrückliche Admin-Anfrage (`POST …/References/Tmdb`) für Kandidaten mit TMDB-ID; je Aufruf höchstens **16** Kandidaten, je Person max. **6 Bilder** über `/person/{id}/images` und `h632`, **150 Tage** gültig, Rechte `tmdb-written-permission-attested`. Ein erneuter Aufruf setzt fort.
- Die TMDB-Referenzen liegen im selben Referenzspeicher wie Operator-Uploads, aber **getrennt** vom TMDB-Anzeige-Cache (`tmdb_cache`, `<DataPath>/smart-xray/tmdb/portraits/`). Der Anzeige-Cache wird **niemals** als Gesichtsreferenz gelesen; TMDB-Referenzen werden **niemals** als Anzeige-Porträt verwendet. Der Referenzabruf nutzt aus `tmdb_cache` nur die gemeinsame `__auth__`-Zeile (401/403-Sperre, 24 Stunden) und liest oder schreibt keine Anzeige-Credits und keinen Anzeige-Porträtstatus. Nur die gecachten Anzeige-Credits werden bei vollständigem Gate ohne HTTP für TMDB-Zusatzkandidaten herangezogen.
- Abgelaufene TMDB-Referenzen werden nicht verwendet und bei der nächsten Auflösung bereinigt; ein automatisches Nachladen gibt es nicht. Nach Entzug der Umgebungsfreigabe wirkt dieser erst beim Neustart; beim Start entfernt der Dienst abgeschlossene Fenster mit Treffern zu TMDB-Zusatzpersonen, lokal erkannte Treffer bleiben. Zusätzlich kann **Gesichtsergebnisse verwerfen** ausgeführt werden.
- Die TMDB-Anzeige bleibt unabhängig: Sie ist weiterhin eine reine Anzeige-Anreicherung; Anzeige-Porträts werden nicht zur Gesichtsreferenz.

### 8. Attribution und Branding

Die TMDB-API-Bedingungen (§3) verlangen das TMDB-Logo und den Pflichttext:

> This program uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.

Smart X-Ray zeigt das Logo und den Pflichttext im Dashboard unter **Quellen und Lizenzen**; bei TMDB-Inhalten im Player erscheinen Logo, der englische Pflichttext und der deutsche Hinweis „Besetzung und Bilder teilweise von TMDB. Nicht von TMDB unterstützt oder zertifiziert.“ Das Logo wird unverändert von den offiziellen [TMDB Logos & Attribution](https://www.themoviedb.org/about/logos-attribution) bezogen (Primary long im Dashboard, Alt short im Player), ist als SVG lokal eingebettet und nicht umgefärbt, verzerrt, gespiegelt oder gedreht. Es ist weniger prominent als die Smart-X-Ray-Kennzeichnung und verlinkt auf <https://www.themoviedb.org>. Einzelheiten und die abweichende FAQ-Formel stehen in [TMDB.md](TMDB.md#rechtliche-grenzen-und-attribution).

Die Attribution ist keine Freigabe durch TMDB und keine Aussage über die Rechte an einzelnen Porträts. Die Pflichten aus den TMDB-Bedingungen trägt der Betreiber.

## Bewusst nicht übernommen

- **Keine automatische TMDB-Zweifelsabfrage.** Original-X-Ray fragt TMDB während der Analyse automatisch nach weiteren Porträts, wenn Gesichter im Zweifel sind. Smart X-Ray fragt TMDB für Gesichter nur auf ausdrückliche Admin-Anfrage ab und nur, wenn die Freigabe bestätigt ist. Der Worker selbst hat keinen Netzwerkzugriff.
- **Keine GPU-/Cluster-Verarbeitung.** Smart X-Ray clustert keine Gesichter über den ganzen Film und nutzt keine ungarische Zuweisung; es arbeitet fensterbasiert mit einzelnen Beobachtungen und den bestehenden Evidenzregeln.
- **Keine fremden Daten oder Modelle.** Es wurden keine Zeitachsen, Porträtbestände, Benchmarkdaten oder Modelle des Originals übernommen. Smart X-Ray nutzt YuNet und SFace aus dem OpenCV Zoo; Original-X-Ray nutzt SCRFD/ArcFace aus dem InsightFace-Umfeld mit eigenen Lizenzbedingungen.
- **Kein TMDB-Anzeige-Cache als Referenz.** Die TMDB-Anzeige-Porträts (w185 unter `tmdb/portraits/`) und die TMDB-Credits aus `tmdb_cache` werden nicht als Gesichtsreferenz oder als Grundlage für Einbettungen verwendet. Für TMDB-Gesichtsreferenzen wird ein eigener Abruf in einem getrennten Speicher geführt. Anzeige-Credits dienen nur bei vollständigem Gate zur Kandidatenbildung.
- **Keine wörtliche Codeübernahme.** Siehe nächster Abschnitt.

## Original-X-Ray als technische Referenz

Untersucht wurde [jobinlawrance/jellyfin-xray](https://github.com/jobinlawrance/jellyfin-xray) auf Commit [`10faf6c87192189620ccaa2fff72ac4cd1fecdea`](https://github.com/jobinlawrance/jellyfin-xray/tree/10faf6c87192189620ccaa2fff72ac4cd1fecdea) (27.12.2026). Der Stand steht unter **GPL-3.0-only** (README: „Code and logo: GPL-3.0“; `Directory.Build.props`: `PackageLicenseExpression=GPL-3.0-only`).

Gelesen wurden insbesondere:

- [`src/Jellyfin.Plugin.XRay/Analysis/CastFinder.cs`](https://github.com/jobinlawrance/jellyfin-xray/blob/10faf6c87192189620ccaa2fff72ac4cd1fecdea/src/Jellyfin.Plugin.XRay/Analysis/CastFinder.cs): Besetzung aus Jellyfin (Serienregulars plus Gaststars der Folge), Personenbild per `ConvertImageToLocal` lokalisieren, ein Porträt pro Person.
- [`src/XRay.Core/Faces/TmdbPortraits.cs`](https://github.com/jobinlawrance/jellyfin-xray/blob/10faf6c87192189620ccaa2fff72ac4cd1fecdea/src/XRay.Core/Faces/TmdbPortraits.cs): höchstens 6 Porträts pro Person, `h632`, 150 Tage Aufbewahrung, TMDB-Schlüssel aus den Plugin-Einstellungen oder der TMDb-Plugin-XML (nicht der eingebaute Jellyfin-Schlüssel), Abbruch weiterer Abrufe nach Fehler in einem Lauf.
- [`src/XRay.Core/XRayPipeline.cs`](https://github.com/jobinlawrance/jellyfin-xray/blob/10faf6c87192189620ccaa2fff72ac4cd1fecdea/src/XRay.Core/XRayPipeline.cs) und [`src/XRay.Core/Labelling/CastLabeller.cs`](https://github.com/jobinlawrance/jellyfin-xray/blob/10faf6c87192189620ccaa2fff72ac4cd1fecdea/src/XRay.Core/Labelling/CastLabeller.cs): mehrere Einbettungen pro Person, automatische Zusatzporträts für zweifelhafte Cluster, Ähnlichkeits- und Likeness-Schwellen, Marge, ungarische Zuweisung.

**Was Smart X-Ray daraus gelernt hat (eigene Umsetzung):** Lokalisierung von Jellyfin-Bildern mit `ConvertImageToLocal`; mehrere Referenzbilder pro Person; Begrenzung der TMDB-Bilder und der Aufbewahrungsdauer; die Idee, Zweifelsfälle mit zusätzlichen Porträts zu behandeln (bei Smart X-Ray ausschließlich manuell und nur mit Freigabe).

**Was ausdrücklich anders ist:** Smart X-Ray clustert nicht über den ganzen Film, nutzt keine ungarische Zuweisung, keine GPU-/Cluster-Pipeline und keine automatischen TMDB-Abfragen. Der Worker arbeitet mit den bestehenden 60-Sekunden-Fenstern, der Schwelle 0,55 und den Evidenzregeln.

**GPL-3.0-Prüfung:** Smart X-Ray ist eine eigenständige Implementierung unter GPL-3.0-only. Eine Stichprobe (12-Token-Fenster, längste gemeinsame Tokenfolge, wortgleiche Zeilen) fand keine wörtlichen Übernahmen; Treffer beschränkten sich auf generische C#-Bausteine (Using-Direktiven, `catch`-Muster, Standardeigenschaften). Details und Methodik stehen im Rechtsbericht (`work/v040-legal/report.md`), der nicht Teil des Repos ist. Der Benchmark unter `benchmarks/Upstream/` bindet Originalquellen absichtlich per Pfad aus einem gesonderten Checkout ein; sein Binärprogramm ist nicht Teil des Plugin-Pakets und nicht des Quellarchivs. Wer diesen kombinierten Benchmark weitergibt, muss die GPL-Bedingungen (insbesondere §4–§6) beachten; das steht bereits in [Bestand.md](Bestand.md). Eine Veröffentlichung von Original-Code oder -Binärdateien im Plugin-Paket findet nicht statt.

**Namensnennung:** Original-X-Ray und der genannte Commit werden hier und in [Bestand.md](Bestand.md) als Inspirationsquelle genannt. Die Konzepte sind in eigenem Code umgesetzt; es besteht keine Abhängigkeit von Originalcode.

## Rechtsrahmen und offene Punkte

### TMDB

- Die [TMDB-API-Bedingungen](https://www.themoviedb.org/api-terms-of-use) (zuletzt aktualisiert 20.10.2023) verbieten in §1.C, die TMDB-APIs oder TMDB-Inhalte „in connection with, including for training, a machine learning (ML) or artificial intelligence (AI) based Application“ zu nutzen. §1.A stellt klar, dass TMDB sich die Nutzung für ML/KI vorbehält; §2.A nennt Training/Validierung von ML/KI als Beispiel für kommerzielle Nutzung, die einer gesonderten schriftlichen Vereinbarung bedarf.
- Die Klausel ist nicht auf Training beschränkt; auch die Inferenz mit TMDB-Bildern als Referenz für ein ML-Gesichtsmodell fällt nach dem Wortlaut darunter. Ein öffentlich dokumentiertes Verfahren für eine ML-Freigabe gibt es nicht; die Bedingungen nennen eine schriftliche Vereinbarung ausdrücklich nur für kommerzielle Nutzung. Deshalb verlangt Smart X-Ray für TMDB-Gesichtsreferenzen eine ausdrückliche schriftliche TMDB-Freigabe des Betreibers und setzt die Quelle standardmäßig aus. Auch TMDB-Zusatzpersonen aus Anzeige-Credits gelangen nur bei vollständigem Gate in den Gesichtspfad; die schriftliche Freigabe sollte diesen Umfang einschließen.
- **Die Umgebungsvariable ist eine Selbstauskunft, kein Nachweis.** Sie bestätigt technisch nur, dass der Betreiber die Freigabe behauptet. Der Betreiber muss die schriftliche Freigabe einholen und aufbewahren; das Plugin kann sie nicht prüfen.
- **Attribution:** §3 verlangt Logo und Pflichttext; die [FAQ](https://developer.themoviedb.org/docs/faq) verlangt die Attribution im „About“-/„Credits“-Bereich und nennt eine abweichende Kurzformel. Smart X-Ray verwendet den Terms-Wortlaut und zeigt Logo und Pflichttext im Dashboard und im Player.
- **Cache-Grenze:** TMDB-Inhalte dürfen höchstens sechs Monate gespeichert werden (§1.C). Smart X-Ray setzt 150 Tage für TMDB-Referenzen und 180 Tage für den Anzeige-Cache. Nach Kündigung des Lizenzvertrags verlangt §1.D die unverzügliche Löschung aller TMDB-Inhalte einschließlich Caches; das Plugin erkennt eine Kündigung nicht automatisch. Der Betreiber muss dann die Referenzen, den Anzeige-Cache und die zugehörigen Sicherungen löschen und den Schlüssel widerrufen.
- **Kommerzielle Nutzung:** §2.A verlangt eine gesonderte schriftliche Vereinbarung. Ob eine Nutzung kommerziell ist, muss der Betreiber prüfen.
- **Offene Punkte:** Auslegung von §1.C für Inferenz; Umfang und Form der schriftlichen Freigabe (inklusive TMDB-Credits als Kandidaten); Sicherungen können Inhalte über die Frist hinaus enthalten; keine automatische Kündigungserkennung.

### Jellyfin/Altbestand und Rechte an Bildern

- Jellyfin-Personenbilder und der Altbestand unter `smart-xray/portraits/` sind **nicht** verifiziert. Sie können von TMDB, aus einem Metadaten-Plugin oder aus anderen Quellen stammen; auch die Rechte an Fotografien, Agenturen und abgebildeten Personen sind gesondert zu prüfen.
- Selbst mit ausgeschalteter TMDB-Referenzquelle kann daher TMDB-Inhalt in den lokalen Abgleich gelangen, wenn Jellyfin-Bilder oder der Altbestand von TMDB stammen. Die TMDB-Anzeige (und ihre Porträts) ist von der Gesichtserkennung getrennt, aber diese Herkunftsfrage bleibt als Restrisiko. Die einmalig übernommenen Kopien unter `references/` werden mit den Originalen nicht automatisch aktualisiert; auch das ist eine Grenze.
- Wer keine Rechteklärung treffen kann, sollte `faceJellyfinReferences=false` setzen und nur eigene, rechtegeprüfte Operator-Uploads verwenden. Der Standard „an“ ist eine Verhaltenserhaltung, keine rechtliche Empfehlung.
- TMDB beansprucht nach eigener FAQ kein Eigentum an Bildern oder Daten; das ersetzt keine Prüfung der Rechte Dritter.

### Biometrie und DSGVO (offener Punkt)

- Gesichtsmerkmale zur eindeutigen Identifizierung sind regelmäßig besondere Kategorien personenbezogener Daten (Art. 9 DSGVO; Art. 4 Nr. 14). Die Verarbeitung von Gesichtsbildern und -merkmalen zum Gesichtsabgleich kann darunter fallen. Ob eine Ausnahme (z. B. ausdrückliche Einwilligung oder Privat-/Haushaltsausnahme nach Art. 2 Abs. 2 lit. c DSGVO) greift, hängt vom Einzelfall ab, insbesondere davon, ob der Betrieb rein privat/häuslich, geteilt oder kommerziell ist.
- Die Architektur reduziert das Risiko: Verarbeitung lokal, Einbettungen nur im Arbeitsspeicher des Workers, keine Persistenz von Einbettungen, keine Übertragung von Gesichtsbildern oder -daten an TMDB oder den Szenenkatalog. Referenzbilder werden dagegen als Dateien gespeichert und sind personenbezogene Daten. Das beseitigt die Einordnung als biometrische Verarbeitung nicht.
- **Betreiber-Verantwortung:** Der Betreiber ist für Rechtsgrundlage, Transparenz, Rechte der abgebildeten Personen, Löschung und Zugriffsschutz verantwortlich. Die Referenzbilder und die Datenbank mit den Gesichtsergebnissen gehören in den geschützten Serverbereich und in ein kontrolliertes Backup.
- Diese Einordnung ist **keine Rechtsberatung** und muss vor produktivem oder öffentlichem Betrieb rechtlich geprüft werden.

## Grenzen und nicht geprüfte Punkte

- Die Genauigkeit an realen kommerziellen Filmen und Serien ist nicht kalibriert gemessen. Tests belegen die technische Funktion mit Fixtures und synthetischen Bildern, nicht die Trefferquote. Die zwölf Fenster aus 0.3.0.0 belegen den Ausgangsbefund, nicht die Trefferquote von 0.4.0.0.
- Die TMDB-Tests senden keine echten Anfragen an TMDB; der TMDB-Referenzabruf wird mit einem Fake-HTTP-Handler geprüft. Ein Live-Lauf mit echtem Schlüssel, realer TMDB-Freigabe und realen Titeln ist nicht Teil der automatisierten Tests.
- Die Software prüft keine schriftliche TMDB-Freigabe und keine Rechte an Bildern. Sie kann und soll den Betreiber nicht von seiner Prüfungspflicht entbinden.
- **Referenzqualität:** Gruppenporträts, sehr kleine Gesichter oder ungeeignete Ausschnitte werden erst im Worker erkannt und übersprungen. Das Dashboard markiert gespeicherte Referenzen nicht als unbrauchbar; ein fehlender Treffer ist dann kein Fehler der Gesichtserkennung.
- **Einmalige Übernahme:** Jellyfin-/Altbestandsbilder werden nicht automatisch aktualisiert; ein Dashboard-Knopf zum Löschen oder Neuladen dieser Quellen existiert nicht. Die Aktualisierung erfolgt nur durch Entfernen der verwalteten Zeile/Datei bei gestopptem Dienst.
- **Grenzen der TMDB-Quelle:** TMDB-Zusatzpersonen werden nur bei vollständigem Gate und vorhandenen Anzeige-Credits Kandidaten. Bei ausgeschalteter TMDB-Anzeige bleiben nur lokale Jellyfin-Akteure Kandidaten. Ein Entzug der Umgebungsfreigabe wirkt erst nach Neustart; dann entfernt der Dienst abgeschlossene Fenster mit `tm-`-Treffern.
- Ein nativer Ubuntu-/systemd-Lauf des Installers und ein Hardwarebeschleunigungslauf der optionalen FFmpeg-Stichprobe wurden nicht geprüft; weitere Grenzen stehen in der [README](../README.md#build-und-tests) und in [Gesichter.md](Gesichter.md).
- Ein Rückbau auf 0.3.0.0 nach der Schema-Migration ist nicht als unterstützter Weg geprüft; vor dem Upgrade sichern.
- Für die neuen Referenz- und Workerpfade liegen keine Laufzeit- oder Genauigkeitsmessungen vor; siehe [Benchmarks.md](Benchmarks.md).

## Tests und Nachweise

- **Referenzspeicher:** additive Migration auf `user_version=4`, Rechtepflicht beim Upload, Größen- und Formathärtung, 8er-Grenze pro Identität, Ablauf, Löschen, Invalidierung.
- **Kandidaten:** Mehrfach-Credits, Jellyfin-Lokalisierung, deaktivierte Quelle, Altbestand, TMDB-ID-Mapping, TMDB-Extra-Kandidat nur bei vollständigem Gate, Grenzen 64 Referenzen/64 Schauspieler.
- **TMDB-Referenzen:** kein HTTP ohne Umgebungsfreigabe oder Quelle; 409 ohne Freigabe; mit Freigabe max. 6 Bilder, Ablauf 150 Tage, getrennte Ablage, kein Zugriff auf den Anzeige-Cache, Aufruflimit und `saved`/`skipped`.
- **Worker:** mehrere Referenzen pro Schauspieler, Aggregation per Maximum, Marge zwischen Schauspielern, gemischte/doppelte Schlüssel, Grenzen; Python-Tests.
- **Anzeige:** TMDB-Extra als geschätzter Treffer mit Attribut; lokale/importierte Zuordnung; kein falscher Name ohne oder bei zweifelhafter Referenz.
- **UI:** Quellen- und Rechtehinweise, fehlende Referenzen, Rechtebestätigung, Upload/Löschen, TMDB-Gates, Verwerfen, keine Pfade oder Geheimnisse sowie der Bereich **Quellen und Lizenzen** mit Logo und Pflichttext.
- **End-to-End mit zugelassenen Fixtures:** Der reale Jellyfin-12.4-Integrationstest einschließlich Web-Browser-E2E ist vollständig grün. Er umfasst FFmpeg- und Trickplay-Treffer, eine Serienfolge mit Serienbesetzung, Import-Vorrang, Rechteprüfung, die Referenz-Admin-API (Rechte, Upload, Löschen, Gates, Reset) und das Hover-Panel im Browser. Dazu kommen der RealFaceProof mit lokalen Fixtures (1/1) sowie die Python-Modelltests mit lokalem Bildmaterial. Belegt sind technische Funktion und Verdrahtung mit Fixtures, nicht die Trefferquote an kommerziellen Filmen.
- **Invarianten:** Evidenzregeln, Import-Vorrang und die Trennung von importierten Szenen und Schätzungen bleiben geprüft; TMDB-Extras erscheinen nur als geschätzte Treffer.

Die vollständigen Testzahlen, der letzte Lauf und die nicht geprüften Grenzen stehen in der [README](../README.md#build-und-tests). Die Suiten umfassen **106 .NET-Tests** – mit gesetztem `X_RAY_FFMPEG` sowie `SXR_FACE_PROOF_HOME`/`SXR_FACE_PROOF_SCRIPT` **106/106 bestanden**; ohne diese Variablen 103 bestanden und 3 umgebungsabhängig übersprungen. Neu sind 40 .NET-Tests (8 FaceEngine, 17 Referenzen, 10 TMDB-Referenzen, 3 View-Extras, 1 Purge, 1 Realmodell-Proof). Dazu kommen **33 DOM-Tests** (11 neue, 33/33 bestanden), **16 Python-Tests mit Fixtures** (12 Offline-/Protokoll- und 4 Modellinferenztests, 16/16; ohne Fixtures 12 bestanden und 4 übersprungen) sowie der **Jellyfin-Integrationstest einschließlich Web-Browser-E2E** (vollständig grün; FFmpeg-Treffer 0,774, Trickplay-Treffer 0,784, Serienfolge, Referenz-API inklusive Rechte/Upload/Löschen/Gates/Reset, Hover-Panel). Die Installer-Tests ohne echten Jellyfin umfassen 8/8 Checks, 160 Helfer-Prüfungen, 473 Sandbox-Prüfungen und 5× `bash -n`; der reale Installer-Test gegen das Repository folgt nach der Veröffentlichung. Die Installer-Suite steht in [tests/installer/README.md](../tests/installer/README.md). Auch die neuen Tests ersetzen keine reale Genauigkeitsmessung.

Alle Prüfungen liefen in einer temporären Jellyfin-12.4-Testinstanz mit zugelassenen Fixtures; der produktive Jellyfin-Server wurde nicht verändert. Produktive Änderungen – das Aktivieren der Gesichtserkennung, das Setzen von `SMARTXRAY_TMDB_FACE_REFERENCES=1`, das Laden von TMDB-Referenzen oder das Hochladen eigener Referenzbilder – erfolgen ausschließlich nach ausdrücklicher Freigabe durch den Betreiber.

## Kompatibilität und Upgrade

- **Einstellungen:** `FaceJellyfinReferences` (Default `true`) und `FaceTmdbReferences` (Default `false`) kommen hinzu; `FaceRecognition`, `FaceFfmpeg`, `FaceThreshold`, `FaceRamMb` bleiben unverändert.
- **Datenbank:** Die Migration ist additiv (`face_references`, `user_version=4`); Szenen, Stimmenkorrekturen, Gesichtsfenster, TMDB-Anzeige-Cache und Metadaten bleiben erhalten. Vor dem Upgrade eine Sicherung des Datenordners anlegen. Ein Rückbau auf 0.3.0.0 ist nicht als unterstützter Weg geprüft.
- **Worker:** Die Einrichtung (venv, Modelle, `SMARTXRAY_FACE_HOME`) bleibt unverändert; `face-worker/worker.py` wird mit dem Plugin aktualisiert und akzeptiert nun bis zu 64 Referenzen von bis zu 64 Schauspielern mit mehreren Bildern pro Schlüssel.
- **Altbestand:** `<DataPath>/smart-xray/portraits/` wird als `jellyfin-cache` nur lesend verwendet; eine verwaltete Kopie landet unter `<DataPath>/smart-xray/references/`. Das Original wird nicht gelöscht und nicht neu befüllt. Jellyfin-Bilder werden entsprechend als `jellyfin` kopiert. Spätere Quelländerungen werden nicht automatisch übernommen.
- **Invarianten:** Bestehende automatische Treffer, Evidenzregeln, Import-Vorrang, Trickplay-Vorrang und die Trennung von importierten Szenen und Schätzungen bleiben erhalten. Nach Upload, Löschen, TMDB-Referenzabruf mit neuen Bildern oder geänderten Quellenfreigaben werden alle Gesichtsfenster verworfen; das ist gewünscht.
- **Rechte:** Betreiber sollten vor dem Upgrade klären, ob Jellyfin-Porträts und Altbestand für den Abgleich genutzt werden dürfen; andernfalls `FaceJellyfinReferences` ausschalten. Für TMDB-Referenzen ist die schriftliche Freigabe vor dem Setzen der Umgebungsvariable einzuholen. `faceJellyfinReferences=false` macht bereits übernommene Kopien wirkungslos, löscht sie aber nicht.

## Quellen

- [TMDB API Terms of Use](https://www.themoviedb.org/api-terms-of-use), zuletzt aktualisiert 20.10.2023, abgerufen 28.12.2026.
- [TMDB Developer-FAQ](https://developer.themoviedb.org/docs/faq), abgerufen 28.12.2026.
- [TMDB Logos & Attribution](https://www.themoviedb.org/about/logos-attribution), abgerufen 28.12.2026.
- [jobinlawrance/jellyfin-xray, Commit 10faf6c](https://github.com/jobinlawrance/jellyfin-xray/tree/10faf6c87192189620ccaa2fff72ac4cd1fecdea), abgerufen/geklont 27./28.12.2026.
- [OpenCV Zoo](https://github.com/opencv/opencv_zoo) für die Modelllizenzen (YuNet MIT, SFace Apache-2.0).
- Interner Rechtsbericht: `work/v040-legal/report.md` (nicht Teil des Repos).

## Kurzfassung für Manifest/Changelog

> Gesichtsreferenzen erweitert: Jellyfin-Porträts werden bei Bedarf lokalisiert, mehrere Referenzen pro Schauspieler, Operator-Uploads mit Rechtebestätigung und optional TMDB-Referenzen nur nach ausdrücklicher schriftlicher TMDB-Freigabe und gesetzter Umgebungsfreigabe (Standard aus, 150 Tage, getrennte Ablage). Schwelle und Evidenzregeln unverändert; keine automatische TMDB-Zweifelsabfrage. TMDB-Attribution im Dashboard und Player ergänzt.
