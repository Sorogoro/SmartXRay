[English](Änderungsbericht-0.4.1.0.en.md) · **Deutsch** · [Zur Startseite](../README.de.md)

# Änderungsbericht Smart X-Ray 0.4.1.0

**Version:** 0.4.1.0 (Basis 0.4.0.0) · **Stand:** 28.12.2026 · **Status:** Release-Kandidat, noch nicht veröffentlicht

Dieser Bericht beschreibt die Nachbesserung gegenüber 0.4.0.0: warum sie nötig war, was sich ändert, welche Rechts- und Herkunftsgrenzen gelten und welche Nachweise vorliegen. Er ist eine technische und organisatorische Einordnung, **keine Rechtsberatung**. Die rechtliche Bewertung von Referenzbildern, TMDB-Nutzung und biometrischer Verarbeitung bleibt Aufgabe des Betreibers und gegebenenfalls qualifizierter Beratung.

> **Veröffentlichungsstand.** 0.4.1.0 ist ein Release-Kandidat. Paket, Manifest und Prüfsummen wurden lokal gebaut; ein Tag `v0.4.1.0`, ein Push und eine Veröffentlichung sind zum Redaktionsschluss nicht erfolgt. Die konkreten MD5-/SHA-256-Werte stehen in `repository/manifest.json` und `repository/SHA256SUMS`, nicht in dieser Doku. Die 0.4.0.0-Historie und der [Änderungsbericht 0.4.0.0](Änderungsbericht-0.4.0.0.md) bleiben unverändert erhalten.

## Kurzfassung

0.4.1.0 behebt Schwächen, die der 0.4.0.0-Stand bei Abrufsteuerung, Gates, Herkunft und Bereinigung offenließ:

- **TMDB-Abruf wird wiederholbar und fair:** Ein persistenter Abrufstatus (`face_reference_fetches`) rotiert leere Galerien aus der 16er-Auswahl, fährt Teilabrufe nach einem Cooldown auf und verhindert, dass dieselben Kandidaten bei jedem Klick erneut kontaktiert werden. Neu sind 60 s Gesamtbudget je Aufruf, 24-h-Cooldown für leere/404-Galerien und 1 h für unvollständige Bilddownloads.
- **Kein TMDB-Extra ohne Anzeige:** Gecachte Anzeige-Credits erzeugen nur noch dann TMDB-Zusatzkandidaten, wenn die TMDB-Anzeige aktiv **und** das Face-Gate vollständig offen ist. Beim Abschalten der Anzeige und beim Start werden abgeschlossene Fenster mit `tm-`-Treffern verworfen.
- **Herkunftsspur:** `face_windows` speichert je Akteursschlüssel die verwendeten Quellenlabels. Beim Start werden abgeschlossene Fenster mit Treffern entfernt, die auf einer deaktivierten Quelle beruhen; Altzeilen ohne Herkunft werden dann konservativ entfernt.
- **Trickplay korrigiert:** Kachelintervalle über 12 s können die Bestätigungsregel 0,5–12 s nicht erfüllen und werden nicht als nutzbare Belege verwendet. Der optionale FFmpeg-Fallback kann greifen; ohne FFmpeg kann das Fenster ohne Treffer enden. 10 s bleibt nutzbar, 12 s ist die Grenze.
- **Bereinigung im Hintergrund:** Abgelaufene TMDB-Referenzen (150 Tage) werden beim Start und im Hintergrund-Worker (gedrosselt, etwa alle zehn Minuten) samt Dateien entfernt; wurden Referenzen entfernt, werden alle abgeschlossenen Fenster verworfen. Kein Vollscan.
- **API/UI klarer:** `Result.estimated` kennzeichnet lokale Gesichtstreffer. Die Referenzansicht enthält `windows` mit Fensterzählern, Befund, nutzbaren Referenzbildern und Beobachtungen. Neue Gap-Codes `tmdb_not_fetched` und `tmdb_fetch_pending`; Labels und Warnungen verwenden „Selbstauskunft“ statt „Freigabe erteilt“; die Upload-Bestätigung warnt bei TMDB-Inhalten vor einer Umgehung.
- **Bessere TMDB-Bildauswahl:** Profilmetadaten (Bildmaße, Bewertung, Hochformat) werden ausgewertet; zu kleine Bilder unter 100 px werden verworfen, bessere/hochformatige Profile zuerst, bis zu 6 Bilder in `h632`.
- **Rechtlich präziser:** Die TMDB-API-Bedingungen untersagen ML/KI-Nutzung und sehen dafür keine Standardfreigabe vor. Formulierungen wie „nur zulässig mit Freigabe“ wurden durch „nur bei ausdrücklicher schriftlicher Sondervereinbarung außerhalb der Standard-API-Bedingungen; Software prüft sie nicht; Umgebungsvariable ist Selbstauskunft“ ersetzt. Ergänzt sind Ableitungen/Embeddings, indirekte Herkunft, vollständige Löschung samt Sicherungen und die Attributionslücke bei Playern/Drittclients.

