[English](Gesichter.en.md) · **Deutsch** · [Zur Startseite](../README.de.md)

# Lokale Gesichtserkennung einrichten und betreiben

Smart X-Ray kann für **Filme und Serienfolgen ohne vorhandene Szenendaten** die bereits in Jellyfin geführte Besetzung lokal wiedererkennen. Die Funktion ist optional und standardmäßig aus. Sie arbeitet auf dem Server; der Worker lädt zur Laufzeit nichts aus dem Netz und legt keine Gesichtsausschnitte oder Merkmalsvektoren in der Datenbank ab. Referenzbilder werden dagegen dauerhaft gespeichert (siehe [Referenzquellen und Rechte](#referenzquellen-und-rechte)).

Die Wiedererkennung ist bewusst begrenzt: Zugeordnet werden nur Personen, die in der Jellyfin-Besetzung stehen und für die eine nutzbare Referenz existiert. Unbekannte Personen werden nicht identifiziert, neue Rollen oder Synchronstimmen nicht abgeleitet. Der ausgegebene Wert ist eine Kosinus-Ähnlichkeit und keine Wahrscheinlichkeit.

**Referenzquellen und TMDB.** Als Referenzbilder dienen standardmäßig lokale Jellyfin-Personenbilder und der vorhandene Altbestand unter `<DataPath>/smart-xray/portraits/`; deren Herkunft ist **nicht verifiziert**, und die Quelle ist in der Verwaltung abschaltbar. Zusätzlich können Administratoren eigene Referenzbilder mit ausdrücklicher Rechtebestätigung hochladen. TMDB-Porträts können nur dann als weitere Referenzquelle genutzt werden, wenn der Betreiber eine ausdrückliche schriftliche TMDB-Freigabe für den biometrischen Abgleich bestätigt, die Einstellung `FaceTmdbReferences` aktiviert und die Serverumgebungsvariable `SMARTXRAY_TMDB_FACE_REFERENCES=1` gesetzt ist. Standardmäßig ist die TMDB-Referenzquelle aus. Die [TMDB-Anzeige](TMDB.md) bleibt davon unabhängig. Einzelheiten unter [Referenzquellen und Rechte](#referenzquellen-und-rechte).

## Funktionsweise in Kürze

1. **Nur bei Bedarf.** Ausgelöst wird ein einzelnes 60-Sekunden-Fenster durch **Minute prüfen** in der Verwaltung oder durch Wiedergabeereignisse einer nicht pausierten, nicht automatisierten Sitzung. Ein Abruf des X-Ray-Panels löst keine Gesichtserkennung aus. Es gibt keinen Bibliotheksscan und keine nachträgliche Massenanalyse. Titel mit vorhandenen Szenendaten werden nicht analysiert.
2. **Trickplay zuerst.** Der Dienst verwendet vorhandene Jellyfin-Trickplay-Bilder der passenden Fassung. Er fordert keine neue Trickplay-Erzeugung an. Sind brauchbare Vorschauen vorhanden, wird kein Video dekodiert.
3. **FFmpeg nur bei Bedarf.** Die Option **Bei fehlenden Trickplay-Bildern FFmpeg verwenden** ist standardmäßig aus. Nur wenn sie aktiviert ist und weniger als zwei verwertbare Beobachtungen aus Trickplay vorliegen, werden bis zu vier Einzelbilder aus der lokalen Datei gewonnen. Das erhöht die Serverlast.
4. **Lokaler Abgleich mit mehreren Referenzen.** Der Python-Worker erkennt Gesichter mit YuNet und vergleicht sie mit bis zu **64 Referenzbildern** von bis zu **64 Schauspielern**. Pro Schauspieler zählt das Maximum seiner Referenzwerte; die Top-1-Marge von **0,10** wird zwischen Schauspielern berechnet, nicht zwischen Bildern desselben Schauspielers. Ein Treffer wird nur akzeptiert, wenn er die Mindestähnlichkeit erreicht, sich ausreichend vom zweitbesten Schauspieler unterscheidet und durch eine nahe benachbarte Beobachtung bestätigt wird.
5. **Ergebnis.** Gespeichert werden nur erkannte Auftrittsintervalle mit Besetzungsschlüssel, Kosinuswert und Bildquelle. Die Anzeige bleibt „Allgemeine Besetzung“, wenn keine ausreichende Evidenz vorliegt. Referenzen allein belegen keine Anwesenheit.

## Voraussetzungen

- Jellyfin Server 12.4.0 mit Smart X-Ray 0.4.0.0 oder neuer.
- **CPython 3.10 bis 3.14** mit `venv` und `pip`. Die mitgelieferten, gehashten Pakete decken glibc-Linux (x86_64/AArch64, z. B. Ubuntu) und Windows x86_64 ab; musl-Systeme, PyPy und Free-Threaded-Builds sind nicht zugesagt.
- Schreibzugriff auf das Einrichtungsziel, während das Skript läuft. Der Jellyfin-Dienst benötigt später nur **Lesezugriff** auf `venv/` und `models/`.
- **Netzwerk.** Das Einrichtungsskript benötigt Netzwerkzugriff für die beiden Modelldateien und die Python-Pakete. Der Worker-Code enthält keine Netzwerkaufrufe; eine Netzwerkisolation auf Betriebssystemebene ist nicht implementiert. Referenzbilder beschafft der Serverprozess: Jellyfin kann ein Personenbild über `ConvertImageToLocal` aus dem Netz holen, und TMDB-Referenzen werden nur bei vollständiger Freigabe ausdrücklich abgerufen.
- Standardmäßig sind rund 512 MiB Arbeitsspeicher für den Worker vorgesehen. Die Modelle belegen zusammen etwa 37 MiB; Python-Umgebung, Pakete und ein entpackter Trickplay-Bogen benötigen zusätzlichen Platz. Rechnen Sie mit mehreren hundert MiB Speicherbedarf. Der Worker wird nur für die Dauer eines Fensters gestartet und nach 90 Sekunden Leerlauf beendet.
- Der optionale FFmpeg-Rückfall nutzt die in Jellyfin konfigurierte FFmpeg-Datei. Für die reine Trickplay-Nutzung ist kein FFmpeg erforderlich.

Die Modelle sind **nicht** Bestandteil des Installationsarchivs. Das Einrichtungsskript lädt ausschließlich folgende, per SHA-256 fixierte Dateien aus dem offiziellen OpenCV Zoo:

| Datei | Größe | SHA-256 | Lizenz |
|---|---:|---|---|
| `models/face_detection_yunet_2023mar.onnx` | 232.589 Bytes | `8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4` | MIT |
| `models/face_recognition_sface_2021dec.onnx` | 38.696.353 Bytes | `0ba9fbfa01b5270c96627c4ef784da859931e02f04419c829e83484087c34e79` | Apache-2.0 |

Die Modelle stammen aus dem [OpenCV Zoo](https://github.com/opencv/opencv_zoo). Die Lizenztexte liegen dort im jeweiligen Modellverzeichnis. OpenCV Zoo selbst steht unter Apache-2.0; für die Python-Pakete gelten die Lizenzen von OpenCV (Apache-2.0), NumPy (BSD-3-Clause) und CPython (PSF). Die Modelle werden vom Skript direkt von `media.githubusercontent.com` geladen. Die normalen `raw.githubusercontent.com`-Adressen liefern bei diesen Dateien nur Git-LFS-Zeiger und werden deshalb nicht verwendet.

## Referenzquellen und Rechte

Referenzbilder sind die Vorlagen für den lokalen Gesichtsabgleich. Ohne nutzbare Referenz erscheint eine Person nicht als Gesichtstreffer.

### Quellen im Überblick

| Quelle | Standard | Voraussetzung | Rechtekennzeichnung | Ablauf | Ablage |
|---|---|---|---|---|---|
| **Jellyfin-Personenbild** (`jellyfin`) | **an** (`FaceJellyfinReferences=true`) | Jellyfin-Person der Besetzung hat ein Bild; wird bei Bedarf mit `ConvertImageToLocal` lokalisiert | `library-origin-unverified` (Herkunft nicht verifiziert) | kein Ablauf | wird beim ersten Bedarf als verwaltete Kopie unter `<DataPath>/smart-xray/references/` abgelegt; Original in Jellyfin bleibt unberührt |
| **Altbestand** (`jellyfin-cache`) | **an** (wie oben) | `<DataPath>/smart-xray/portraits/<personGuidN>.jpg` vorhanden | `library-origin-unverified` (Herkunft nicht verifiziert) | kein Ablauf | wird beim ersten Bedarf als verwaltete Kopie unter `references/` abgelegt; Original bleibt unberührt |
| **Admin-Upload** (`operator`) | möglich, kein Standard | Rechtebestätigung `rightsConfirmed=true` bei jedem Upload | `operator-confirmed` (vom Betreiber bestätigt) | kein Ablauf | `<DataPath>/smart-xray/references/` (Zufallsname) und Tabelle `face_references` |
| **TMDB** (`tmdb`) | **aus** (`FaceTmdbReferences=false`) | Einstellung **und** `SMARTXRAY_TMDB_FACE_REFERENCES=1` **und** TMDB-Schlüssel; zusätzlich schriftliche TMDB-Freigabe des Betreibers | `tmdb-written-permission-attested` (schriftliche TMDB-Freigabe bestätigt) | 150 Tage, danach nicht mehr genutzt und bereinigt | derselbe Referenzspeicher wie Operator-Uploads, **getrennt** vom TMDB-Anzeige-Cache |

**Wichtig – keine Rechtsberatung:** Die Herkunfts- und Rechteangaben sind technische Kennzeichnungen. Sie sind **kein Nachweis**, dass die Bilder tatsächlich rechtefrei oder für den biometrischen Abgleich zulässig sind. Die Rechteprüfung und die rechtliche Bewertung (insbesondere Urheber-, Persönlichkeits- und Datenschutzrecht) liegen beim Betreiber.

- **Jellyfin-Porträts und Altbestand sind nicht rechtegeklärt.** Jellyfin-Personenbilder werden häufig über Metadaten-Plugins bezogen und können – ebenso wie der Altbestand unter `smart-xray/portraits/` – aus fremden Quellen stammen, etwa von TMDB. Der Betreiber prüft die Rechte vor der Nutzung. Wer die Herkunft nicht klären kann, schaltet die Quelle ab und nutzt nur eigene, rechtegeprüfte Uploads. Der Standard „an“ erhält das bisherige Verhalten und ist keine Empfehlung.
- **Altbestand nur lesen.** Der Cache `<DataPath>/smart-xray/portraits/` wird nicht neu befüllt und nicht über die Referenzverwaltung gelöscht. Er kann manuell gepflegt oder entfernt werden (siehe [Deaktivieren, aktualisieren und zurückbauen](#deaktivieren-aktualisieren-und-zurückbauen)).
- **Einmalige Übernahme, keine Aktualisierung.** Jellyfin- und Altbestandsbilder werden beim ersten Bedarf als Kopie übernommen und danach aus dem Referenzspeicher verwendet. **Spätere Änderungen am Jellyfin-Bild oder am Altbestand werden nicht automatisch erkannt.** Die Kopien sind normale Referenzen, zählen zum 8er-Limit und sind über das Dashboard nicht löschbar. Für eine Aktualisierung die betreffende Zeile in `face_references` und die zugehörige Datei unter `references/` bei gestopptem Dienst entfernen; beim nächsten Bedarf wird das aktuelle Bild erneut übernommen. Ein solcher Aktualisierungsweg ist in 0.4.0.0 nicht als Komfortfunktion im Dashboard vorgesehen.
- **Admin-Uploads nur mit Bestätigung.** Ohne `rightsConfirmed=true` nimmt der Server keinen Upload an. Die Bestätigung ist eine Selbstauskunft des Administrators. Sie ersetzt keine Rechteprüfung; der Betreiber haftet für die hochgeladenen Bilder. Zulässig sind JPEG, PNG und WebP bis 8 MiB; pro Identität werden **insgesamt** höchstens 8 Referenzen gespeichert.
- **TMDB nur mit ausdrücklicher Freigabe.** Die TMDB-Standardbedingungen untersagen die Nutzung von TMDB-Inhalten im Zusammenhang mit maschinellem Lernen oder KI (API Terms §1.C; siehe [TMDB.md](TMDB.md#rechtliche-grenzen-und-attribution)). Für den biometrischen Abgleich mit TMDB-Porträts ist deshalb eine ausdrückliche schriftliche TMDB-Freigabe des Betreibers erforderlich. Das Plugin kann diese Freigabe technisch nicht prüfen. Die Serverumgebungsvariable `SMARTXRAY_TMDB_FACE_REFERENCES=1` ist eine **Selbstauskunft**, kein Nachweis. Der Betreiber holt die Freigabe ein, bewahrt sie auf und bestätigt sie durch Setzen der Variablen. Ohne Freigabe, Einstellung oder Schlüssel bleibt die Quelle wirkungslos; es werden keine TMDB-Referenzen geladen.
- **Getrennte Wege.** Die TMDB-Anzeige (Credits und Anzeige-Porträts unter `<DataPath>/smart-xray/tmdb/portraits/`) wird **niemals** als Gesichtsreferenz gelesen. TMDB-Gesichtsreferenzen werden nur auf ausdrückliche Admin-Anfrage abgerufen, max. 6 Bilder pro Person, 150 Tage gültig, und **niemals** als Anzeige-Porträt verwendet. Der Worker-Code enthält keine Netzwerkaufrufe; eine Netzwerkisolation auf Betriebssystemebene ist nicht implementiert.
- **Schriftliche Freigabe und biometrische Verarbeitung.** Gesichtsmerkmale zur eindeutigen Identifizierung können besondere Kategorien personenbezogener Daten sein (Art. 9 DSGVO). Dass die Verarbeitung lokal erfolgt und Einbettungen nicht gespeichert werden, reduziert das Risiko, beseitigt die Einordnung aber nicht. Der Betreiber ist für Rechtsgrundlage, Transparenz und Rechte der abgebildeten Personen verantwortlich; vor produktivem oder öffentlichem Betrieb ist eine rechtliche Prüfung erforderlich. Diese Doku ist keine Rechtsberatung.
- **Rechte an Bildern.** Selbst eine TMDB-Freigabe klärt nicht automatisch die Rechte von Fotografen, Agenturen oder abgebildeten Personen an einzelnen Porträts. TMDB beansprucht nach eigenen Angaben kein Eigentum an Bildern; das ersetzt keine eigene Prüfung.

### Identitäten und Kandidaten

- Identitäten sind `tmdb:<personId>` (bevorzugt, wenn die Jellyfin-Person eine gültige TMDB-ID hat), sonst `jf:<32hex>` (Jellyfin-Person), sonst `name:<32hex>` (stabiler Name-Hash). TMDB-Zusatzpersonen haben `tmdb:<personId>`.
- Die lokale Besetzung wird nach Schauspieler gruppiert. Schauspieler mit mehreren Credits für dieselbe Person werden nicht mehr verworfen; der erste Credit (Episodencredit vor Seriencredit) liefert den kanonischen Schlüssel, alle Credits bleiben für die Anzeige erhalten.
- Zusätzliche TMDB-Zusatzpersonen stammen aus dem vorhandenen Anzeige-Cache, sofern sie nicht lokal vorhanden sind. Sie werden **nur bei vollständiger TMDB-Referenzfreigabe** (Einstellung, `SMARTXRAY_TMDB_FACE_REFERENCES=1`, Schlüssel) und nur dann zu Gesichtskandidaten, wenn die Anzeige-Credits bereits im Cache liegen. Ohne Freigabe bleiben sie reine Anzeige. Bei ausgeschalteter TMDB-Anzeige bleiben nur lokale Jellyfin-Akteure Kandidaten; lokale Personen mit TMDB-ID können weiterhin Referenzen erhalten. Operator-Uploads auf `tmdb:`-Identitäten sind ohne Freigabe höchstens gespeichert, aber nicht als Kandidaten wirksam.
- TMDB-Zusatzpersonen erscheinen nur mit einem Gesichtstreffer in der Szene und nicht automatisch als anwesend. Treffer zu ihnen werden als geschätzte Treffer mit TMDB-Hinweis markiert.

## Porträts, Kandidaten und Grenzen

- **Mehrere Referenzen pro Person.** Pro Identität können bis zu **8 Referenzen** gespeichert sein – quellenübergreifend, Jellyfin- und Altbestandskopien zählen mit. Pro Analyse werden höchstens **64 Referenzbilder** von höchstens **64 Schauspielern** eingebettet. Die Verteilung auf die Schauspieler erfolgt fair (Round-Robin, bis zu 8 Runden), damit ein Schauspieler mit vielen Bildern die übrigen nicht verdrängt. Weitere gespeicherte Referenzen bleiben für spätere Analysen erhalten.
- **Jellyfin-Lokalisierung.** Jellyfin speichert Personenbilder häufig nur als Remote-Link. Ist das Bild nicht lokal, wird es bei Bedarf über `ILibraryManager.ConvertImageToLocal` in den lokalen Jellyfin-Bildspeicher geholt und anschließend als verwaltete Kopie übernommen. Schlägt das fehl, bleibt die Person ohne diese Referenz; die übrigen Quellen bleiben nutzbar.
- **Dateiprüfung.** Akzeptiert werden reguläre, nicht verlinkte Dateien bis 8 MiB; JPEG, PNG und WebP werden am Dateiinhalt erkannt, nicht an der Endung. Gespeicherte Referenzen werden atomar unter `<DataPath>/smart-xray/references/` mit Zufallsdateinamen abgelegt; Antworten und Logs enthalten keine Pfade, Bildbytes oder Schlüssel.
- **Ein Gesicht pro Porträt.** Der Worker akzeptiert ein Referenzbild nur, wenn genau **ein** Gesicht mit ausreichender Detektorzuverlässigkeit erkannt wird. Gruppenbilder und mehrdeutige Bilder werden verworfen. Das gilt auch für Operator-Uploads; ein ungeeignetes Bild kann hochgeladen werden, wird aber beim Abgleich übersprungen. Ein fehlender Treffer ist dann kein Fehler der Gesichtserkennung. **Diese Eignungsprüfung wird im Dashboard nicht als „unbrauchbar“ angezeigt**; die Referenz erscheint dort als gespeichert.
- **Mindestgröße.** Sehr kleine oder unscharfe Gesichter, Masken, starke Seitenansichten und abweichende Bildausschnitte können die Trefferquote senken. Der Kosinuswert ist keine kalibrierte Wahrscheinlichkeit.
- **Grenzen.** Bei sehr großen Ensembles können später gelistete Personen fehlen. Es werden keine neuen Schauspielerprofile angelegt und keine Porträts von Dritten gesucht. Referenzen allein belegen keine Anwesenheit.

## Verwaltung: Gesichtsreferenzen prüfen, hochladen, löschen

Die Verwaltung zeigt die Referenzsituation eines Titels, ohne Bildpfade oder Bildbytes offenzulegen.

### Einstellungen im Bereich „Lokale Gesichtserkennung“

Sichtbar und aktiv nur bei aktivierter Gesichtserkennung:

- **Jellyfin-Porträts und Altbestand als Referenzen verwenden** (`faceJellyfinReferences`, Standard **an**). Hinweis in der Oberfläche: „Herkunft nicht verifiziert: Jellyfin-Personenbilder und vorhandene Porträts aus dem Smart-X-Ray-Altbestand können aus fremden Quellen stammen. Der Betreiber prüft die Rechte vor der Nutzung. Die Quelle ist hier abschaltbar.“
- **TMDB-Porträts zusätzlich als Referenzen verwenden (Standard: aus)** (`faceTmdbReferences`, Standard **aus**). Hinweis: „Nur nach ausdrücklicher schriftlicher TMDB-Freigabe für den biometrischen Abgleich und gesetzter Server-Umgebungsvariable SMARTXRAY_TMDB_FACE_REFERENCES=1. Ohne beides bleibt die Quelle wirkungslos; es werden keine TMDB-Referenzen geladen. Die TMDB-Anzeige von Besetzung und Porträts bleibt davon unabhängig.“

Ist der TMDB-Schalter gesetzt, aber die Freigabe fehlt, warnt die Verwaltung: „TMDB-Referenzen sind eingeschaltet, aber die Freigabe fehlt: Die schriftliche TMDB-Freigabe für den biometrischen Abgleich ist nicht bestätigt oder die Server-Umgebungsvariable SMARTXRAY_TMDB_FACE_REFERENCES=1 ist nicht gesetzt. Es werden keine TMDB-Referenzen geladen.“ Entsprechende Hinweise erscheinen, wenn der Schlüssel fehlt oder die Gesichtserkennung ausgeschaltet ist.

Die Übersicht zeigt unter **Referenzquellen** den Zustand, zum Beispiel „Jellyfin/Altbestand an · TMDB aus“, „… · TMDB wirkungslos (Freigabe fehlt)“, „… · TMDB wirkungslos (Schlüssel fehlt)“ oder „Aus“ bei ausgeschalteter Gesichtserkennung.

### Titelbezogener Bereich „Gesichtsreferenzen“

Nach der Titelauswahl im Werkzeugbereich:

- **Quellenstatus:** Jellyfin/Altbestand (An/Aus), TMDB-Referenzen (An/Aus), TMDB-Freigabe (Erteilt/Fehlt), TMDB-Schlüssel (Vorhanden/Fehlt). Die Freigabeanzeige spiegelt die Umgebungs-Selbstauskunft und den Schlüsselstatus, keinen Nachweis der schriftlichen Freigabe.
- **Je Schauspieler:** Name, Rolle, Identität, Quellen, „Referenzen: n von max. 8“. Je Referenz: Herkunft, Rechte („vom Betreiber bestätigt“, „schriftliche TMDB-Freigabe bestätigt“, „Herkunft nicht verifiziert“), Größe, „Kein Ablauf“ oder „Gültig bis TT.MM.JJJJ“, optional Notiz.
- **Fehlende Referenzen** werden mit Grund ausgewiesen: `no_references` („Keine Referenz gespeichert oder auffindbar.“), `jellyfin_disabled`, `jellyfin_image_missing`, `tmdb_disabled`, `tmdb_permission` („Keine schriftliche TMDB-Freigabe bestätigt (SMARTXRAY_TMDB_FACE_REFERENCES=1 fehlt).“), `tmdb_key_missing`, `tmdb_image_missing`. Fehlgründe erscheinen nur, wenn keine nutzbare Referenz vorhanden ist.
- **TMDB-only-Akteure:** Hinweis „Nur TMDB-Zusatzperson: Sie erscheint ausschließlich als geschätzter Treffer und nicht automatisch als anwesend.“

### Bedienung

1. **Referenz hochladen.** Beim Schauspieler eine Datei (JPEG, PNG oder WebP, max. 8 MiB) wählen, optional eine Notiz erfassen und die Pflichtbestätigung setzen: „Ich habe die Rechte für dieses Bild geprüft und bestätige, dass ich es für den biometrischen Abgleich verwenden darf.“ Ohne Bestätigung meldet die Verwaltung „Ohne bestätigte Rechte kein Upload. Bitte die Rechteprüfung bestätigen.“; der Server verlangt `rightsConfirmed=true` zusätzlich. Der Button heißt **Referenz hochladen**. Fehler: 400 (ungültig oder Rechte fehlen), 413 (zu groß), 409 (Grenze erreicht), 404 (unbekannte Jellyfin-Identität).
2. **Referenz löschen.** Der Button **Löschen** erscheint nur bei gespeicherten Operator- und TMDB-Referenzen; Jellyfin- und Altbestandsreferenzen sind schreibgeschützt. Bestätigung: „Referenz für „<Name>“ endgültig löschen? Die gespeicherte Datei wird vom Server entfernt.“ Danach werden alle Gesichtsfenster verworfen.
3. **TMDB-Referenzen laden.** Der Button **TMDB-Referenzen laden** ist nur aktiv, wenn TMDB-Referenzen eingeschaltet, die Freigabe bestätigt und ein Schlüssel vorhanden sind. Sonst ist er deaktiviert und erklärt den Grund. Geladen werden nur fehlende TMDB-Referenzen für Kandidaten mit TMDB-ID, höchstens 6 pro Person und höchstens 16 Kandidaten je Aufruf; die Antwort meldet `saved` und `skipped`. Ohne vollständige Freigabe erfolgt kein Abruf.
4. **Gesichtsergebnisse verwerfen.** Der Button **Gesichtsergebnisse verwerfen** fragt nach („Alle Gesichtsergebnisse verwerfen? Alle Gesichtsfenster – auch vorgemerkte und laufende Prüfungen – werden verworfen; erkannte Auftritte erscheinen danach nicht mehr. Referenzen und Einstellungen bleiben erhalten.“) und verwirft alle Gesichtsfenster. Er löscht **keine** Referenzen.
5. **Alle TMDB-Referenzen löschen.** Der Button **Alle TMDB-Referenzen löschen** ist im Referenzbereich verfügbar, sobald ein Titel ausgewählt ist – ausdrücklich auch ohne TMDB-Freigabe und ohne Schlüssel, etwa nach Widerruf der Freigabe. Der statische Hinweis lautet: „‚Alle TMDB-Referenzen löschen‘ entfernt ausschließlich von TMDB geladene Referenzen (z. B. nach Widerruf der Freigabe). Admin-Uploads und Jellyfin-Porträts bleiben erhalten; der Server setzt alle Gesichtsergebnisse zurück (auch vorgemerkte und laufende Prüfungen). Die Aktion ist auch ohne TMDB-Freigabe möglich.“ Nach der Bestätigung („Alle von TMDB geladenen Referenzen endgültig löschen? Es werden nur TMDB-Referenzen entfernt; Admin-Uploads und Jellyfin-Porträts bleiben erhalten. Alle Gesichtsergebnisse – auch vorgemerkte und laufende Prüfungen – werden zurückgesetzt.“) sendet die Verwaltung `POST /SmartXRay/References/Tmdb/Delete`, meldet „N TMDB-Referenzen gelöscht.“ und lädt Referenzliste und Statistik neu. Entfernt werden nur TMDB-Referenzen; Operator-, Jellyfin- und Altbestandsreferenzen bleiben erhalten. Der Knopf ist für den Lizenzwiderruf und die Bereinigung nach Entzug der Freigabe gedacht.
6. **Liste neu laden** aktualisiert die Anzeige. Bei aktiver TMDB-Anzeige kann das die Anzeige-Credits aktualisieren, damit TMDB-Zusatzpersonen als Kandidaten erscheinen; TMDB-Referenzbilder werden dabei nicht geladen.

Nach erfolgreichem Upload, Löschen, TMDB-Abruf mit mindestens einem gespeicherten Bild oder geänderter Quellenfreigabe werden **alle** Gesichtsfenster – auch vorgemerkte und laufende – automatisch verworfen und Ansichten invalidiert, damit widerrufene Referenzen keine alten positiven Schätzungen stehen lassen. Referenzen und Einstellungen bleiben dabei erhalten. Die erstmalige automatische Übernahme von Jellyfin-/Altbestandsbildern verwirft nur abgeschlossene Fenster; vorgemerkte und laufende bleiben und nutzen die neue Referenz.

**Nach Entzug der TMDB-Freigabe** sind gespeicherte TMDB-Referenzen nicht mehr nutzbar und erscheinen nicht mehr in der Liste; ein **Löschen**-Knopf ist dafür dann nicht mehr sichtbar. Für eine vollständige Entfernung gibt es den Button **Alle TMDB-Referenzen löschen** (unabhängig von der Freigabe) bzw. die Admin-Route `POST /SmartXRay/References/Tmdb/Delete` (Antwort `{deleted:n}`), die alle TMDB-Referenzen samt Dateien entfernt und alle Gesichtsfenster verwirft; Operator-, Jellyfin- und Altbestandsreferenzen bleiben unberührt. Alternativ die TMDB-Zeilen und Dateien bei gestopptem Dienst per SQLite/Dateisystem entfernen.

## Einrichtung unter Ubuntu

Die Befehle im Installationsarchiv ausführen und den Server vorher installieren. Das Einrichtungsziel wird mit `sudo` angelegt und liegt getrennt vom Plugin- und Datenordner, standardmäßig `/opt/smart-xray/face`. Die Worker-Einrichtung ist gegenüber 0.3.0.0 unverändert; das Einrichtungsskript und die Modelle bleiben gültig.

1. **Python und venv-Modul installieren**, falls noch nicht vorhanden:

   ```bash
   sudo apt-get update
   sudo apt-get install -y python3 python3-venv
   python3 --version
   ```

2. **In den entpackten Plugin-Ordner wechseln** und das Setup ausführen. Das Skript legt die virtuelle Umgebung an, installiert die gehashten Pakete, lädt die Modelle, prüft Größe und SHA-256 und führt einen kurzen Test des echten Workers aus. Es bricht bei jedem Fehler ab. Ein erneuter Lauf ist möglich und überspringt bereits gültige Modelle.

   ```bash
   cd "/var/lib/jellyfin/plugins/Smart X-Ray_0.4.0.0"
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
   systemctl cat jellyfin
   ```

   In der Dienstkonfiguration muss `SMARTXRAY_FACE_HOME=/opt/smart-xray/face` erscheinen; die vollständige Dienstumgebung nicht mit Schlüsselwerten ausgeben. Die Wirkung lässt sich im Dashboard prüfen (**Gesichtserkennung: Eingerichtet**). Wird das Standardziel `/opt/smart-xray/face` verwendet, ist die Variable streng genommen nicht nötig, weil der Code denselben Standardwert hat. Sie explizit zu setzen verhindert aber Verwechslungen bei abweichenden Zielen. Eine leere Variable ist unzulässig. Bei einer älteren Installation mit `/etc/default/jellyfin` kann die Variable alternativ dort gesetzt werden; die tatsächliche Startkonfiguration des Dienstes ist maßgeblich.

5. **In der Verwaltung aktivieren.** Im Dashboard **Plugins → Smart X-Ray** öffnen. Unter **Bibliotheken und Datenquellen** die gewünschte Bibliothek freigeben, **Lokale Gesichtserkennung aktivieren** anhaken und **Einstellungen speichern**. Für den ersten Versuch **Bei fehlenden Trickplay-Bildern FFmpeg verwenden** ausgeschaltet lassen. Die Referenzquellen **Jellyfin-Porträts und Altbestand als Referenzen verwenden** ist standardmäßig an; die TMDB-Referenzquelle bleibt aus, solange keine schriftliche Freigabe vorliegt. **Statistik aktualisieren** muss bei **Gesichtserkennung** den Wert **Eingerichtet** zeigen. Ist das nicht der Fall, zuerst die Punkte unter [Fehlerbehebung](#fehlerbehebung) prüfen.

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

## Bedienung und was im Player erscheint

1. Im Dashboard unter **Titel prüfen, Szenen importieren und Stimmen bearbeiten** einen Film oder eine Episode suchen und die gewünschte Fassung auswählen. Die Suche und Auswahl startet keine Analyse.
2. Im Bereich **Lokale Gesichtserkennung** eine Position in Sekunden eintragen und **Minute prüfen** wählen. Geprüft wird das halboffene 60-Sekunden-Fenster `floor(Position / 60000) * 60000` bis `min(Fensterbeginn + 60000, Laufzeit)`. HTTP **202** bedeutet vorgemerkt, **204** bedeutet, dass für dieses Fenster bereits ein gültiges Ergebnis vorliegt. **404** bedeutet, dass die Fassung nicht aufgelöst werden kann, **409**, dass die Gesichtserkennung für die aufgelöste Fassung nicht verfügbar ist (Einzelheiten siehe [Fehlerbehebung](#fehlerbehebung)).
3. Nach kurzer Zeit **Statistik aktualisieren**. **Geprüfte Zeitfenster** zählt abgeschlossene 60-Sekunden-Fenster, **Erkannte Auftritte** die darin gespeicherten Intervalle. Ein Fenster ohne Treffer wird mitgezählt, erhöht aber die Auftrittszahl nicht. Wurden Referenzen geändert, gelöscht, hochgeladen oder TMDB-Referenzen abgerufen, werden alle Gesichtsfenster verworfen; die betroffenen Fenster müssen erneut geprüft werden. **Gesichtsergebnisse verwerfen** setzt alle Fenster zurück, ohne Referenzen oder Einstellungen zu löschen.
4. Im Webplayer an die Stelle springen und **X-Ray** öffnen. Für einen erkannten Auftritt erscheint **Geschätzt · Ähnlichkeit 0,xx**; der Tooltip nennt die Bildquelle (`Lokaler Gesichtsabgleich · Trickplay` oder `… · FFmpeg`). Der Wert ist ein Kosinuswert, keine Prozentangabe zur Erkennungssicherheit. Ohne verlässliche Zuordnung bleibt **Allgemeine Besetzung** sichtbar.
5. Bei einem vorhandenen Szeneneintrag mit Auftritten hat dieser Vorrang; die Gesichtserkennung wird für die Fassung nicht mehr ausgelöst. Eine importierte Zeitachse mit leerer Szenenliste kann mit den Schätzungen zusammengeführt werden. Ein späterer bestätigter Import mit Szenen entfernt die lokalen Gesichtsfenster der Fassung.

Auch die Wiedergabe kann ein Fenster auslösen: beim Wiedergabestart und bei Fortschrittsmeldungen einer nicht pausierten, nicht automatisierten Sitzung, sofern die Gesichtserkennung aktiv ist und die Bibliothek freigegeben ist. Das Panel muss dafür nicht geöffnet sein. Automatisierte Wiedergaben lösen keine Gesichtserkennung aus. Ein Panel-Abruf oder ein reiner Titellookup löst sie ebenfalls nicht aus.

### Wann wird welche Bildquelle verwendet?

- **Trickplay.** Vorhandene Jellyfin-Trickplay-Bilder werden immer zuerst geprüft. Der Dienst fordert keine Erzeugung an und ändert keine Trickplay-Einstellungen. Pro 60-Sekunden-Fenster werden bis zu 12 Kacheln gleichmäßig ausgewählt; der Zeitpunkt ist eine Näherung aus Kachelindex, Intervall und halbem Intervall. Es wird eine Auflösung nahe 480 Pixel Breite bevorzugt; bis zu drei brauchbare Auflösungen werden betrachtet. Veraltete oder unplausible Kacheln werden verworfen. Nicht dekodierbare Kacheln gelten als nicht verwertbar.
- **FFmpeg.** Nur wenn **Bei fehlenden Trickplay-Bildern FFmpeg verwenden** aktiv ist und weniger als zwei verwertbare Trickplay-Beobachtungen vorliegen, werden bis zu vier Einzelbilder aus der lokalen Datei geladen: ein Paar nahe der angefragten Position und ein Paar in der anderen Fensterhälfte, mit höchstens drei Sekunden Abstand innerhalb eines Paares. Das geschieht über bis zu vier FFmpeg-Aufrufe pro Lauf (jeweils ein Bild); bei einem fehlgeschlagenen Hardwareversuch kommt je Bild ein CPU-Versuch hinzu. Die Hardwarebeschleunigung aus den allgemeinen Einstellungen wird bei Bedarf versucht. Das FFmpeg-Budget (`ramMb`, Threads, aktive Zeit) und der Worker (`faceRamMb`) sind getrennte Einstellungen.
- **Live-Wiedergabe.** Bei aktiver Drosselung läuft ein Fenster während der Wiedergabe nur weiter, wenn genau ein Stream aktiv ist und dieser zur angefragten Datei gehört; außerdem höchstens einmal pro 60 Sekunden. Sonst verschiebt der Dienst das Fenster um fünf Sekunden. Während der Wiedergabe erhält der Worker einen Thread, der FFmpeg-Rückfall höchstens 30 % aktive Zeit. Außerhalb von Wiedergaben gelten `cpuThreads` und `dutyPercent`.
- **Warteschlange.** Pro Datei bleibt höchstens ein automatisch vorgemerktes Fenster. Ein Positionssprung merkt keine dazwischenliegenden Minuten vor. Eine manuelle Anfrage übernimmt ein automatisch vorgemerktes Fenster derselben Minute; umgekehrt bleibt ein manuelles Fenster bei späteren automatischen Ereignissen bestehen. Ein manuelles Fenster wird vor automatischen Fenstern bearbeitet. Fehler werden nach 30 und 60 Sekunden erneut versucht, danach wird das Fenster verworfen.

### Schwellwert und Ergebnisdauer

- **Mindestähnlichkeit (Kosinus)** liegt standardmäßig bei **0,55** und ist auf 0,50–0,85 begrenzt. Ein höherer Wert schränkt Treffer ein. Der Wert ist keine kalibrierte Wahrscheinlichkeit. Zusätzlich muss der Abstand zum zweitbesten **Schauspieler** mindestens 0,10 betragen, sofern mehr als ein Schauspieler mit eingebetteten Referenzen vorliegt; das ist fest im Worker hinterlegt. Weitere Bilder desselben Schauspielers konkurrieren nicht als Zweitbester.
- Ein einzelner Treffer genügt nicht. In der unmittelbar benachbarten Beobachtung desselben Fensters muss derselbe Schlüssel ebenfalls verwertbar sein, die Schwelle erreichen und 500 bis 12.000 ms entfernt liegen. Aus jeder bestätigten Beobachtung entsteht ein Auftritt von 2,5 Sekunden davor bis 2,5 Sekunden danach, begrenzt auf das Fenster und die Mittelpunkte zu den Nachbarn. So werden keine Auftritte über große ungesampelte Lücken extrapoliert; zwischen weit auseinanderliegenden Stichproben können sichtbare Lücken bleiben. Kurze Schnitte zwischen zwei Stichproben werden nicht erkannt.
- Ein Fenster mit mindestens einem Auftritt wird **30 Tage**, eines ohne Treffer **24 Stunden** nicht automatisch erneut vorgemerkt. Ein Administrator kann ein Fenster ohne Treffer mit **Minute prüfen** erneut vormerken. Ein unverändertes gültiges Ergebnis liefert bei erneutem manuellen Anfordern HTTP 204. Änderungen an `faceThreshold`, `faceFfmpeg`, `faceRecognition` oder den Referenzquellen verwerfen alle Gesichtsfenster; ein erneutes Anfordern merkt sie neu vor.
- **404** bedeutet, dass die Fassung nicht über Bibliotheksfreigabe und Katalog aufgelöst werden kann: etwa bei nicht freigegebener Bibliothek, deaktiviertem Plugin, ungültigen Einstellungen oder unbekannter ID. **409** bedeutet, dass die Fassung aufgelöst wurde, die Gesichtserkennung aber nicht verfügbar ist: Funktion nicht aktiviert, Einrichtung fehlt, weder lokale Besetzung noch – bei vollständiger TMDB-Referenzfreigabe und vorhandenen Anzeige-Credits – TMDB-Zusatzpersonen als Kandidaten, Shortcut/keine lokale Datei oder vorhandene Zeitachse. Fehlen nutzbare Referenzen oder sind alle Referenzbilder ungeeignet, wird das Fenster trotzdem ausgeführt und zählt ohne Treffer als geprüft. **400** bedeutet eine Position außerhalb der Laufzeit. **401/403** entstehen durch fehlende Anmeldung oder fehlende Administratorrechte.

## Last, Datenschutz und Sicherheit

- **Lokale Verarbeitung.** Der Worker läuft als separater Prozess unter dem Jellyfin-Dienstkonto. Er wird als einzelner Verbraucher vom Hintergrunddienst gestartet, höchstens einmal gleichzeitig betrieben und nach 90 Sekunden Leerlauf beendet. Der Worker erhält lokale Dateipfade zu Referenzbildern und Trickplay-Kacheln; optionale FFmpeg-Einzelbilder werden als Base64-Inhalt in der JSON-Anfrage über die Standardeingabe des Kindprozesses übergeben. Nichts davon geht über das Netzwerk. Der Worker erhält eine auf wenige Systemvariablen reduzierte Umgebung, läuft ohne Shell, mit `-I -B -u` und abgesenkter Prozesspriorität. Sein Fehlerausgabestrom wird verworfen und nicht protokolliert.
- **Referenzbilder auf der Platte.** Operator- und TMDB-Referenzen sowie die Kopien von Jellyfin- und Altbestandsbildern liegen als Bilddateien unter `<DataPath>/smart-xray/references/`; die Originale in Jellyfin bzw. unter `portraits/` bleiben an ihrem Ort. Die Zuordnung (Identität, Herkunft, Rechte, Ablauf, Prüfsumme, Größe, Notiz) steht in der Tabelle `face_references`. Die Referenzbilder sind personenbezogene Daten und gehören in den geschützten Serverbereich und in ein kontrolliertes Backup.
- **Keine Biometrie in der Datenbank.** Gesichtsmerkmale (128-dimensionale SFace-Vektoren) existieren nur im Arbeitsspeicher des Workers. Referenzbilder werden für den Abgleich eingelesen und als Dateien gespeichert, aber nicht in die Datenbank geschrieben; Einbettungen werden nicht persistiert. Videos, Gesichtsausschnitte und Videobilder werden weder dauerhaft gespeichert noch an die API, den Katalogdienst oder Dritte gesendet. In SQLite stehen Fensterstatus, Zeitpunkte, Besetzungsschlüssel, Kosinuswert, Quellenbezeichnung sowie die Referenz-Metadaten. Die SQLite-Datei und Sicherungen enthalten damit personenbezogene Rückschlüsse (wer wann zu sehen ist) und gehören in den geschützten Serverbereich. Die Modell-Hashes werden beim Worker-Start geprüft; der Worker liefert nur Schlüssel, Trefferwerte, Zeitpunkte und Verwertbarkeit zurück. Der Elternprozess validiert die Antwort.
- **Netzwerk.** Zur Laufzeit baut die Gesichtserkennung selbst keine Netzwerkverbindung auf; der Worker-Code enthält keine Netzwerkaufrufe, eine Netzwerkisolation auf Betriebssystemebene ist nicht implementiert. Jellyfin kann ein Personenbild im Auftrag der Referenzbeschaffung über `ConvertImageToLocal` aus dem Netz holen, wenn Jellyfin dies für das Bild vorsieht. TMDB-Referenzen werden ausschließlich vom Serverprozess und nur bei bestätigter Freigabe abgerufen. Die üblichen Regeln für den Szenenkatalog und FFmpeg bleiben getrennt.
- **Rechte und Zugriff.** Die manuelle Anfrage, Referenzverwaltung und TMDB-Referenzabrufe sind Administratoren vorbehalten (`RequiresElevation`). Die Anzeige bleibt an die Jellyfin-Benutzerfreigabe und die Fassungsprüfung gebunden. Antworten und Logs enthalten keine Schlüssel, Tokens, Bildpfade oder Bildbytes. Die Ablage darf nur von vertrauenswürdigen Betreibern beschrieben werden. Aus Porträts oder Metadaten werden keine URLs geöffnet (außer der kontrollierten TMDB-Beschaffung).
- **Ressourcenkontrolle.** `faceRamMb` (256–2048 MiB, Standard 512) begrenzt das Budget des Workers und die Größe eines dekodierten Trickplay-Bogens. Der Prozess überwacht sich selbst und wird zusätzlich vom Elternprozess überwacht; bei Überschreitung oder Timeout wird der Prozessbaum beendet. Das sind weiche Grenzen für den Worker, keine Zusicherung für den gesamten Jellyfin-Prozess, Treiberspeicher oder VRAM. Modellinferenz läuft auf der CPU; die Hardwareoption betrifft nur den optionalen FFmpeg-Rückfall. Der Worker begrenzt die Zahl der Threads, die Gesichtszahl je Bild (höchstens acht), die Referenzbilder (höchstens 64 von höchstens 64 Schauspielern) und die eingebetteten Referenzvektoren (bis 96 im Speicher). Es gibt keine zusätzliche künstliche Pausenzeit innerhalb der Inferenz. Während der Wiedergabe wird deshalb ein Thread verwendet.
- **Biometrie/DSGVO.** Die Verarbeitung von Gesichtsbildern und -merkmalen zum Gesichtsabgleich kann besondere Kategorien personenbezogener Daten betreffen (Art. 9 DSGVO). Lokale Verarbeitung, fehlende Einbettungs-Persistenz und fehlende Übertragung von Gesichtsdaten an Dritte sind risikomindernd, aber keine Freistellung. Die rechtliche Einordnung (Rechtsgrundlage, Privat-/Haushaltsausnahme, Transparenz, Rechte der abgebildeten Personen) ist ein offener Punkt und obliegt dem Betreiber; diese Doku ist keine Rechtsberatung.
- **Modelllizenzen.** Die Modelle werden nicht mit dem Plugin weitergegeben. Beim Betrieb gelten die Bedingungen der Modelldateien. Eine kommerzielle oder öffentliche Nutzung sollte der Betreiber selbst rechtlich prüfen; die Angabe in dieser Doku ersetzt keine Rechtsberatung.

## Fehlerbehebung

| Befund | Mögliche Ursache und Maßnahme |
|---|---|
| **Gesichtserkennung: Einrichtung fehlt** | `SMARTXRAY_FACE_HOME` fehlt im Dienst oder zeigt auf das falsche Ziel; Jellyfin nach dem Setzen neu starten. Die systemd-Konfiguration mit `systemctl cat jellyfin` prüfen und die Wirkung im Dashboard kontrollieren; keine vollständige Dienstumgebung ausgeben. Im Ziel müssen `venv/bin/python` (Windows: `venv\Scripts\python.exe`), `models/` mit beiden Dateien und das vom Plugin mitgelieferte `face-worker/worker.py` vorhanden sein. Die Verwaltung prüft nur das Vorhandensein; die Initialisierung prüft der Worker. `faceReady` ist keine Erfolgsgarantie für einen Lauf. |
| **Einrichtung fehlt trotz Dateien** | Der Dienstbenutzer darf `venv/` oder `models/` nicht lesen/ausführen, das Ziel ist ein relativer oder leerer Pfad, oder der Server wurde nicht neu gestartet. Prüfungen aus dem Ubuntu-Abschnitt wiederholen. Unter Windows braucht der Dienst eine Maschinen-Systemvariable und einen Neustart. |
| **404 bei „Minute prüfen“** | Die Fassung ist für den angemeldeten Benutzer nicht auflösbar: Bibliothek nicht freigegeben, Plugin deaktiviert, Einstellungen ungültig, Fassung entfernt oder fehlende Rechte. Bibliotheksfreigabe und Einstellungen prüfen. |
| **409 bei „Minute prüfen“** | Die Fassung wurde aufgelöst, aber die Gesichtserkennung ist nicht verfügbar: Funktion nicht aktiviert oder nicht eingerichtet, keine Kandidaten (weder lokale Besetzung noch bei vollständiger TMDB-Referenzfreigabe TMDB-Zusatzpersonen), Fassung ist ein Shortcut oder keine lokale Datei, oder es gibt bereits Szenen. Bei vorhandenen Szenen ist 409 gewollt: Der Import hat Vorrang. |
| **202, aber keine Treffer** | Der Worker konnte keine ausreichend bestätigten Treffer erzielen. Im Bereich **Gesichtsreferenzen** prüfen, ob nutzbare Referenzen vorhanden sind und ob der Worker Gruppenbilder oder ungeeignete Ausschnitte überspringt. Bei fehlenden oder unlesbaren Trickplay-Bildern die Option **Bei fehlenden Trickplay-Bildern FFmpeg verwenden** aktivieren oder in Jellyfin Trickplay erzeugen. Porträtqualität, Schwelle, Bildausschnitt und Abstand der Stichproben prüfen. Ein geprüftes Fenster ohne Treffer ist kein Fehler und erscheint in der Statistik. |
| **Schauspieler ohne Referenz** | Im Bereich **Gesichtsreferenzen** die angezeigten Gründe prüfen. `jellyfin_disabled`: Quelle ist ausgeschaltet. `jellyfin_image_missing`: kein lokales Jellyfin-Porträt und kein Altbestand. `tmdb_*`: TMDB-Quelle, Freigabe oder Schlüssel fehlt, oder TMDB hat kein Porträt. Bei `no_references` eine Referenz hochladen oder eine Quelle aktivieren. |
| **„Referenz hochladen“ ohne Wirkung** | Die Pflichtbestätigung fehlt, die Datei ist kein JPEG/PNG/WebP, größer als 8 MiB oder verlinkt, oder die Grenze von 8 Referenzen ist erreicht. Serverfehler 400/413/409/404 prüfen. |
| **„TMDB-Referenzen laden“ ist deaktiviert** | TMDB-Referenzen sind ausgeschaltet, die schriftliche TMDB-Freigabe ist nicht bestätigt (`SMARTXRAY_TMDB_FACE_REFERENCES=1` fehlt), oder der TMDB-Schlüssel fehlt. Die Oberfläche nennt den Grund. Ohne Freigabe erfolgt kein Abruf. |
| **Alte positive Treffer verschwinden nach Referenzänderung** | Gewollt: Nach erfolgreichem Upload, Löschen, TMDB-Abruf oder geänderter Quellenfreigabe werden alle Gesichtsfenster verworfen. Fenster erneut prüfen. **Gesichtsergebnisse verwerfen** löscht keine Referenzen. |
| **Referenzbild wird nicht verwendet** | Der Worker akzeptiert nur Bilder mit genau einem Gesicht ausreichender Zuverlässigkeit. Gruppenbilder, sehr kleine Gesichter oder ungeeignete Ausschnitte werden übersprungen. Ein anderes, frontales Einzelporträt hochladen. Das Dashboard markiert solche Bilder nicht als unbrauchbar. |
| **TMDB-Referenzen werden nach 150 Tagen nicht mehr genutzt** | Gewollt: Abgelaufene TMDB-Referenzen werden nicht verwendet und bereinigt. Bei weiterhin gültiger Freigabe im Dashboard erneut **TMDB-Referenzen laden**. |
| **„Alle TMDB-Referenzen löschen“ schlägt fehl** | 401/403: Adminrechte fehlen. 404: Server/Plugin unterstützt die Route nicht (Plugin aktualisieren). Sonst Serververbindung und Adminrechte prüfen. Die Aktion ist auch ohne TMDB-Freigabe und Schlüssel möglich; sie entfernt nur TMDB-Referenzen und setzt alle Gesichtsfenster zurück. |
| **Geändertes Jellyfin-Porträt oder Altbestandsbild wirkt nicht** | Gewollt in 0.4.0.0: Jellyfin- und Altbestandsbilder werden nur einmalig als verwaltete Kopie übernommen. Für eine Aktualisierung die betreffende Zeile in `face_references` und die Datei unter `references/` bei gestopptem Dienst entfernen; siehe [Deaktivieren, aktualisieren und zurückbauen](#deaktivieren-aktualisieren-und-zurückbauen). |
| **Worker startet nicht / Einrichtung wurde als vorhanden gemeldet** | Auf dem Server den Smoke-Test ausführen: `printf '%s\n' '{"portraits":[],"frames":[],"threshold":0.55,"margin":0.1}' \| /opt/smart-xray/face/venv/bin/python -I -B -u /pfad/plugin/face-worker/worker.py --models /opt/smart-xray/face/models --threads 1 --memory-mb 512`. Erwartet wird `{"ok":true,...}`. Fehler treten meist bei falscher Architektur, fehlenden Systembibliotheken für OpenCV, falschem Python oder Modell-Hash auf. Das Plugin protokolliert absichtlich nur die Fehlerart (`Smart X-Ray face window failed`), nicht den Worker-Inhalt oder lokale Pfade. |
| **OpenCV-Modul oder venv fehlt** | Auf Ubuntu `python3-venv` installieren und das Setup erneut ausführen. Prüfen, ob der `python3`-Interpreter unterstützt wird (3.10–3.14) und zur Architektur der Pakete passt. Das Skript nutzt ausschließlich Binärpakete mit Hashes; es wird nichts aus Quellen gebaut. |
| **Modell-Download schlägt fehl** | Internetzugang, Proxy oder GitHub-LFS-Medienhost prüfen. Die `raw.githubusercontent.com`-URLs sind ungeeignet (LFS-Zeiger). Alternativ den manuellen Download mit den genannten SHA-256-Werten verwenden. |
| **Speicher-/Zeitbudget überschritten** | `faceRamMb` erhöhen oder weniger speicherhungrige Trickplay-Auflösungen/Titel wählen; während der Wiedergabe ist der Worker absichtlich sparsamer. Parallel laufende Analyseaufträge und Streams berücksichtigen. Bei anhaltenden Timeouts Jellyfin-Log auf die Fehlerart prüfen, nicht auf Worker-Details. |
| **Falsche oder fehlende Zuordnung** | Die Funktion erkennt nur bereits geführte Darsteller mit geeigneten Referenzen. Prüfen, ob die Referenz genau ein Gesicht enthält, ob die Person der richtigen Rolle zugeordnet ist und ob die Schwelle zu streng ist. Bei Trickplay können abweichende Bildausschnitte, Untertitel, Logos, Masken und große Zeitabstände die Trefferquote senken. Der Kosinuswert ist keine Prozentangabe. |
| **Neue Porträtdatei wird nicht verwendet** | Die Person muss in der Jellyfin-Besetzung der Fassung geführt sein und eine gültige Personen-ID haben; die Datei muss unter `<Jellyfin-DataPath>/smart-xray/portraits/<32-hex>.jpg` liegen, regulär und lesbar sein. Wird sie erstmals übernommen, entsteht eine verwaltete Kopie; spätere Änderungen werden nicht automatisch übernommen (siehe oben). Nur bei vorhandener Jellyfin-Besetzung und nach Neustart ggf. Statistik aktualisieren. |

## Deaktivieren, aktualisieren und zurückbauen

- **Referenzquelle vorübergehend aus:** In der Verwaltung **Jellyfin-Porträts und Altbestand als Referenzen verwenden** abwählen und speichern; die Quelle ist dann für den Abgleich wirkungslos. Alle Gesichtsfenster werden verworfen. `SMARTXRAY_TMDB_FACE_REFERENCES=1` aus der Dienstkonfiguration entfernen und die Einstellung `FaceTmdbReferences` ausschalten; danach keine TMDB-Referenzabrufe mehr. Ein Entzug der Umgebungsvariablen wirkt erst nach einem Neustart; beim Start entfernt der Dienst abgeschlossene Fenster mit Treffern zu TMDB-Zusatzpersonen, lokal erkannte Treffer bleiben. TMDB-Anzeige und Gesichtserkennung selbst bleiben separat schaltbar.
- **Vorübergehend aus (Gesichtserkennung):** In der Verwaltung **Lokale Gesichtserkennung aktivieren** abwählen und speichern. **Alle** Gesichtsfenster werden verworfen; es bleiben keine alten Schätzungen erhalten. Nach erneutem Aktivieren müssen Fenster neu geprüft werden. Referenzen und Einstellungen bleiben erhalten.
- **Referenzen löschen:** Einzelne Operator-/TMDB-Referenzen über **Löschen** entfernen; Jellyfin-/Altbestandsreferenzen sind schreibgeschützt. Alle TMDB-Referenzen lassen sich über **Alle TMDB-Referenzen löschen** bzw. `POST /SmartXRay/References/Tmdb/Delete` entfernen. Für eine vollständige Löschung aller gespeicherten Referenzen Jellyfin stoppen, `<DataPath>/smart-xray/references/` entfernen und die Tabelle `face_references` in `cache.db` leeren (z. B. mit SQLite-Werkzeugen bei gestopptem Dienst). **Gesichtsergebnisse verwerfen** verwirft alle Fenster, aber keine Referenzen. Den Altbestand `<DataPath>/smart-xray/portraits/` nur nach eigener Prüfung entfernen; er wird nicht von Smart X-Ray verwaltet.
- **Jellyfin-/Altbestandsreferenz aktualisieren:** Bei gestopptem Dienst die betreffende Zeile in `face_references` löschen und die zugehörige Datei unter `references/` entfernen. Beim nächsten Bedarf wird das aktuelle Jellyfin-Bild bzw. der Altbestand erneut als Kopie übernommen. Ein Dashboard-Knopf dafür existiert in 0.4.0.0 nicht.
- **TMDB-Kündigung / Widerruf:** Verlangt TMDB die Löschung aller TMDB-Inhalte, sind zusätzlich der TMDB-Anzeige-Cache (`<DataPath>/smart-xray/tmdb/portraits/`, Tabelle `tmdb_cache`) und alle TMDB-Referenzen zu löschen. Die TMDB-Referenzen lassen sich mit **Alle TMDB-Referenzen löschen** im Referenzbereich entfernen – auch ohne Freigabe (entspricht `POST /SmartXRay/References/Tmdb/Delete`; alternativ `source='tmdb'` in `face_references` samt Dateien bei gestopptem Dienst). Sicherungen bereinigen und den Schlüssel widerrufen. Das Plugin erkennt eine Kündigung nicht automatisch; siehe [TMDB.md](TMDB.md#löschung-und-rückbau).
- **Worker dauerhaft entfernen:** Zuerst die Funktion im Dashboard ausschalten und Jellyfin stoppen. Danach das Einrichtungsziel (standardmäßig `/opt/smart-xray/face`) entfernen und `SMARTXRAY_FACE_HOME` aus der Dienstkonfiguration nehmen. Der Plugin-Ordner kann anschließend wie in [INSTALL.md](../INSTALL.md) beschrieben entfernt werden. Gespeicherte Schätzungen und Referenzen bleiben wie andere lokale Daten bestehen; für eine vollständige Löschung die Datei bzw. das Datenverzeichnis nach einer Sicherung entfernen. Die Modell- und Python-Lizenzen gelten unabhängig davon.
- **Aktualisieren:** Neues Plugin-Archiv installieren und Jellyfin neu starten. Die Worker-Einrichtung (venv, Modelle, `SMARTXRAY_FACE_HOME`) bleibt gegenüber 0.3.0.0 unverändert und muss nicht wiederholt werden; das Setup-Skript kann bei Bedarf erneut ausgeführt werden (es prüft die Modelle anhand ihrer Hashes und installiert die fixierten Pakete). Die Datenbankmigration ergänzt `face_references` additiv (`user_version=4`); vorhandene Zeitachsen, Korrekturen, Gesichtsfenster und der TMDB-Anzeige-Cache bleiben erhalten. Bei einem Konflikt mit einem alten Plugin-Ordner nur eine Kopie derselben Plugin-ID belassen. Vor dem Upgrade sichern; ein Rückbau auf 0.3.0.0 ist nicht als unterstützter Weg geprüft.

## Nachweis und Grenzen dieser Lieferung

- **Teststand.** Im abschließenden Lauf: **106/106 .NET-Tests bestanden** mit gesetztem `X_RAY_FFMPEG` und `SXR_FACE_PROOF_HOME`/`SXR_FACE_PROOF_SCRIPT` (ohne diese Variablen 103 bestanden, 3 umgebungsabhängig übersprungen), **16/16 Python-Tests** mit Fixtures (12 Offline-/Protokoll- und 4 Modellinferenztests; ohne Fixtures 12 bestanden, 4 übersprungen), **33/33 DOM-Tests**; der Jellyfin-Integrationstest einschließlich Web-Browser-E2E ist vollständig grün (FFmpeg- und Trickplay-Treffer, Serienfolge, Referenz-API inklusive Rechte, Upload, Löschen, Gates und Reset, Hover-Panel). Einzelheiten und Grenzen stehen im [Änderungsbericht 0.4.0.0](Änderungsbericht-0.4.0.0.md#tests-und-nachweise).
- **Einrichtung.** Die Einrichtungsskripte wurden am 28.12.2026 unter Windows x64 mit CPython 3.12.14 in frischen Zielverzeichnissen getestet: venv-Erstellung, Installation der gehashten Pakete, Modell-Downloads von den gepinnten LFS-Medien-URLs, Größen- und SHA-256-Prüfung, Worker-Smoke-Test und ein idempotenter zweiter Lauf; `setup.sh` zusätzlich unter Git Bash. Ein vorhandenes Modell, das durch einen 131-Byte-LFS-Zeiger ersetzt wurde, lehnten beide Skripte ab. Ein nativer Ubuntu-Lauf der Skripte steht aus. Die Worker-Einrichtung ist gegenüber 0.3.0.0 unverändert.
- **Referenzspeicher.** Tests prüfen die additive Migration auf `user_version=4`, die Pflicht zur Rechtebestätigung, Größen- und Formathärtung, die 8er-Grenze pro Identität, Ablauf, Löschen und Invalidierung.
- **Kandidaten.** Tests prüfen Mehrfach-Credits, Jellyfin-Lokalisierung, deaktivierte Quelle, Altbestand, TMDB-ID-Mapping, TMDB-Extra-Kandidaten nur bei vollständiger Freigabe und die Grenzen 64 Referenzen/64 Schauspieler.
- **TMDB-Referenzen.** Tests prüfen mit einem Fake-HTTP-Handler, dass ohne Umgebungsfreigabe oder Quelle kein HTTP erfolgt, mit Freigabe höchstens 6 Bilder geladen werden, die 150-Tage-Grenze gilt, die Ablage getrennt ist und der Anzeige-Cache nicht gelesen wird. Es werden **keine echten Anfragen an TMDB** gesendet; ein Live-Lauf mit echtem Schlüssel und realer schriftlicher Freigabe ist nicht Teil der automatisierten Tests. Die Software prüft die Freigabe nicht.
- **Worker.** .NET- und Python-Tests prüfen mehrere Referenzen pro Schauspieler, die Maximum-Aggregation pro Schauspieler, die Marge zwischen Schauspielern, gemischte und doppelte Schlüssel, Grenzen, Protokoll- und Speicherkontrolle sowie die echte Modellinferenz mit lokalen Testbildern.
- **Anzeige und UI.** Tests prüfen TMDB-Extras als geschätzte Treffer mit Attribut, lokale/importierte Zuordnung, keinen falschen Namen ohne oder bei zweifelhafter Referenz, Quellen-/Rechtehinweise, Rechtebestätigung, Upload/Löschen und die Abwesenheit von Pfaden und Geheimnissen in Antworten und Logs.
- **End-to-End.** Mit zugelassenen Fixtures werden mindestens ein bestätigter Treffer, ein Negativfall ohne Referenz und ein widersprüchlicher Fall ohne Namen geprüft. Die Fixtures sind synthetisch bzw. lokal zugelassen; sie belegen die technische Funktion, nicht die Trefferquote an realen kommerziellen Filmen und Serien.
- **Nicht geprüft / offen.** Keine kalibrierte Genauigkeitsmessung; kein Live-TMDB-Lauf; keine Prüfung der Rechte an Bildern oder der schriftlichen TMDB-Freigabe; keine rechtliche Prüfung der DSGVO-Einordnung; kein nativer Ubuntu-/systemd-Lauf der Skripte in dieser Lieferung. Weitere Testzahlen und Grenzen stehen im [Änderungsbericht 0.4.0.0](Änderungsbericht-0.4.0.0.md#tests-und-nachweise); rechtliche und technische Grenzen der TMDB-Anbindung in [TMDB.md](TMDB.md).
- Es werden bewusst keine unbekannten Gesichter geclustert, keine Namen aus dem Bild gelesen, keine Rollen aus einem Porträt geraten, keine Sprache aus dem Gesicht abgeleitet und keine Zeitachse über unsichere Lücken extrapoliert.

## Kurzer manueller Test

```bash
# 1. Worker direkt prüfen (nach der Einrichtung)
printf '%s\n' '{"portraits":[],"frames":[],"threshold":0.55,"margin":0.1}' | \
  /opt/smart-xray/face/venv/bin/python -I -B -u \
  "/var/lib/jellyfin/plugins/Smart X-Ray_0.4.0.0/face-worker/worker.py" \
  --models /opt/smart-xray/face/models --threads 1 --memory-mb 512

# 2. Nach Aktivierung im Dashboard ein Fenster anfragen (Token und Basis-URL anpassen)
curl -sS -o /dev/null -w '%{http_code}\n' -X POST \
  -H 'Authorization: MediaBrowser Client="Test", Device="Test", DeviceId="test", Version="1", Token="<token>"' \
  'http://127.0.0.1:8096/SmartXRay/Items/<itemId>/Faces?positionMs=87000'

# 3. Referenzstatus eines Titels prüfen (nur Metadaten, keine Pfade/Secrets)
curl -sS -H 'Authorization: MediaBrowser Client="Test", Device="Test", DeviceId="test", Version="1", Token="<token>"' \
  'http://127.0.0.1:8096/SmartXRay/Items/<itemId>/References'
```

Die Antwort des Workers erwartet `{"ok":true,"referenceCount":0,"frames":[]}`. Die HTTP-Antwort auf die Fensteranfrage ist 202 (vorgemerkt), 204 (bereits geprüft) oder ein Fehlercode gemäß Tabelle. Die Python-Tests liegen im Quellarchiv unter [`face-worker/test_worker.py`](../face-worker/test_worker.py).