Die 0.4.0.0-Funktionen (Referenzverwaltung, Rechtebestätigung, 8er-Limit, 64/64-Abgleich, 150-Tage-Frist, Gate) bleiben erhalten. **Nicht** eingeführt wurden eine automatische TMDB-Zweifelsabfrage, Embedding-Persistenz oder Gesichts-Clustering.

## Ausgangslage und Ursachen

Der 0.4.0.0-Stand hatte die Referenzverwaltung eingeführt, ließ aber mehrere Lücken, die im Betrieb und bei der Prüfung auffielen:

1. **Wiederholte Fehlversuche blockierten Fortschritt.** Ein Aufruf kontaktierte die ersten 16 Kandidaten. Hatten diese keine TMDB-Porträts, wurden sie beim nächsten Klick erneut kontaktiert; spätere Kandidaten kamen nie an die Reihe. Ein unvollständiger Galerie-Download mit z. B. 2 von 6 Bildern galt zudem als „fertig“ und wurde nicht aufgefahren.
2. **Schlüsselkorrektur half nicht sofort.** Die 24-Stunden-Auth-Sperre hing nur an der Quellbezeichnung. Ein korrigierter Schlüssel konnte nach einem Neustart weiter blockiert sein. Die Sperr-Zeile enthielt zwar keinen Schlüssel, band die Sperre aber nicht an das konkrete Credential.
3. **Anzeige-aus war kein Gate für TMDB-Extras.** Bei vollständigem Face-Gate konnten gecachte Anzeige-Credits auch dann `tm-`-Zusatzkandidaten erzeugen, wenn die TMDB-Anzeige ausgeschaltet war.
4. **Herkunft fehlte.** Gespeicherte Treffer enthielten nur die Bildquelle (Trickplay/FFmpeg), aber nicht, aus welchen Referenzquellen sie entstanden waren. Nach Entzug einer Quelle ließ sich nicht gezielt entfernen, was auf ihr beruhte.
5. **Ablaufbereinigung hing an einer Auflösung.** Die 150-Tage-Frist wurde nur bei einer Referenzauflösung durchgesetzt. Wurde lange kein Titel geöffnet, blieben abgelaufene TMDB-Bilder auf der Platte.
6. **Trickplay-Belege waren zu großzügig.** Kacheln mit Intervall bis 30 s wurden akzeptiert, obwohl zwei Beobachtungen für einen Treffer 0,5–12 s auseinanderliegen müssen. Ein 15-s-Raster konnte nie bestätigen.
7. **Befunde waren unsichtbar.** Ein Fenster ohne Treffer zeigte nicht, ob Referenzbilder ungeeignet waren, keine Trickplay-Bilder vorlagen oder die Belege nicht für zwei bestätigende Beobachtungen reichten.
8. **Rechtliche Formulierungen waren zu optimistisch.** „Nur zulässig mit Freigabe“ konnte suggerieren, TMDB biete dafür einen Standardweg. Tatsächlich untersagt §1.C die ML/KI-Nutzung und sieht keine Standardfreigabe vor; das Plugin prüft nichts. Zudem fehlten Aussagen zu Ableitungen, indirekter Herkunft, vollständiger Löschung und zur Attributionslücke außerhalb des Admin-Bereichs.

## Änderungen im Einzelnen

### 1. Persistenter Abrufstatus und faires Rotieren

- **Schema 5.** Die additive Tabelle `face_reference_fetches` speichert je Identität `attempted`, `lastAttempt`, `retryAfter`, `profiles` (Zahl gültiger TMDB-Profile, `-1` wenn unbekannt) und `lastSaved`. Sie enthält keine Schlüssel, Bilder, Pfade oder biometrischen Werte. `PRAGMA user_version` wird auf 5 gesetzt.
- **Auswahl.** Je Aufruf werden höchstens 16 Kandidaten mit TMDB-ID kontaktiert, die weniger als 6 gültige TMDB-Referenzen und weniger als 8 Referenzen insgesamt haben. Kandidaten ohne nutzbare Referenz stehen vorn; danach zählen fehlende Versuche vor bereits versuchten, lokale Besetzung vor TMDB-Zusatzpersonen und ältere Versuche zuletzt.
- **Cooldowns und Top-up.** Leere oder 404-Galerien warten 24 Stunden. Unvollständige Bilddownloads (weniger gespeicherte Bilder als die Galerie hergibt) warten 1 Stunde und werden danach aufgefahren; sie gelten bis dahin nicht als fertig. Transport-, Rate-Limit- und Auth-Fehler brechen den Lauf ab; ein 401/403 setzt keinen zusätzlichen Personen-Cooldown, sondern nur die gemeinsame 24-Stunden-Sperre. Ein Aufruf hat 60 s Gesamtbudget, je Person 30 s, je Bild 10 s.
- **Auth-Sperre.** Die `__auth__`-Zeile speichert einen SHA-256-Hash aus Quellenbezeichnung und Schlüssel (`Quelle:Hash`), keinen Klartext und nicht mehr nur die Quelle. Ein korrigierter Schlüssel wird nach einem Neustart sofort versucht; ein erfolgreicher Abruf löscht die Sperre. Die Hash-Angabe wird als serverinternes Metadatum behandelt.
- **Antwort und Oberfläche.** Die Route liefert zusätzlich `contacted`, `waiting` und `retryAfterSeconds`; die Verwaltung zeigt „kontaktiert“ und „warten“ mit frühestmöglicher Wiederholung. Einzelne TMDB-Referenzen zu löschen setzt den Abrufstatus der Identität zurück; der Batch-Knopf leert die Abruftabelle.
- **Bewusste Grenze.** Vollständige Galerien werden nicht automatisch periodisch neu geladen. Erst Löschen oder Ablauf einer Referenz macht die Identität wieder abrufbar. Die Rotation ist best-effort und kein garantierter Vollabgleich aller Kandidaten in einem Lauf.

### 2. Gate-Korrektur: TMDB-Extras nur bei Anzeige und offenem Face-Gate

Gecachte Anzeige-Credits erzeugen nur noch dann `tm-`-Zusatzkandidaten, wenn die TMDB-Anzeige aktiv (`Tmdb=true`) **und** das Face-Gate vollständig offen ist (`FaceTmdbReferences=true`, `SMARTXRAY_TMDB_FACE_REFERENCES=1`, Schlüssel). Lokale Jellyfin-Akteure mit TMDB-ID bleiben Kandidaten und können Referenzen erhalten, auch wenn die Anzeige aus ist. Beim Abschalten der Anzeige werden abgeschlossene Fenster mit `tm-`-Treffern verworfen; beim Start geschieht das ebenfalls, wenn Anzeige oder Gate nicht vollständig offen ist. Die 409-Bedingung für Gesichtsanfragen und die Kandidatenbildung verwenden dasselbe Gate.

### 3. Herkunftsnachweis und konservatives Entfernen

- **`face_windows.ref_sources`** speichert je Akteursschlüssel die Quellenlabels (`operator`, `tmdb`, `jellyfin`, `jellyfin-cache`), die für den Abgleich aufgelöst wurden. Es werden keine Bilder, Pfade, Einbettungen oder Freitexte gespeichert.
- **Beim Start** entfernt der Dienst abgeschlossene Fenster mit Treffern, die auf einer deaktivierten Quelle beruhen (TMDB-Gate zu oder Jellyfin/Altbestand aus). Altzeilen aus 0.4.0.0 ohne Herkunftsangabe werden dann konservativ entfernt. Lokale Treffer ohne TMDB-Herkunft bleiben. Die Bereinigung arbeitet fensterweise: Trifft eine Regel auf mindestens einen Treffer zu (deaktivierte Quelle, fehlende Herkunft oder `tm-`), wird das gesamte abgeschlossene Fenster verworfen; weitere Treffer darin entfallen mit. `tm-`-Extras werden zusätzlich nach der Anzeige-/Gate-Regel verworfen.
- **Grenze der Aussage.** Die Herkunft ist akteursbezogen und konservativ: Sie unterscheidet nicht, welches Einzelbild den Treffer trug. Sie kann daher eine Quelle mitführen, deren Bild nicht tatsächlich in das 64er-Budget passte. Das führt im Zweifel zu mehr Entfernen, nicht zu weniger. Die Fundstelle ist bewusst keine juristische Herkunftsprüfung; siehe [Gesichter.md](Gesichter.md#referenzquellen-und-rechte) und [TMDB.md](TMDB.md#rechtliche-grenzen-und-attribution).

### 4. Trickplay: 12 s als Grenze

Die Bestätigungsregel verlangt zwei Beobachtungen desselben Fensters im Abstand von 0,5–12 s. Kacheln mit Intervall über 12 s können das nicht liefern und werden nicht mehr als nutzbare Trickplay-Belege verwendet. Ein Standard-Trickplay mit 10 s bleibt nutzbar; 12 s ist die Grenze. Der optionale FFmpeg-Rückfall (aktivierte Option `faceFfmpeg`) kann greifen, weil dann weniger als zwei verwertbare Trickplay-Beobachtungen vorliegen. Ohne FFmpeg kann das Fenster ohne Treffer enden. Die Evidenzregeln selbst (Schwelle, Marge 0,10, zwei Beobachtungen, 2,5-s-Ausdehnung) wurden nicht gelockert.

### 5. Periodische Bereinigung der 150-Tage-Referenzen

Abgelaufene TMDB-Referenzen werden jetzt beim Start und danach im Hintergrund-Worker (gedrosselt, etwa alle zehn Minuten) samt Dateien aus `face_references` und `references/` entfernt. Wurden dabei Referenzen entfernt, werden **alle** abgeschlossenen Gesichtsfenster verworfen – auch solche ohne Treffer. Die nächste Auflösung bereinigt weiterhin zusätzlich. Es findet **kein** Bibliotheks- oder Dateivollscan statt. Sicherungen können ältere Kopien enthalten und sind Betreiberaufgabe.

### 6. API, Verwaltung und Befunddiagnose

- **`Result.estimated`.** Die Anzeige-API setzt `estimated: true`, wenn die gelieferten Szeneneinträge aus lokalen Gesichtsschätzungen stammen (einschließlich geschätzter TMDB-Zusatzpersonen); für allgemeine Besetzung und importierte Zeitachsen ist der Wert `false`.
- **`windows` in der Referenzansicht.** Die Titelansicht liefert `pending`, `completed`, `withMatches`, `lastStartMs`, `lastMatches`, `lastSource` sowie `lastOutcome`, `lastReferenceCount`, `lastReferenceTotal`, `lastUsableFrames` und `lastFrameTotal`. Der zuletzt abgeschlossene Fensterbefund wird als kleines Diagnose-JSON in `face_windows.diag` gespeichert (Schema unverändert 5).
- **Befundcodes:** `matched`, `no_confirmation`, `few_observations`, `no_usable_references`, `no_references`, `no_frames`, `cancelled`. Das Dashboard zeigt verständlich z. B. „Befund: Treffer bestätigt“ und „Referenzbilder: 4 von 6 nutzbar“. So lassen sich fehlende Treffer nach Referenzqualität (kein nutzbares Referenzbild), Trickplay/FFmpeg (`no_frames`) und Erkennungslogik/Belegen (`few_observations`, `no_confirmation`) unterscheiden. Die Diagnose enthält keine Bilder, Vektoren, Pfade oder Freitexte und ist keine Anwesenheits- oder Genauigkeitsaussage.
- **Gap-Codes.** Neu sind `tmdb_not_fetched` (noch kein Abrufversuch) und `tmdb_fetch_pending` (Abruf unvollständig oder zurückgestellt). `tmdb_image_missing` bedeutet: letzte Galerie ohne gültige Profile.
- **Rechte- und Warnlabels.** „Freigabe erteilt“ wurde durch „Selbstauskunft gesetzt/fehlt“ ersetzt; die Rechte-Anzeige der TMDB-Referenz lautet „schriftliche TMDB-Freigabe – Selbstauskunft, ungeprüft“. Die Upload-Bestätigung warnt, dass bei TMDB-Inhalten zusätzlich die schriftliche TMDB-Sonderfreigabe erforderlich ist und ein Upload die TMDB-Bedingungen nicht umgeht. Die Oberflächentexte zu Jellyfin/Altbestand nennen ausdrücklich, dass diese Quellen TMDB-Inhalt enthalten können und von den Gates nicht erfasst werden.

### 7. TMDB-Bildauswahl

Die Profilmetadaten aus `/person/{id}/images` (Breite, Höhe, Bewertung) werden ausgewertet. Bilder unter 100 px (sofern Metadaten vorhanden sind) werden verworfen; höher bewertete und hochformatige Profile stehen vorn; ausgewählt werden bis zu 6 Bilder, geladen in `h632`. Fehlen Metadaten, bleibt die Listenreihenfolge maßgeblich. Die Auswahl verbessert die Chance auf ein brauchbares Einzelporträt, garantiert aber keinen Treffer; die Eignung prüft weiterhin der Worker (genau ein Gesicht mit ausreichender Detektorkonfidenz).

### 8. Rechtliche Korrekturen

- **§1.C.** Die [TMDB-API-Bedingungen](https://www.themoviedb.org/api-terms-of-use) untersagen die Nutzung im Zusammenhang mit ML/KI, einschließlich Training, und sehen dafür **keine Standardfreigabe** vor. Die Formulierung „nur zulässig mit Freigabe“ wurde in allen aktuellen Anleitungen ersetzt durch: nur bei ausdrücklicher schriftlicher Sondervereinbarung mit TMDB außerhalb der Standard-API-Bedingungen; die Software prüft sie nicht; `SMARTXRAY_TMDB_FACE_REFERENCES=1` ist Selbstauskunft.
- **Ableitungen und Embeddings.** §1.C untersagt auch Ableitungen/Derivate. Ob Embeddings, Ausschnitte oder ähnliche abgeleitete Nutzungen zulässig wären, ist unklar; die Doku behauptet keine Zulässigkeit. Smart X-Ray persistiert keine Einbettungen und keine Gesichtsausschnitte, was diese Unklarheit nicht beseitigt.
- **Indirekte Herkunft.** TMDB-Inhalte können über Jellyfin-Personenbilder, den Altbestand oder Admin-Uploads in den lokalen Abgleich gelangen. Die TMDB-Gates erfassen diesen Weg nicht. Das ist **keine Umgehung** der Gates, aber ein verbleibendes Rechte- und Vertragsrisiko, das der Betreiber prüfen muss.
- **Löschung.** Bei Widerruf, Kündigung oder unklarer Herkunft müssen **alle** Referenzen samt Dateien und Sicherungen gelöscht werden, nicht nur Zeilen mit `source='tmdb'`. Der Batch-Knopf entfernt nur TMDB-Referenzen; das reicht dafür nicht. Die Schritte stehen in [TMDB.md](TMDB.md#löschung-und-rückbau).
- **Attribution.** API-Clients, die TMDB-Daten anzeigen, müssen TMDB-Logo und Pflichttext selbst dauerhaft sichtbar einbinden. Die dauerhaft sichtbare Attribution ist in Smart X-Ray derzeit **nur im Admin-Bereich** umgesetzt (der Player zeigt sie nur bei TMDB-Inhalten); das ist ein Risiko. Die FAQ-/Terms-Formel bleibt korrekt wiedergegeben: Terms-Wortlaut wird verwendet, die FAQ-Kurzformel weicht ab.

## Bewusst nicht übernommen

- **Keine automatische TMDB-Zweifelsabfrage.** TMDB-Referenzen werden weiterhin nur auf ausdrückliche Admin-Anfrage geladen; eine automatische Anreicherung bei Zweifeln an einem Treffer gibt es nicht.
- **Keine Embedding-Persistenz.** Einbettungen und Gesichtsausschnitte bleiben nur im Arbeitsspeicher des Workers; in SQLite stehen Fenster, Treffer, Herkunfts-/Befundmetadaten und Referenz-Metadaten. Das reduziert das Risiko, ist aber keine rechtliche Freistellung.
- **Kein Gesichts-Clustering.** Unbekannte Personen werden nicht geclustert, keine Namen aus Bildern gelesen, keine Rollen oder Stimmen aus Porträts abgeleitet.
- **Keine automatische Kündigungserkennung und kein Vollscan.** Die Bereinigung reagiert auf Fristen, nicht auf einen Widerruf. Eine vollständige Löschung bleibt Betreiberaufgabe.
- **Keine automatische Aktualisierung von Jellyfin-/Altbestandsbildern.** Die einmalige Übernahme bleibt; spätere Quelländerungen werden nicht erkannt.

## Rechtsgrenzen und offene Punkte

- **TMDB-Sondervereinbarung.** Sie wird nur per Selbstauskunft bestätigt, nicht geprüft. Ob §1.C für Inferenz greift, wie weit eine Vereinbarung reicht (Credits als Kandidaten, Cache-Kopien, Sicherungen) und ob Ableitungen zulässig wären, ist offen. Eine öffentlich dokumentierte Ausnahme für Gesichtserkennung mit TMDB-Porträts ist nicht bekannt.
- **Indirekte Herkunft.** Jellyfin-Bilder, Altbestand und Admin-Uploads können TMDB-Inhalt sein; die Quellenkennzeichnung beweist keine Herkunft. Betreiber müssen Herkunft und Rechte prüfen und bei unklarer Herkunft alle Referenzen löschen.
- **Attribution.** Die dauerhaft sichtbare Attribution ist derzeit nur im Admin-Bereich umgesetzt. Für Player und Drittclients ist das ein Risiko; API-Clients müssen Logo und Pflichttext selbst einbinden.
- **Biometrie/DSGVO.** Die Verarbeitung von Gesichtsbildern und -merkmalen kann besondere Kategorien personenbezogener Daten betreffen. Lokale Verarbeitung, fehlende Einbettungs-Persistenz und fehlende Übertragung an Dritte sind risikomindernd, aber keine Freistellung. Die Einordnung ist ein offener Punkt; diese Doku ist keine Rechtsberatung.
- **Bereinigung und Sicherungen.** Die 150-/180-Tage-Fristen werden technisch durchgesetzt, Sicherungen und indirekte Kopien bleiben Betreiberaufgabe. Das Plugin erkennt keine Kündigung.

## Tests und Nachweise

**Stand der Änderung (finale Zahlen):**

- **.NET: 114 Tests.** Mit gesetztem `X_RAY_FFMPEG` und `SXR_FACE_PROOF_HOME`/`SXR_FACE_PROOF_SCRIPT` **114/114 bestanden**; ohne diese Variablen **111 bestanden, 3 umgebungsabhängig übersprungen**. Gegenüber 0.4.0.0 (106 Tests) sind das 8 neue Tests; bestehende Tests wurden für Schema 5, neue Gap-Codes, `estimated` und die UI angepasst.
- **DOM: 33/33 bestanden**; die bestehenden Tests wurden um Fensterzusammenfassung/Befund, konservative Labels, die neue Fetch-Antwort und die Upload-Warnung erweitert.
- **Python: 16/16 bestanden** mit Fixtures (12 Offline-/Protokoll- und 4 Modellinferenztests; ohne Fixtures 12 bestanden, 4 übersprungen).
- **RealFaceProof: 1/1 bestanden** mit gemeinfreien Wikimedia-Porträts (David Lloyd George 1919/1922 als zwei verschiedene Aufnahmen derselben Person; negatives Porträt Kamala Harris; ein aus zwei David-Bildern zusammengesetztes Gruppenbild mit zwei Gesichtern wird verworfen). Gemessene Kosinuswerte: **0,7138** zwischen den beiden David-Bildern, **0,0601** bzw. **−0,1400** zu Harris. Die Fixtures liegen unter `_work/face-proof` und sind **nicht** im Repository.

**Neue .NET-Tests (8):**

| Bereich | Test |
|---|---|
| Abrufrotation | `FetchTmdbAsync_EmptyFirstBatch_RotatesToLaterCandidates` – 16 leere Kandidaten werden mit 24-h-Cooldown vermerkt; der nächste Aufruf erreicht Kandidaten 17–20; der dritte kontaktiert niemanden. |
| Teil-Top-up | `FetchTmdbAsync_PartialGallery_IsToppedUpAfterShortRetry` – 2 von 6 Bildern, 1-h-Cooldown, danach Auffüllen auf 6. |
| Schlüsselwechsel | `FetchFaceImages_CorrectedKey_IsTriedAfterRestartWithoutWaitingForOldBackoff` und `FetchTmdbAsync_UnauthorizedDoesNotAddPerActorCooldownAfterKeyCorrection` – Auth-Zeile ohne Klartext, korrigierter Schlüssel wird nach Neustart sofort versucht. |
| Anzeige-aus-Gate | `DisplayOff_ExcludesCachedTmdbExtrasEvenWithCompleteFaceGate` – bei ausgeschalteter Anzeige entstehen trotz offenem Face-Gate keine `tm-`-Kandidaten. |
| Herkunftsspur | `DiscardFacesUsingSources_UsesRecordedReferenceProvenanceAndRemovesLegacyRows` – TMDB- und Altzeilen ohne Herkunft werden entfernt, Operator-Treffer bleibt. |
| Wartung | `Maintenance_PurgesExpiredTmdbReferencesWithoutResolvingATitle` – abgelaufene Referenz samt Datei und abgeschlossener Schätzung wird ohne Titelauflösung entfernt. |
| Trickplay | `RejectsTileIntervalsTooCoarseForConfirmationButAcceptsTwelveSeconds` – 15 s wird abgelehnt, 12 s akzeptiert. |

**Weitere Beobachtungen aus dem Testlauf:** Die Schema-Migration wird auf `user_version=5` und die neuen Spalten/Tabellen geprüft. Die UI-Tests prüfen die Darstellung von `windows`/`lastOutcome` („Befund: Treffer bestätigt“, „Referenzbilder: 4 von 6 nutzbar“), die Labels „Selbstauskunft“, die Gap-Codes und die Fetch-Antwort. Für die einzelnen Befundcodes gibt es keinen eigenen .NET-Test je Code; die Diagnose ist ein Hinweis, keine Genauigkeitsaussage.

**Nicht durchgeführt / nicht belegt:**

- **Kein Live-TMDB-Test.** Alle TMDB-Tests verwenden einen Fake-HTTP-Handler. Ein Lauf mit echtem Schlüssel, realer Sondervereinbarung und realen Titeln ist nicht Teil der Tests.
- **Kein Benchmark an realen Filmen, keine kalibrierte Trefferquote.** Die Tests belegen Verdrahtung und technische Funktion mit Fixtures und synthetischen Bildern. Die Kosinuswerte aus RealFaceProof sind keine Trefferwahrscheinlichkeit.
- **Keine produktive Installation** von 0.4.1.0. Der Stand ist ein Release-Kandidat; Paket, Manifest und Prüfsummen wurden lokal gebaut, Tag/Push/Veröffentlichung stehen aus.
- **Kein erneuter realer Installer-Testlauf für 0.4.1.0.** Das Installerskript ist gegenüber 0.4.0.0 unverändert. Die Versionserwartung im realen Jellyfin-Test wurde auf 0.4.1.0 umgestellt; die dokumentierten Installer-Zahlen (8/8 Checks, 160 Helfer-Prüfungen, 473 Sandbox-Prüfungen, 5× `bash -n`) stammen aus dem 0.4.0.0-Lauf.
- **Keine Prüfung der Rechte an Bildern oder einer TMDB-Vereinbarung** durch die Software. Keine rechtliche Prüfung der DSGVO-Einordnung. Kein nativer Ubuntu-/systemd-Lauf in dieser Lieferung.

## Grenzen und bewusste Kompromisse

- **Top-up und Cooldowns** sind zeitbasiert. Ein Teilabruf wird erst nach 1 h erneut versucht; eine sofortige Reparatur ist nicht möglich. Ein 24-h-Cooldown für leere Galerien kann bei einer korrigierten Galerie zu Verzögerung führen; die Rotation verhindert, dass dies andere Kandidaten blockiert.
- **Abrufstatus** enthält nur Zähler/Zeitpunkte. Er ist kein Nachweis, dass TMDB keine weiteren Profile hat; er bildet die zuletzt beworbene Galerie ab.
- **Herkunft** ist akteursbezogen und konservativ, nicht bildgenau. Das ist beabsichtigt, um bei Widerruf eher zu viel als zu wenig zu entfernen.
- **Befunddiagnose** erklärt fehlende Treffer, ersetzt aber keine Genauigkeitsmessung und keine Referenzqualitätsprüfung im Dashboard. Ein als geeignet gespeichertes Bild kann weiterhin im Worker scheitern. Die Zähler sind Diagnosewerte; in Abbruch- und Sonderfällen (z. B. `cancelled`, `no_frames`, `no_usable_references`) können sie 0 oder die Gesamtzahl enthalten.
- **Trickplay-Grenze** kann dazu führen, dass Titel mit sehr grobem Trickplay ohne FFmpeg keine Treffer liefern. Das ist die korrekte Folge der Evidenzregel; die Alternative wäre ein falsch bestätigter Treffer.
- **Sicherungen** können gelöschte oder abgelaufene Referenzen und TMDB-Inhalte länger enthalten. Aufbewahrung und Löschkonzept liegen beim Betreiber.

## Kompatibilität und Upgrade

- **Schema:** Additiv von 4 auf 5. Neu sind `face_reference_fetches` sowie `face_windows.ref_sources` und `face_windows.diag`. Szenen, Stimmenkorrekturen, Gesichtsfenster, `face_references`, `tmdb_cache` und Metadaten bleiben erhalten. Vor dem Upgrade den Datenordner (`<DataPath>/smart-xray/`) und die Plugin-Konfiguration sichern.
- **Gespeicherte Referenzen und Einstellungen:** Einstellungen bleiben kompatibel; keine neue Pflichteinstellung. Referenzbilder unter `references/` bleiben erhalten. Bestehende `face_references`-Zeilen werden nicht migriert; die Rechte-Kennzeichnung wird nur in der Oberfläche präziser dargestellt.
- **Altzeilen und Start-Bereinigung:** Abgeschlossene Fenster mit Treffern aus 0.4.0.0 haben keine Herkunft. Wird beim Start eine Quelle als deaktiviert erkannt (TMDB-Gate zu oder Jellyfin/Altbestand aus), werden sie konservativ entfernt. Wer die Quelle nicht abschaltet, behält sie; abgeschlossene Fenster mit `tm-`-Treffern werden bei ausgeschalteter Anzeige oder geschlossenem Gate verworfen.
- **Auth-Sperre:** Eine aus 0.4.0.0 gespeicherte Sperre enthält nur die Quellbezeichnung. Das neue Format bindet die Sperre an `Quelle:Hash(Quelle:Schlüssel)`. Eine alte Zeile wird daher nach dem Upgrade nicht mehr als Sperre erkannt; der nächste Abruf prüft den Schlüssel erneut. Das ist im Sinne der Schlüsselkorrektur gewollt, sollte aber beim Upgrade bekannt sein.
- **Worker:** Die Einrichtung (venv, Modelle, `SMARTXRAY_FACE_HOME`) bleibt unverändert. `worker.py` wurde nicht geändert; die Trickplay-Grenze und die Diagnose liegen im Servercode.
- **Rückbau:** Ein Rückbau auf 0.4.0.0 oder 0.3.0.0 nach der Migration ist nicht als unterstützter Weg geprüft. Die Datenbank enthält dann Spalten/Tabellen, die ältere Stände ignorieren oder nicht kennen; vorher sichern.
- **Paket/Release:** 0.4.1.0 ist Release-Kandidat. Paketname `SmartXRay-0.4.1.0.zip` und Manifest-Eintrag sind Ziel des lokalen Release-Baus; ein Tag `v0.4.1.0`, Push oder eine Veröffentlichung sind nicht erfolgt. Der Installer-Tag ist bis zur Veröffentlichung nicht verfügbar; das Skript ist unverändert und der bisherige Tag `v0.4.0.0` liefert dieselbe Skriptfassung.

## Quellen

- [TMDB API Terms of Use](https://www.themoviedb.org/api-terms-of-use), zuletzt aktualisiert 20.10.2023, abgerufen 28.12.2026 (§1.A, §1.C, §1.D, §2.A, §3).
- [TMDB Developer FAQ](https://developer.themoviedb.org/docs/faq), abgerufen 28.12.2026.
- [TMDB Logos & Attribution](https://www.themoviedb.org/about/logos-attribution), abgerufen 28.12.2026.
- [jobinlawrance/jellyfin-xray, Commit 10faf6c](https://github.com/jobinlawrance/jellyfin-xray/tree/10faf6c87192189620ccaa2fff72ac4cd1fecdea), technische Inspiration; siehe [Bestand.md](Bestand.md).
- Fixture-Herkunft und Messwerte: `_work/face-proof/FIXTURES.md` und `_work/face-proof/TESTREPORT.md` (lokal, nicht im Repository); Testprotokolle unter `_work/*.log`.
- Quellcode und Tests dieser Änderung: `src/Faces/FaceFetchStore.cs`, `src/Faces/FaceReferences.cs`, `src/Faces/FaceRecognition.cs`, `src/Faces/FaceStore.cs`, `src/Faces/FaceFrames.cs`, `src/Tmdb/Tmdb.cs`, `src/Tmdb/TmdbFaceReferences.cs`, `src/Worker.cs`, `src/Web/admin.html`, `tests/TmdbFaceReferenceTests.cs`, `tests/FaceReferencesTests.cs`, `tests/FaceEstimatePurgeTests.cs`, `tests/FaceFramesTests.cs`, `webtests/web.test.cjs`.

## Kurzfassung für Manifest/Changelog

> 0.4.1.0 (Release-Kandidat): persistenter TMDB-Abrufstatus mit 16er-Rotation, 24-h/1-h-Cooldown und Top-up, 60-s-Gesamtbudget, Auth-Hash für korrigierte Schlüssel; TMDB-Extras nur bei aktiver Anzeige und offenem Face-Gate; Herkunftsspur mit Start-Bereinigung; Trickplay nur bis 12 s; 150-Tage-Bereinigung beim Start und im Hintergrund; `estimated` und Fensterbefund (`windows`/`diag`); Gap-Codes `tmdb_not_fetched`/`tmdb_fetch_pending`; Profilmetadaten-Auswahl; präzisierte TMDB-Rechtsgrenzen (keine Standardfreigabe für ML/KI, Sondervereinbarung, Ableitungen, indirekte Herkunft, vollständige Löschung, Attributionslücke). 114/114 .NET-Tests mit Fixtures, 111/3 ohne; 33/33 DOM; 16/16 Python; RealFaceProof 1/1. Kein Live-TMDB-Test, kein Benchmark an realen Filmen, keine produktive Installation; Schema 5 additiv.
