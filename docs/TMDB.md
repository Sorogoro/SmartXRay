[English](TMDB.en.md) · **Deutsch** · [Zur Startseite](../README.de.md)

# TMDB-Besetzung und -Porträts (Anzeige und optionale Gesichtsreferenzen)

Smart X-Ray kann seit 0.3.0.0 optional fehlende Besetzungsangaben und Porträts für Filme und Serienfolgen aus TMDB ergänzen. Die Funktion ist **standardmäßig aus**, benötigt einen vom Betreiber selbst bereitgestellten TMDB-Schlüssel und ist für die Anzeige bestimmt: Sie liefert keine Szenenzeiten.

Seit 0.4.0.0 gibt es zusätzlich eine **davon getrennte, standardmäßig ausgeschaltete** Möglichkeit, TMDB-Personenbilder als Referenzen für die lokale Gesichtserkennung zu nutzen. Die TMDB-API-Bedingungen untersagen in §1.C die Nutzung von TMDB-Inhalten im Zusammenhang mit ML/KI und sehen dafür keine Standardfreigabe vor. Die Quelle ist deshalb nur bei einer **ausdrücklichen schriftlichen Sondervereinbarung mit TMDB außerhalb der Standard-API-Bedingungen** zulässig. Die Software prüft eine solche Vereinbarung nicht; die Serverumgebungsvariable `SMARTXRAY_TMDB_FACE_REFERENCES=1` ist nur die **Selbstauskunft** des Betreibers. Ohne gesetzte Selbstauskunft bleibt die TMDB-Referenzquelle technisch wirkungslos; die TMDB-Anzeige bleibt davon unabhängig.

Die Ergänzung ist eine Anzeige-Hilfe, keine geprüfte Szenenzuordnung. Ob und wie TMDB-Daten genutzt werden, entscheidet der Betreiber nach eigener Prüfung der [TMDB-API-Bedingungen](https://www.themoviedb.org/api-terms-of-use). Diese Doku ist keine Rechtsberatung.

## Zweck und Grenzen der Anzeige

- **Ergänzt Besetzung.** Für Filme werden die Film-Credits, für Episoden die Credits der konkreten Staffel und Folge (jeweils `cast` und `guest_stars`) abgefragt. Serienweite Aggregate, Such- oder Find-Endpunkte werden nicht verwendet.
- **Nur fehlende Personen.** Zusätzliche Einträge entstehen nur, wenn der normalisierte Name nicht bereits in der lokalen Jellyfin-Besetzung oder in einer importierten Zeitachse vorkommt. Ein bereits vorhandener Eintrag wird nicht um ein TMDB-Bild ergänzt. Bei gleichem normalisierten Namen und gleicher Rolle oder bei einem Schlüsselkonflikt wird der TMDB-Eintrag ausgelassen.
- **Ein Eintrag pro Person, höchstens 100.** Doppelte TMDB-Personen-IDs werden zusammengeführt. Eine einzelne Antwort enthält höchstens 100 zusätzliche Einträge. Ungültige Namen, Rollen, Profile oder Bestellwerte werden verworfen.
- **Nur im View-Layer.** TMDB-Anzeigedaten werden erst beim Aufbau der Anzeigeansicht ergänzt. `Media.Cast` bleibt die lokale Jellyfin-Besetzung; `media.credits` in SQLite wird nicht verändert. Die Zusatzeinträge haben den Schlüssel `tm-<tmdbPersonId>-<roleHash>`, `imageId: null` und `characterImageId: "tmdb"`.
- **Keine Szenenzeiten.** TMDB liefert nur Besetzung, Rollen und relative Profilpfade. Szenen stammen aus importierten Zeitachsen; Auftrittszeiten können zusätzlich aus lokaler Gesichtserkennung stammen. Stimmen und Sprachrollen kommen ausschließlich aus importierten Zeitachsen oder manuellen Korrekturen. TMDB verbessert die Szenengenauigkeit nicht.
- **Anzeige-Porträts nie als Referenz.** Die TMDB-Anzeige-Porträts (`w185` unter `<DataPath>/smart-xray/tmdb/portraits/`) und die Credits in `tmdb_cache` werden **nicht** als Gesichtsreferenz, nicht als Einbettungsgrundlage und nicht als Ersatz für lokale Porträts verwendet. Für Gesichtsreferenzen gibt es einen eigenen, nur auf ausdrückliche Admin-Anfrage befüllten Speicher (siehe unten).
- **TMDB liefert keine Gesichtsreferenzen an die Anzeige.** Die optionale TMDB-Referenzquelle (unten) ist kein Bestandteil der Anzeige und ändert weder `Media.Cast` noch Anzeige-Porträts. TMDB-Zusatzpersonen können als geschätzte Gesichtstreffer erscheinen; das ist getrennt von der Anzeige-Anreicherung.
- **Kein Vollscan.** Es gibt keine TMDB-eigene Warteschlange und keinen Bibliotheksscan. Vorhandene Worker-Jobs rufen TMDB für geöffnete oder gespielte Titel auf; siehe [Wann TMDB abgefragt wird](#wann-tmdb-abgefragt-wird).

## Abgrenzung: Anzeige und Gesichtsreferenzen

Die beiden TMDB-Wege sind technisch und datenschutzrechtlich getrennt:

| Merkmal | TMDB-Anzeige (seit 0.3.0.0) | TMDB-Gesichtsreferenzen (0.4.0.0) |
|---|---|---|
| Zweck | Besetzung, Rollen und Porträts anzeigen | Referenzbilder für den lokalen Gesichtsabgleich |
| Schalter | `Tmdb` (Default aus) + Schlüssel | `FaceTmdbReferences` (Default aus) + `SMARTXRAY_TMDB_FACE_REFERENCES=1` + Schlüssel + ausdrückliche schriftliche Sondervereinbarung außerhalb der Standardbedingungen (Software prüft nicht; Umgebungsvariable = Selbstauskunft) |
| Abfrage | Credits des Films/der Episode; Porträt `w185` bei Bedarf | Personenbilder der Person (`/person/{id}/images`), Bilder in `h632` |
| Auslösung | on-demand über vorhandene Hintergrundjobs beim Öffnen/Spielen/Importieren | ausschließlich ausdrückliche Admin-Anfrage im Dashboard; kein automatischer Abruf während der Analyse |
| Ablage | Tabelle `tmdb_cache`; Porträts unter `<DataPath>/smart-xray/tmdb/portraits/` | Tabelle `face_references`; Bilder unter `<DataPath>/smart-xray/references/` |
| Frist | 30 Tage frisch, bis 180 Tage stale, danach bereinigt | 150 Tage, danach nicht mehr genutzt und bereinigt |
| Umfang | bis 100 Zusatzpersonen; max. 2 MiB pro Porträt | max. 6 Bilder pro Person; max. 16 Personen pro Aufruf; 30 s je Person, 60 s Gesamtbudget je Aufruf; max. 8 Referenzen pro Identität; Abrufstatus mit Rotation, 24-h-/1-h-Cooldown und Top-up |
| Zugriff auf den anderen Weg | liest und schreibt nie `face_references` oder `references/` | Der Referenzabruf liest und schreibt keine Anzeige-Credits und keinen Anzeige-Porträtstatus; aus `tmdb_cache` nutzt er nur die gemeinsame `__auth__`-Sperrzeile. Anzeige-Porträts werden nie kopiert. Die Kandidatenauflösung liest gecachte Anzeige-Credits nur bei aktiver TMDB-Anzeige und vollständig offenem Face-Gate für TMDB-Zusatzkandidaten (kein HTTP; siehe unten) |
| Rechte | TMDB-Bedingungen, Attribution; kommerzielle Nutzung nur mit Vereinbarung | zusätzlich ausdrückliche schriftliche Sondervereinbarung außerhalb der Standard-API-Bedingungen für den biometrischen Abgleich; Software prüft sie nicht; Nachweis beim Betreiber |

**Gemeinsam** ist nur die TMDB-Schlüsselauflösung und die 24-Stunden-Sperre nach einer 401/403-Antwort: Lehnt TMDB den Schlüssel ab, gilt die Sperre für weitere TMDB-Abrufe beider Wege. Die Anzeige- und Referenzdaten selbst bleiben getrennt.

**Kandidatenbildung nur bei aktivem Anzeige- und vollständigem Face-Gate:** Die Gesichtserkennung liest die bereits gecachten Anzeige-Credits (Namen, Rollen, TMDB-Personen-IDs) nur dann, um TMDB-Zusatzpersonen als Kandidaten zu führen, wenn **beides** zutrifft: Die TMDB-Anzeige ist aktiv (`Tmdb=true`), und die TMDB-Referenzquelle ist vollständig offen (Einstellung `FaceTmdbReferences=true`, Umgebungs-Selbstauskunft `SMARTXRAY_TMDB_FACE_REFERENCES=1` und vorhandener Schlüssel). Fehlt eines von beidem, bleiben TMDB-Extras reine Anzeige und gelangen nicht in den Gesichtserkennungspfad; lokale Jellyfin-Schauspieler mit TMDB-ID bleiben normale lokale Kandidaten und können weiterhin Referenzen erhalten, auch wenn die Anzeige aus ist. Es werden nie Anzeige-Porträts in die Gesichtserkennung kopiert, und durch die Kandidatenbildung wird kein TMDB-Abruf ausgelöst. Die Sondervereinbarung sollte die Verwendung von TMDB-Credits als Kandidaten ausdrücklich einschließen. Beim Abschalten der Anzeige werden abgeschlossene Fenster mit `tm-`-Treffern verworfen; beim Start geschieht das ebenfalls, wenn Anzeige oder Gate nicht vollständig offen ist. Die Route `GET /SmartXRay/Items/{itemId}/References` aktualisiert bei aktiver TMDB-Anzeige zuvor die Anzeige-Credits, damit TMDB-Zusatzpersonen im Dashboard erscheinen.

## Rechtliche Grenzen und Attribution

Die [TMDB-API-Bedingungen](https://www.themoviedb.org/api-terms-of-use) (zuletzt aktualisiert 20.10.2023) untersagen in §1.C, die TMDB-APIs oder TMDB-Inhalte „in connection with, including for training, a machine learning (ML) or artificial intelligence (AI) based Application“ zu nutzen; sie sehen dafür **keine Standardfreigabe** vor. §1.A stellt klar, dass TMDB sich die Nutzung für ML/KI vorbehält. Die Klausel ist nicht auf Training beschränkt: Auch die Verwendung von TMDB-Bildern als Referenz für ein ML-Gesichtsmodell fällt nach dem Wortlaut darunter. Smart X-Ray verwendet TMDB-Daten deshalb für die Anzeige; die getrennte Referenzquelle ist standardmäßig aus. Sie ist nur bei einer ausdrücklichen schriftlichen Sondervereinbarung mit TMDB außerhalb der Standard-API-Bedingungen zulässig; die Software erteilt oder prüft sie nicht. Es werden keine TMDB-Daten zum Trainieren oder Validieren von Modellen verwendet.

**Sondervereinbarung außerhalb der Standardbedingungen.** Die Bedingungen nennen eine schriftliche Vereinbarung ausdrücklich nur für kommerzielle Nutzung (§2.A); eine Standardfreigabe oder ein öffentlich dokumentiertes Verfahren für ML/KI gibt es nicht. Der Betreiber muss eine ausdrückliche schriftliche Sondervereinbarung mit TMDB für den biometrischen Abgleich einholen und aufbewahren. Die Umgebungsvariable `SMARTXRAY_TMDB_FACE_REFERENCES=1` ist nur eine Selbstauskunft; das Plugin kann die Vereinbarung nicht prüfen. Ohne Sondervereinbarung ist die Referenzquelle nicht zulässig; technisch bleibt sie wirkungslos, solange die Selbstauskunft fehlt. Öffentliche Forenantworten von TMDB zu deterministischen Empfehlungen oder Text-Embeddings für die Suche sind keine Freigabe für die Gesichtserkennung; zu Gesichtserkennung mit TMDB-Porträts wurde keine allgemeine Ausnahme veröffentlicht.

**Ableitungen und Embeddings.** §1.C untersagt nach seinem Wortlaut auch Ableitungen bzw. Derivate von TMDB-Inhalten. Ob Embeddings, Gesichtsausschnitte oder ähnliche abgeleitete Nutzungen zulässig wären, ist unklar; die Doku trifft dazu keine Aussage. Smart X-Ray speichert keine Einbettungsvektoren und keine Gesichtsausschnitte in der Datenbank; das beseitigt die Unklarheit über eine etwaige abgeleitete Nutzung nicht. Eine Sondervereinbarung müsste diesen Punkt ausdrücklich klären.

**Attribution und Branding.** Die API-Bedingungen (§3) verlangen die Verwendung des TMDB-Logos und folgenden Pflichttext:

> This program uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.

Die [Developer-FAQ](https://developer.themoviedb.org/docs/faq) verlangt die Attribution außerdem in einem „About“- oder „Credits“-Bereich und nennt eine kürzere, abweichende Formel („This product uses the TMDB API but is not endorsed or certified by TMDB.“). Smart X-Ray verwendet den Wortlaut der API-Bedingungen.

Smart X-Ray zeigt das TMDB-Logo und den Pflichttext im Dashboard unter **Quellen und Lizenzen**; bei TMDB-Inhalten im Player erscheint ein kompaktes TMDB-Logo mit einer Info-Schaltfläche. Über diese Schaltfläche werden der englische Pflichttext und der deutsche Hinweis „Besetzung und Bilder teilweise von TMDB. Nicht von TMDB unterstützt oder zertifiziert.“ aufgeklappt. Das Logo wird unverändert von den offiziellen [TMDB Logos & Attribution](https://www.themoviedb.org/about/logos-attribution) bezogen, ist weniger prominent als die Smart-X-Ray-Kennzeichnung und verlinkt auf <https://www.themoviedb.org>. Es darf nicht umgefärbt, verzerrt, gespiegelt oder gedreht werden. Die Attribution ist unabhängig davon Pflicht, ob nur die Anzeige oder zusätzlich die Gesichtsreferenzen genutzt werden.

**Dauerhafte Sichtbarkeit und API-Clients.** Die Attribution muss dauerhaft sichtbar sein. In Smart X-Ray ist der vollständige Pflichttext dauerhaft **im Admin-Bereich** sichtbar; bei TMDB-Inhalten zeigt der Player zusätzlich das TMDB-Logo und eine Info-Schaltfläche, die den Pflichttext aufklappt. Drittclients erhalten ihn nicht automatisch. Das bleibt ein Risiko. API-Clients, die TMDB-Daten anzeigen, müssen TMDB-Logo und Pflichttext selbst dauerhaft sichtbar einbinden und die Bedingungen einhalten. Der Betreiber darf die Attribution nicht entfernen oder verdecken und muss die Einhaltung für jeden eingesetzten Client prüfen. Die kompakte Darstellung ist keine rechtliche Freigabe.

**Rechte an Bildern.** Die Attribution ist keine Aussage über die Rechte an einzelnen Porträts oder Inhalten. TMDB beansprucht nach eigenen Angaben kein Eigentum an Bildern oder Daten und entfernt beanstandete Inhalte nach dem DMCA-Verfahren; die Rechte von Fotografen, Agenturen und abgebildeten Personen sind gesondert zu prüfen.

Weitere Pflichten des Betreibers:

- **Keine kommerzielle Nutzung ohne gesonderte Vereinbarung.** Die API-Bedingungen erlauben kommerzielle Nutzung nur mit einer separaten schriftlichen Vereinbarung mit TMDB (§2.A). Ob eine Nutzung kommerziell ist, muss der Betreiber prüfen.
- **Keine ML/KI-Nutzung und keine Ableitungen.** §1.C untersagt die Nutzung im Zusammenhang mit ML/KI, einschließlich Training, und sieht dafür keine Standardfreigabe vor; auch Ableitungen/Derivate sind untersagt. Für Embeddings, Ausschnitte und ähnliche abgeleitete Nutzungen ist die Rechtslage unklar. Der Betreiber darf TMDB-Daten nur im Rahmen einer ausdrücklichen schriftlichen Sondervereinbarung für den biometrischen Abgleich verwenden; die Software prüft sie nicht.
- **Cache-Grenze.** TMDB-Inhalte dürfen höchstens sechs Monate gespeichert werden (§1.C). Smart X-Ray setzt 180 Tage für den Anzeige-Cache und 150 Tage für TMDB-Gesichtsreferenzen.
- **Löschung nach Beendigung.** Nach §1.D muss der Betreiber bei Beendigung/Entzug der Lizenz alle TMDB-Inhalte einschließlich Caches unverzüglich löschen. Bei Widerruf oder **unklarer Herkunft** sind alle Referenzen samt Dateien und Sicherungen zu löschen, nicht nur Zeilen mit `source='tmdb'`; auch Admin-Uploads, Jellyfin-Bilder und Altbestandskopien können TMDB-Inhalt enthalten. Das Plugin erkennt eine Kündigung nicht automatisch; siehe [Löschung und Rückbau](#löschung-und-rückbau).
- **Datenschutz und Persönlichkeitsrechte.** §1.C verbietet eine Nutzung, die Rechte von Personen verletzt. Die Verarbeitung von Gesichtsbildern zum Abgleich kann besondere Kategorien personenbezogener Daten betreffen (Art. 9 DSGVO); siehe [Gesichter.md](Gesichter.md#last-datenschutz-und-sicherheit).
- **Sonstige Bedingungen.** Die vollständigen Bedingungen, Änderungen und die Datenschutzerklärung von TMDB gelten zusätzlich. TMDB darf die Bedingungen jederzeit ändern (§10.H).

**Kandidatenbildung.** TMDB-Zusatzpersonen aus den gecachten Anzeige-Credits werden nur bei aktiver TMDB-Anzeige und vollständig offenem Face-Gate (Einstellung + Umgebungs-Selbstauskunft + Schlüssel) als Gesichtskandidaten geführt. Ohne eines von beidem bleiben sie reine Anzeige. Die Sondervereinbarung sollte diesen Umfang – Verwendung von TMDB-Credits als Gesichtskandidaten – ausdrücklich einschließen. **Indirekte Herkunft:** TMDB-Porträts können auch über Jellyfin-Personenbilder, den Altbestand oder Admin-Uploads in den lokalen Abgleich gelangen. Die TMDB-Gates erfassen diesen Weg nicht; das ist keine Umgehung, sondern ein verbleibendes Rechte- und Vertragsrisiko, das der Betreiber prüfen muss. Diese Doku ist keine Rechtsberatung. Eine Übersicht der Anforderungen und offenen Punkte steht unter [Einhaltung – Kurzübersicht](#einhaltung--kurzübersicht).

## Schlüsselquellen und Status

Der Schlüssel wird ausschließlich serverseitig aufgelöst. Die Reihenfolge ist fest:

1. `SMARTXRAY_TMDB_TOKEN`: TMDB-v4-Bearer-Token (Länge 20–2048, nur ASCII-Buchstaben, Ziffern, `.`, `_`, `-`). Wird als `Authorization: Bearer …` gesendet.
2. `SMARTXRAY_TMDB_KEY`: TMDB-v3-API-Schlüssel (genau 32 Hexzeichen). Wird als `api_key` an die TMDB-Anfrage-URL angehängt. Diese URL wird an `api.themoviedb.org` gesendet und nicht an den Client weitergegeben; das Plugin protokolliert sie nicht. Host- oder Proxy-Logs können URLs erfassen.
3. `<IApplicationPaths.PluginConfigurationsPath>/Jellyfin.Plugin.Tmdb.xml`, Feld `TmdbApiKey` (32 Hexzeichen). Die Datei wird nur gelesen, wenn sie regulär, nicht verlinkt und höchstens 128 KiB groß ist; es werden keine DTDs oder externen Entitäten zugelassen. Der Schlüssel wird nicht verändert.
4. Ein fest eingebauter Fallback-Schlüssel des Jellyfin-TMDB-Plugins wird **absichtlich nicht verwendet**.

Nur ein formal gültiger Schlüssel wird akzeptiert. Ist eine Umgebungsvariable vorhanden, aber formal ungültig, wird sie übersprungen und die nächste Quelle versucht. Der Schlüssel erscheint nicht in den Plugin-Einstellungen, in API-Antworten, in Logs oder in der SQLite-Datenbank. Gespeichert werden nur Status, Quellbezeichnung (`environment`, `jellyfin-plugin`) und Zeitpunkte; der Schlüsselwert selbst wird nicht persistiert. Seit 0.4.1.0 speichert die gemeinsame `__auth__`-Sperrzeile einen SHA-256-Hash aus Quellenbezeichnung und Schlüssel, keinen Klartext; der Hash wird als serverinternes Metadatum behandelt. Umgebungsvariablen werden bei einem Dienstneustart neu gelesen.

`GET /SmartXRay/Admin` liefert zusätzlich `tmdb: {"ready": bool, "keySource": …}`. `keySource` ist `missing`, `environment`, `jellyfin-plugin` oder `invalid`. Die Verwaltungsseite zeigt:

| Anzeige | Bedeutung |
|---|---|
| **Aus** | `settings.tmdb` ist aus; es werden keine TMDB-Anzeigedaten ergänzt und keine TMDB-Anfragen für die Anzeige ausgelöst. |
| **Bereit** | Ein Schlüssel ist vorhanden und aktuell nicht als abgelehnt markiert. Das ist kein Live-Test: der Schlüssel kann bei der ersten Anfrage trotzdem abgelehnt werden. |
| **Schlüssel fehlt** | Die Funktion ist aktiviert, aber keine der drei Quellen liefert einen formal gültigen Schlüssel. |
| **ungültig** | TMDB hat den Schlüssel mit 401/403 abgelehnt; die Quelle ist für 24 Stunden gesperrt. |

`ready` und `keySource` im API-Objekt können auch bei ausgeschalteter Funktion einen Schlüsselstatus melden; maßgeblich für das Abrufen ist `settings.tmdb` zusammen mit dem Schlüsselstatus. Eine 401/403-Sperre gilt für 24 Stunden **gemeinsam** für Anzeige und Referenzabruf und ist an den Hash aus Quelle und Schlüssel gebunden. Ein neuer Schlüssel, ein Wechsel der Quelle, ein erfolgreicher Abruf oder **Einstellungen speichern** setzt die Sperre zurück. Ein korrigierter Schlüssel wird nach einem Neustart sofort versucht, statt die alte Sperre abzuwarten.

## Aktivierung der TMDB-Anzeige

1. Einen eigenen TMDB-Schlüssel beim Anbieter beantragen und die API-Bedingungen prüfen. Der Installer setzt **keinen** TMDB-Schlüssel; er prüft höchstens lesend, ob die Jellyfin-TMDB-Konfiguration bereits einen Eintrag enthält.
2. Schlüssel gemäß [Schlüsselquellen und Status](#schlüsselquellen-und-status) serverseitig setzen. Die TMDb-Konfigurationsseite in Jellyfin 12.4.0 bietet kein Schlüsselfeld; setze den Schlüssel deshalb über die Dienstumgebung und starte Jellyfin neu (siehe Abschnitt „Schlüssel auf einem nativen Ubuntu-/systemd-Server setzen“ weiter unten). Die XML-Quelle bleibt als Alternative für manuell gepflegte Konfigurationen nutzbar.
3. Im Dashboard unter **Plugins → Smart X-Ray → Bibliotheken und Datenquellen** die gewünschte Bibliothek freigeben und **TMDB-Besetzung und -Porträts ergänzen (nur Anzeige)** anhaken. **Einstellungen speichern.**
4. **Statistik aktualisieren** und die Zeile **TMDB** prüfen. Der erste Aufruf eines Titels oder eine Wiedergabe löst die on-demand-Anfrage aus; der erste Abruf kann bis zum nächsten Hintergrundlauf dauern.
5. Im Player erscheint die Ergänzung mit dem kompakten TMDB-Logo und der Info-Schaltfläche für den Attributionshinweis. Für eine reine TMDB-Anzeige ist keine Gesichtserkennung und kein lokales FFmpeg-Programm nötig.

Das Speichern der Einstellungen setzt eine bestehende 401/403-Sperre zurück und invalidiert aufbereitete Ansichten. Das Abschalten der Funktion stoppt neue Abrufe, blendet gespeicherte TMDB-Zusatzeinträge aus und verwirft abgeschlossene Fenster mit `tm-`-Treffern; der Cache bleibt bis zur Bereinigung oder manuellen Löschung bestehen. Lokale Jellyfin-Akteure mit TMDB-ID bleiben Kandidaten und können Referenzen erhalten.

Die TMDB-**Gesichtsreferenzquelle** wird getrennt aktiviert; die Voraussetzungen stehen unter [TMDB-Gesichtsreferenzen (0.4.0.0)](#tmdb-gesichtsreferenzen-0400). Kurz: ausdrückliche schriftliche Sondervereinbarung mit TMDB außerhalb der Standard-API-Bedingungen einholen und aufbewahren, `faceTmdbReferences` aktivieren, `SMARTXRAY_TMDB_FACE_REFERENCES=1` als Selbstauskunft in der Dienstumgebung setzen, Jellyfin neu starten und im Bereich **Gesichtsreferenzen** **TMDB-Referenzen laden** wählen. Die Software prüft die Vereinbarung nicht; ohne gesetzte Selbstauskunft bleibt die Quelle wirkungslos.

### Schlüssel auf einem nativen Ubuntu-/systemd-Server setzen

In Jellyfin 12.4.0 mit dem TMDb-Plugin 12.4.0.0 enthält die TMDb-Konfigurationsseite kein Feld für den API-Schlüssel. Der eingebaute Jellyfin-Fallback wird von Smart X-Ray absichtlich nicht verwendet. Setze den Schlüssel deshalb in der Dienstumgebung. Das folgende Beispiel legt ein nur für root lesbares EnvironmentFile an und bindet es über ein eigenes systemd-Drop-in ein; der Schlüssel erscheint dabei nicht in der Shell-History, in Prozessargumenten oder im Drop-in selbst. Der Dienstname ist `jellyfin`.

1. In der SSH-Sitzung auf dem Server diese Zeile allein ausführen und den Schlüssel ohne Echo eingeben:

   ```bash
   read -rsp 'TMDB-v3-API-Key: ' K; echo
   ```

2. Danach in derselben Sitzung den folgenden Block ausführen:

   ```bash
   sudo install -d -m 700 /etc/smart-xray
   printf 'SMARTXRAY_TMDB_KEY=%s\n' "$K" | sudo sh -c 'umask 077; cat > /etc/smart-xray/tmdb.env'
   unset K
   sudo install -d /etc/systemd/system/jellyfin.service.d
   printf '%s\n' '[Service]' 'EnvironmentFile=/etc/smart-xray/tmdb.env' | sudo tee /etc/systemd/system/jellyfin.service.d/smart-xray-tmdb.conf >/dev/null
   sudo systemctl daemon-reload
   sudo systemctl restart jellyfin
   ```

3. Nach dem Neustart im Dashboard **Statistik aktualisieren**; **TMDB** sollte **Bereit** zeigen. Ein Schlüssel, der nicht aus genau 32 Hexzeichen besteht, wird nicht als v3-Schlüssel akzeptiert. Für ein v4-Bearer-Token heißt die Variable `SMARTXRAY_TMDB_TOKEN`.

Für die TMDB-Gesichtsreferenzen kommt die Freigabe-Selbstauskunft hinzu. Beispiel für ein separates, nur für root lesbares Drop-in (der Wert `1` ist kein Geheimnis, die Datei sollte dennoch nicht für alle lesbar sein):

```bash
sudo install -d -m 700 /etc/smart-xray
printf '%s\n' 'SMARTXRAY_TMDB_FACE_REFERENCES=1' | sudo sh -c 'umask 077; cat > /etc/smart-xray/tmdb-face-refs.env'
printf '%s\n' '[Service]' 'EnvironmentFile=/etc/smart-xray/tmdb-face-refs.env' | sudo tee /etc/systemd/system/jellyfin.service.d/smart-xray-tmdb-face-refs.conf >/dev/null
sudo systemctl daemon-reload
sudo systemctl restart jellyfin
```

Diese Variable nur setzen, wenn die ausdrückliche schriftliche Sondervereinbarung mit TMDB außerhalb der Standard-API-Bedingungen für den biometrischen Abgleich vorliegt. Sie ist eine Selbstauskunft, kein Nachweis; die Standardbedingungen sehen für ML/KI keine Freigabe vor. Um sie zu entziehen, die Datei bzw. das Drop-in entfernen und Jellyfin neu starten. Beim Start werden abgeschlossene Fenster mit `tm-`-Treffern verworfen und Fenster entfernt, deren Treffer nachweislich TMDB-Referenzen verwendet haben; Altzeilen ohne Herkunftsangabe werden konservativ entfernt. Die Bereinigung arbeitet fensterweise; lokale Treffer ohne TMDB-Herkunft in anderen Fenstern bleiben. Zusätzlich kann **Gesichtsergebnisse verwerfen** ausgeführt werden. Bei Widerruf oder unklarer Herkunft müssen alle Referenzen samt Dateien und Sicherungen gelöscht werden; siehe [Löschung und Rückbau](#löschung-und-rückbau).

## Wann TMDB abgefragt wird

TMDB nutzt die vorhandenen normalen Hintergrundjobs; es gibt keine eigene Job- oder Queue-Tabelle.

- Ist `tmdb` aktiv und ein Schlüssel vorhanden, wird beim Auflösen eines Titels für folgende Aktionen ein normaler Job vorgemerkt: Wiedergabestart, Wiedergabefortschritt, öffnen/abrufen der Anzeige-Route, Szenenimport oder eine Gesichtsfenster-Anfrage. Der Job wird wie bisher auch für Begleitdateien, Bildabgleich und Szenenkatalog verwendet.
- Zu Beginn der Jobverarbeitung ruft [Worker](../src/Worker.cs) `Tmdb.EnsureAsync` für den aufgelösten Film oder die Episode auf. TMDB-Fehler werden abgefangen und brechen den übrigen Job nicht ab.
- Ein reines Öffnen der X-Ray-Anzeige kann damit einen normalen Hintergrundjob und bei aktiver TMDB-Funktion einen Abruf auslösen. Die **Gesichtserkennung** wird dadurch nicht ausgelöst; dafür gelten weiterhin [Gesichter.md](Gesichter.md) und [API.md](API.md#lokale-gesichtserkennung).
- Es gibt keinen Lauf über die ganze Bibliothek. Titel ohne gültige TMDB-Kennung, ohne Film-/Episodencharakter oder bei ausgeschalteter Funktion werden nicht abgefragt.
- Der **TMDB-Referenzabruf** ist davon getrennt: Er läuft nur auf ausdrückliche Admin-Anfrage (`POST /SmartXRay/Items/{itemId}/References/Tmdb`). Die Kandidatenbildung aus gecachten Anzeige-Credits löst keinen TMDB-Abruf aus. `GET /SmartXRay/Items/{itemId}/References` und der Referenzabruf können bei aktiver TMDB-Anzeige zuvor die Anzeige-Credits aktualisieren (`Tmdb.EnsureAsync`).

Filmaufruf: `https://api.themoviedb.org/3/movie/{movieId}/credits`. Episodenaufruf: `https://api.themoviedb.org/3/tv/{seriesId}/season/{season}/episode/{episode}/credits`. Die Episodenkennung wird aus der TMDB-ID der Serie und Staffel-/Episodennummer gebildet, niemals aus einer Episoden-TMDB-ID als Serien-ID. Die TMDB-Kennung muss aus den lokalen Jellyfin-Provider-IDs stammen.

## Anzeige-Merge und Bild-Endpunkt

Die Anzeige erhält die Zusatzeinträge nur, wenn die Fassung eine gültige TMDB-Kennung hat, die Funktion aktiv ist und der Cache gültige Credits enthält.

- **Allgemeine Besetzung:** Ist an der aktuellen Position kein Szeneneintrag aktiv, werden lokale Jellyfin-Credits, Zeitachsen-Credits und die noch fehlenden TMDB-Personen zusammen angezeigt. Die TMDB-Zusatzeinträge tragen `key` im Format `tm-<tmdbPersonId>-<roleHash>`, `role` aus TMDB, `imageId: null` und `characterImageId: "tmdb"`. Sie haben keine Stimmen und keine Auftrittszeiten.
- **Szene aktiv:** Ist mindestens ein Szeneneintrag aktiv, liefert die API wie bisher nur die Mitglieder dieser Szene. TMDB-Zusatzpersonen erscheinen dann nicht in dieser Antwort.
- **`tmdb`-Flag:** `Result.tmdb` ist `true`, wenn die aktuell gelieferte Eintragsliste mindestens einen TMDB-Zusatzeintrag enthält; sonst `false`. Der Player zeigt die kompakte Attributionskennzeichnung nur bei `true`; der Pflichttext ist über deren Info-Schaltfläche und dauerhaft im Admin-Bereich erreichbar. Auch ein geschätzter Gesichtstreffer zu einer TMDB-Zusatzperson setzt `tmdb=true` und zeigt die Kennzeichnung.
- **Bildroute:** Für TMDB-Zusatzeinträge gilt `characterImageId: "tmdb"`. Der Player lädt das Bild über dieselbe geschützte Route wie lokale Charakterbilder: `GET /SmartXRay/Items/{itemId}/Characters/{key}/Image`. Die Route prüft Anmeldung, Benutzerzugriff auf die Fassung und ob der Schlüssel in der aktuellen Ansicht tatsächlich als TMDB-Zusatz markiert ist. Importierte oder bereits vorhandene Einträge können diesen Weg nicht für TMDB missbrauchen.
- **Lazy Download:** Fehlt das Bild lokal, lädt der Server es bei Bedarf von `https://image.tmdb.org/t/p/w185/<profilePath>` herunter, prüft HTTPS, Host, Pfad, Größe (höchstens 2 MiB) und Magic Bytes (JPEG, PNG oder WebP), schreibt es atomar nach `<DataPath>/smart-xray/tmdb/portraits/<personId>.jpg` und liefert es mit erkanntem Content-Type aus. Nach Ablauf der Frische wird es beim nächsten Bedarf aktualisiert. Die TMDB-Bild-URL und der relative Profilpfad werden nie an den Client gesendet; der Client erhält nur die Plugin-Bildroute. Bei Fehlern antwortet die Route mit 404, sofern kein gültig gespeichertes Bild vorliegt; die übrigen Einträge bleiben nutzbar.
- **Lokale Priorität:** Lokale Jellyfin-Credits und Zeitachsen-Credits haben Vorrang. TMDB ändert weder deren Schlüssel noch deren Bilder, Rollen oder Stimmen.
- **Geschätzte Treffer:** TMDB-Zusatzpersonen erscheinen nur mit einem Gesichtstreffer in der Szene, nicht automatisch als anwesend. Solche Treffer setzen voraus, dass die TMDB-Anzeige aktiv und das Face-Gate vollständig offen war und eine nutzbare Referenz (bei TMDB-Zusatzpersonen typischerweise eine TMDB-Referenz) vorhanden war. Sie werden als geschätzte Treffer mit TMDB-Hinweis dargestellt. Die API kennzeichnet lokale Gesichtstreffer mit `estimated: true`.

Die vollständige Antwortstruktur steht in [API.md](API.md#anzeige).

## Cache, Fristen und Bereinigung

Die TMDB-Anzeige-Anreicherung ergänzt SQLite additiv um `tmdb_cache` (Schema 3; Gesamtschema seit 0.4.1.0: 5, seit 0.4.0.0: 4). Die Tabelle hat die Schlüssel `key` und speichert `state`, `doc`, `fetched`, `nextAttempt` und `attempts`. Es werden keine Szenen, Auftrittszeiten, Sprachrollen, Bilder oder Schlüsselwerte in der Tabelle abgelegt. Anzeige-Porträts liegen separat unter `<DataPath>/smart-xray/tmdb/portraits/`. Das Gesamtschema 5 umfasst zusätzlich `face_reference_fetches` sowie `face_windows.ref_sources` und `face_windows.diag`; die 0.5.0.0-Charaktererweiterung hebt das Schema mit der additiven Tabelle `cast_edits` auf 6 (siehe [Architektur](Architektur.md#sqlite-schema-6)).

- **Frische 30 Tage.** Erfolgreich abgerufene Credits werden 30 Tage ohne neuen Abruf verwendet. Danach wird beim nächsten Bedarf aktualisiert.
- **Stale-Anzeige bis 180 Tage.** Schlägt eine Aktualisierung fehl, bleibt ein gültiger alter Stand bis zur harten Grenze von 180 Tagen nutzbar und wird weiter angezeigt. Für neue Ansichten wird er ab 180 Tagen nicht mehr verwendet; die nächste Bereinigung entfernt ihn und invalidiert die Ansichten.
- **Harte 180-Tage-Grenze.** Der Zeitstempel `fetched` beginnt mit jedem erfolgreichen Abruf neu. Ältere Zeilen werden bei der Bereinigung entfernt; die Ansicht ignoriert sie bereits vorher. Die Grenze hält die TMDB-Vorgabe von höchstens sechs Monaten Cache-Dauer ein.
- **Negative Frist 24 Stunden.** Antworten mit 404 oder leere Credits werden 24 Stunden negativ gespeichert.
- **Bereinigung.** Der Hintergrunddienst prüft höchstens alle zehn Minuten, ob Zeilen und Porträtdateien älter als 180 Tage sind, und entfernt sie. Die Bereinigung läuft unabhängig von einer gerade aktiven Wiedergabe. Ohne laufenden Dienst findet sie nicht statt.
- **Ansichten.** Erfolgreiche Abrufe, Fehlerstatus und Einstellungsänderungen invalidieren die betroffenen Ansichten. Die übrigen Caches (Metadaten, Szenenansichten) bleiben unberührt.

Eine TMDB-Antwort wird auf 1 MiB begrenzt; Bilder auf 2 MiB. Bei ungültigen oder übergroßen Antworten wird kein Inhalt gespeichert. **TMDB-Gesichtsreferenzen** haben einen eigenen Speicher und eigene Fristen (150 Tage, siehe unten); sie werden von dieser Bereinigung nicht erfasst, sondern beim Start und im Hintergrunddienst eigenständig bereinigt.

## Fehler, Wiederholungen und Status

- **Netzwerk-, JSON- oder Formfehler sowie allgemeine 5xx-Antworten:** speichern einen Fehlerstatus und sperren den nächsten Versuch mit wachsendem Backoff (30 Sekunden, dann verdoppelnd bis höchstens eine Stunde). Ein noch gültiger Cache bleibt nutzbar.
- **HTTP 429 oder 503:** berücksichtigen `Retry-After`, begrenzt auf 30–3600 Sekunden. Ohne verwertbaren Header gilt eine Minute.
- **HTTP 404 oder leere Credits:** negative Frist von 24 Stunden.
- **HTTP 401 oder 403:** markieren die Schlüsselquelle 24 Stunden als ungültig; in dieser Zeit werden keine weiteren TMDB-Abrufe mit derselben Quelle versucht. Die Sperre ist an den Hash aus Quelle und Schlüssel gebunden, sodass ein korrigierter Schlüssel nach einem Neustart sofort versucht wird. Ein neuer Schlüssel, ein Wechsel der Quelle, ein erfolgreicher Abruf oder **Einstellungen speichern** setzt die Sperre zurück. Die Admin-Ansicht zeigt dann **ungültig**. Die Sperre gilt gemeinsam für Anzeige und Referenzabruf.
- **Timeout:** Jede Anfrage hat ein Zeitlimit von 10 Sekunden. Es werden ausschließlich die festen HTTPS-Hosts `api.themoviedb.org` und `image.tmdb.org` verwendet; Redirects und Cookies sind deaktiviert.
- **Fehlerisolation:** TMDB-Fehler brechen keinen Szenen-, Import- oder Gesichtsjob ab. Logs nennen nur die Fehlerart und keine URL, keinen Schlüssel und keine Bildpfade.
- **Status:** **Bereit** ist kein Live-Test. Ein Titel kann trotz Status „Bereit“ wegen eines 404, einer leeren Antwort, eines Netzwerkfehlers oder eines abgelehnten Schlüssels ohne Ergänzung bleiben. Gespeicherte Zusatzeinträge können bis zur harten Grenze weiter erscheinen, auch wenn ein späterer Aktualisierungsversuch fehlschlägt.
- **Referenzabruf:** Je Person gilt ein Budget von 30 Sekunden, je Aufruf ein Gesamtbudget von 60 Sekunden, je Bild 10 Sekunden. Leere oder 404-Galerien warten 24 Stunden; unvollständige Downloads werden nach 1 Stunde aufgefahren und gelten bis dahin nicht als fertig. Transport-, Rate-Limit- und Auth-Fehler brechen den Lauf ab; ein 401/403 setzt die gemeinsame 24-Stunden-Sperre, aber keinen zusätzlichen Personen-Cooldown. Fehler je Person oder Bild werden abgefangen; gespeicherte Bilder bleiben erhalten. Die Antwort meldet `saved`, `skipped`, `contacted`, `waiting` und `retryAfterSeconds`; die Verwaltung zeigt „kontaktiert“ und „warten“. Siehe den Abschnitt [TMDB-Gesichtsreferenzen](#tmdb-gesichtsreferenzen-0400).

## TMDB-Gesichtsreferenzen (0.4.0.0)

### Voraussetzungen

Ein TMDB-Abruf für Gesichtsreferenzen findet nur statt, wenn **alle** Bedingungen erfüllt sind:

1. **Ausdrückliche schriftliche Sondervereinbarung.** Der Betreiber besitzt eine ausdrückliche schriftliche Sondervereinbarung mit TMDB **außerhalb der Standard-API-Bedingungen** für den biometrischen Abgleich mit TMDB-Personenbildern und bewahrt sie auf. Die Standardbedingungen untersagen ML/KI-Nutzung und sehen dafür keine Standardfreigabe vor; §1.C untersagt auch Ableitungen, und die Behandlung von Embeddings/Ausschnitten ist unklar. Die Software prüft die Vereinbarung nicht.
2. **Einstellung.** In der Verwaltung unter **Lokale Gesichtserkennung** ist **TMDB-Porträts zusätzlich als Referenzen verwenden (Standard: aus)** aktiviert (`FaceTmdbReferences=true`).
3. **Umgebungs-Selbstauskunft.** Die Serverumgebungsvariable `SMARTXRAY_TMDB_FACE_REFERENCES` ist auf `1` gesetzt (nur der exakte Wert `1`, Leerraum wird ignoriert, zählt). Das ist die Selbstauskunft des Betreibers.
4. **TMDB-Schlüssel.** Ein formal gültiger Schlüssel ist gemäß [Schlüsselquellen und Status](#schlüsselquellen-und-status) vorhanden und nicht als abgelehnt gesperrt.
5. **Gesichtserkennung und Titel.** Die Gesichtserkennung ist aktiviert, die Bibliothek freigegeben und der Titel aufgelöst.

Fehlt eine Bedingung, ist der Button **TMDB-Referenzen laden** deaktiviert und die Verwaltung nennt den Grund. Ein `FaceTmdbReferences=true` ohne Selbstauskunft bleibt wirkungslos. Umgekehrt bewirkt die Umgebungsvariable allein nichts. Die TMDB-**Anzeige** ist von alledem unabhängig und benötigt weder die Umgebungsvariable noch ein geöffnetes Face-Gate; für TMDB-Zusatzkandidaten muss sie zusätzlich aktiv sein.

### Ablauf und Grenzen

- **Nur auf ausdrückliche Admin-Anfrage.** Der Abruf erfolgt ausschließlich durch **TMDB-Referenzen laden** im Dashboard (`POST /SmartXRay/Items/{itemId}/References/Tmdb`, mit Elevation). Der Worker und die Analyse lösen keinen TMDB-Abruf aus. Fehlt eine Voraussetzung, antwortet die Route mit 409 und sendet kein HTTP an TMDB. Sind alle Voraussetzungen erfüllt, kann die Route zuvor die normale TMDB-Anzeige-Anreicherung (Credits) anstoßen, sofern die Anzeige aktiviert ist; das ist kein Gesichtsreferenz-Abruf. Kandidaten mit TMDB-ID sind lokale Schauspieler mit TMDB-ID und – nur bei aktiver Anzeige und vollständig offenem Gate – TMDB-Zusatzpersonen aus dem Anzeige-Cache.
- **Endpunkt und Bilder.** Gelesen wird `https://api.themoviedb.org/3/person/{personId}/images`; die Bilder werden von `https://image.tmdb.org/t/p/h632/<Profilpfad>` geladen. Es gelten die festen Hosts, HTTPS, geprüfte Profilpfade und die bestehenden Größen- und Zeitgrenzen (Liste höchstens 256 KiB, Bild höchstens 8 MiB, 10 s pro Bild, 30 s je Person, 60 s je Aufruf). Nur JPEG, PNG und WebP mit passenden Magic Bytes werden gespeichert. Die Profilmetadaten (Breite, Höhe, Bewertung, Hochformat) werden ausgewertet: Bilder unter 100 px (sofern Metadaten vorhanden sind) werden verworfen; bessere und hochformatige Profile stehen vorn. Ausgewählt werden bis zu **6** Bilder in `h632`.
- **Mengen und Rotation.** Pro Person werden höchstens **6** Bilder gespeichert. Pro Aufruf werden höchstens **16** Kandidaten mit TMDB-ID kontaktiert, die weniger als 6 gültige TMDB-Referenzen und weniger als 8 Referenzen insgesamt haben; zuerst Kandidaten ohne nutzbare Referenz, dann ohne früheren Versuch vor bereits versuchten, lokale Besetzung vor TMDB-Zusatzpersonen, zuletzt der ältere Versuch. Wer wegen eines Cooldowns nicht kontaktiert wird, wird in `waiting` gezählt und beim nächsten Aufruf wieder berücksichtigt. Der Abrufstatus liegt in `face_reference_fetches` (Versuche, letzter Versuch, Retry-Zeit, Zahl gültiger Profile, zuletzt gespeicherte Bilder; keine Schlüssel, Bilder oder Pfade). Leere oder 404-Galerien warten **24 Stunden**; unvollständige Bilddownloads werden **1 Stunde** später aufgefahren (Top-up) und gelten bis dahin nicht als fertig. Transport-, Rate-Limit- und Authentifizierungsfehler brechen den Lauf ab, statt bis zu 16 Kandidaten mit demselben Fehler zu kontaktieren. Die Antwort meldet `saved`, `skipped`, `contacted`, `waiting` und `retryAfterSeconds`; die Verwaltung zeigt „kontaktiert“ und „warten“. `skipped` zählt die im Aufruf berücksichtigten Kandidaten (kontaktiert oder über der 16er-Grenze liegend), für die kein neues Bild gespeichert wurde; Kandidaten im Cooldown stehen in `waiting`, Kandidaten ohne TMDB-ID oder mit vollständiger Galerie sind nicht Teil der Zählung.
- **Gültigkeit und Bereinigung.** TMDB-Referenzen sind **150 Tage** ab Speicherung gültig. Abgelaufene Referenzen werden nicht mehr verwendet. Seit 0.4.1.0 entfernt der Dienst sie beim Start und danach im Hintergrunddienst (gedrosselt, etwa alle zehn Minuten) samt Dateien aus `face_references` und `references/`; wurden dabei Referenzen entfernt, werden alle abgeschlossenen Fenster verworfen. Zusätzlich bereinigt die nächste Auflösung. Eine erneute Anfrage kann sie bei weiterhin gültiger Sondervereinbarung neu laden; ein Teilabruf wird nach dem Cooldown aufgefahren.
- **Ablage und Rechte.** Die Bilder liegen mit Zufallsnamen unter `<DataPath>/smart-xray/references/`; die Metadaten in `face_references` mit `source='tmdb'`, `rights='tmdb-written-permission-attested'` und `expires`. Die Rechte-Kennzeichnung wird in der Oberfläche als „schriftliche TMDB-Freigabe – Selbstauskunft, ungeprüft“ angezeigt. Die Referenzen zählen zum Limit von 8 Referenzen pro Identität und können im Dashboard einzeln gelöscht werden; das Löschen einer TMDB-Referenz setzt den Abrufstatus der Identität zurück.
- **Keine Anzeige-Wirkung.** TMDB-Referenzbilder erscheinen nicht als Anzeige-Porträts. TMDB-Referenzen werden nie in `tmdb_cache` (außer der gemeinsamen `__auth__`-Sperrzeile) oder `tmdb/portraits/` geschrieben. Ein bereits vorhandenes Anzeige-Porträt derselben Person wird nicht als Gesichtsreferenz kopiert.
- **Gemeinsame Auth-Sperre.** Lehnt TMDB den Schlüssel mit 401/403 ab, wird die Schlüsselquelle wie bei der Anzeige für 24 Stunden gesperrt; die Sperre gilt für beide TMDB-Wege. Die `__auth__`-Zeile in `tmdb_cache` speichert dafür einen Hash aus Quellenbezeichnung und Schlüssel, keinen Klartext; ein korrigierter Schlüssel wird nach einem Neustart sofort versucht. Ein 401/403 setzt keinen zusätzlichen Personen-Cooldown. Anzeige-Credits und Anzeige-Porträtstatus werden vom Referenzabruf nicht gelesen oder geschrieben. Andere Fehler werden abgefangen; protokolliert wird nur die Fehlerart (keine URL, kein Schlüssel, kein Pfad).
- **Nach dem Laden.** Werden neue TMDB-Referenzen gespeichert, werden **alle** Gesichtsfenster – auch vorgemerkte und laufende – verworfen und Ansichten invalidiert, damit alte oder laufende Schätzungen nicht auf einer geänderten Referenzbasis stehen bleiben. Fenster müssen erneut geprüft werden.
- **Entzug der Selbstauskunft.** Wird `SMARTXRAY_TMDB_FACE_REFERENCES` entfernt oder die Einstellung ausgeschaltet, ist die Quelle wirkungslos. Die Einstellung auszuschalten verwirft alle Gesichtsfenster. Ein Entzug der Umgebungsvariablen wirkt erst nach einem Neustart; beim Start werden abgeschlossene Fenster mit `tm-`-Treffern verworfen und Fenster entfernt, deren Treffer nachweislich TMDB-Referenzen verwendet haben; Altzeilen ohne Herkunftsangabe werden konservativ entfernt. Die Bereinigung arbeitet fensterweise; lokale Treffer ohne TMDB-Herkunft in anderen Fenstern bleiben. Zusätzlich kann **Gesichtsergebnisse verwerfen** ausgeführt werden. Bei Widerruf oder unklarer Herkunft müssen **alle** Referenzen samt Dateien und Sicherungen gelöscht werden, nicht nur `source='tmdb'`; siehe [Löschung und Rückbau](#löschung-und-rückbau).

### Einstellung und Anzeige in der Verwaltung

- **Schalter:** **TMDB-Porträts zusätzlich als Referenzen verwenden (Standard: aus)**. Hinweis: „Die TMDB-API-Bedingungen untersagen ML/KI-Nutzung und sehen dafür keine Standardfreigabe vor. Nur bei ausdrücklicher schriftlicher Sondervereinbarung mit TMDB außerhalb der Standardbedingungen und gesetzter Server-Umgebungsvariable SMARTXRAY_TMDB_FACE_REFERENCES=1. Die Software prüft die Vereinbarung nicht; die Variable ist nur die Selbstauskunft des Betreibers. Ohne beides bleibt die Quelle wirkungslos. Die TMDB-Anzeige bleibt davon unabhängig.“
- **Übersicht:** Kennzahl **Referenzquellen** mit „Jellyfin/Altbestand an · TMDB aus“, „… · TMDB wirkungslos (Selbstauskunft fehlt)“ oder „… · TMDB wirkungslos (Schlüssel fehlt)“.
- **Titelbezogen:** Im Bereich **Gesichtsreferenzen** werden Quellenstatus, **TMDB-Freigabe (Selbstauskunft)** (gesetzt/fehlt), Schlüssel (Vorhanden/Fehlt), je Schauspieler Quellen, Rechte, Ablauf und Fehlgründe angezeigt. Die Rechte-Anzeige der TMDB-Referenz lautet „schriftliche TMDB-Freigabe – Selbstauskunft, ungeprüft“. Zusätzlich fasst das Objekt `windows` den Gesichtsabgleich zusammen: Fensterzähler, letzter Befund (z. B. „Treffer bestätigt“, „zu wenige verwertbare Beobachtungen“, „kein Referenzbild war für den Abgleich nutzbar“), nutzbare/vorgesehene Referenzbilder und verwertbare/untersuchte Beobachtungen. Fehlgründe: `tmdb_disabled`, `tmdb_permission`, `tmdb_key_missing`, `tmdb_not_fetched`, `tmdb_fetch_pending`, `tmdb_image_missing` (nur wenn keine nutzbare Referenz vorhanden ist); `tmdb_not_fetched` = noch kein Abrufversuch, `tmdb_fetch_pending` = Abruf unvollständig oder zurückgestellt, `tmdb_image_missing` = letzte Galerie ohne gültige Profile.
- **TMDB-only-Akteure:** „Nur TMDB-Zusatzperson: Sie erscheint ausschließlich als geschätzter Treffer und nicht automatisch als anwesend.“
- **Alle TMDB-Referenzen löschen:** Der Knopf im Bereich **Gesichtsreferenzen** ist unabhängig von der Selbstauskunft nutzbar, entfernt ausschließlich TMDB-Referenzen samt Dateien, leert `face_reference_fetches` und setzt alle Gesichtsfenster zurück. Einzel-Löschen ist nur bei als nutzbar gelisteten Referenzen sichtbar. Bei Widerruf oder unklarer Herkunft reicht dieser Knopf nicht, weil auch Admin-Uploads, Jellyfin-Bilder und Altbestand TMDB-Inhalt enthalten können; dann müssen alle Referenzen samt Dateien und Sicherungen gelöscht werden.

### Einhaltung – Kurzübersicht

| Anforderung | Umsetzung in Smart X-Ray 0.5.0.0 | Offener Punkt |
|---|---|---|
| ML/KI-Nutzung nach §1.C untersagt; keine Standardfreigabe | TMDB-Referenzquelle standardmäßig aus; Gate für Referenzabruf und – nur bei aktiver Anzeige – TMDB-Zusatzkandidaten; nur Admin-Anfrage; getrennte Ablage; keine Verwendung der Anzeige-Porträts als Referenzbilder; keine Trainings-/Validierungsnutzung | Schriftliche Sondervereinbarung wird nur per Selbstauskunft bestätigt, nicht geprüft; Auslegung von §1.C für Inferenz; Umfang der Vereinbarung (Credits als Kandidaten, Cache-Kopien); indirekte Herkunft über Jellyfin/Altbestand/Uploads wird von den Gates nicht erfasst |
| Ableitungen/Embeddings (§1.C) | Einbettungen und Gesichtsausschnitte werden nicht persistiert; keine Weitergabe von TMDB-Daten an Dritte | §1.C untersagt Ableitungen; ob Embeddings, Ausschnitte oder ähnliche abgeleitete Nutzungen zulässig wären, ist unklar; eine Sondervereinbarung müsste dies klären |
| Cache höchstens 6 Monate (§1.C) | 150 Tage für TMDB-Referenzen; 180 Tage für Anzeige-Cache; abgelaufene Referenzen werden nicht genutzt und beim Start sowie im Hintergrund (etwa alle 10 min) bereinigt | Sicherungen können ältere Kopien enthalten; Kopien in Jellyfin-Bildern und Altbestand werden nicht von Smart X-Ray verwaltet |
| Löschung nach Beendigung (§1.D) | Einzelnes Löschen; Batch; automatische Ablaufbereinigung | Keine automatische Kündigungserkennung; vollständige Löschung (inkl. **aller** Referenzen, Dateien, Anzeige-Cache, Sicherungen) ist Betreiberaufgabe; siehe unten |
| Attribution (§3, FAQ) | Logo + Pflichttext dauerhaft im Dashboard unter „Quellen und Lizenzen“; bei TMDB-Inhalten im Player Logo + Info-Schaltfläche, die Pflichttext und deutschen Hinweis aufklappt | FAQ- und Terms-Wortlaut weichen ab; vollständige sichtbare Attribution im Admin-Bereich, im Player standardmäßig eingeklappt (Risiko); API-Clients müssen Logo/Pflichttext selbst dauerhaft einbinden; Betreiber darf Attribution nicht entfernen |
| Keine kommerzielle Nutzung ohne Vereinbarung (§2.A) | – | Betreiberpflicht |
| Rechte an Bildern | Herkunft/Rechte gekennzeichnet | Betreiberpflicht; TMDB-Sondervereinbarung klärt keine Urheber-/Persönlichkeitsrechte |
| Indirekte TMDB-Herkunft | Nicht von den Gates erfasst; keine Umgehung | Jellyfin-Bilder, Altbestand und Admin-Uploads können TMDB-Inhalt sein; Betreiber muss Herkunft und Rechte prüfen |

## Datenschutz und Backup

- **Externer Abruf.** Bei aktivierter Anzeige geht der Titel als TMDB-Film- oder Serien-/Staffel-/Folgenkennung an `api.themoviedb.org`; der Schlüssel wird je nach Quelle im Header oder in der Anfrage-URL an TMDB übertragen. Porträts werden von `image.tmdb.org` geladen. Bei aktivierter Referenzquelle geht zusätzlich die TMDB-Personen-ID an `api.themoviedb.org` und es werden Personenfotos von `image.tmdb.org` geladen. Benutzer-ID, Wiedergabezeit, Jellyfin-Sitzung, Mediendateien und Gesichtserkennungsergebnisse werden dabei nicht an TMDB gesendet; die für den Abruf nötigen TMDB-Kennungen und der Schlüssel verlassen den Server. Wie bei jedem externen Abruf sieht TMDB die Server-IP und die angefragten Kennungen.
- **Kein Upload von TMDB-Daten an den Szenenkatalog.** TMDB-Abrufe und der optionale Szenenkatalog sind getrennt. Der Szenenkatalog erhält keine TMDB-Credits oder -Bilder.
- **Schutz des Schlüssels.** Schlüssel nur in der Dienstumgebung oder der Jellyfin-TMDB-Plugin-XML hinterlegen, nicht in Kommandozeilen, Browser-Einstellungen, Tickets oder Logs. Die Plugin-Einstellungen enthalten keinen Schlüssel; die API liefert nur Status und Quellbezeichnung.
- **Cache und Backup.** Der Anzeige-Cache liegt in `<DataPath>/smart-xray/cache.db` (Tabelle `tmdb_cache`) und `<DataPath>/smart-xray/tmdb/portraits/`. TMDB-Gesichtsreferenzen liegen in `face_references` und `<DataPath>/smart-xray/references/`. Abrufstatus (`face_reference_fetches`) und Herkunft/Befund (`face_windows.ref_sources`, `face_windows.diag`) sind Metadaten ohne Bilder, Einbettungen, Pfade oder Schlüssel; die `__auth__`-Zeile enthält nur einen Hash aus Quelle und Schlüssel. Alle gehören zum Datenordner `smart-xray` und damit in ein konsistentes Backup bei gestopptem Server. Die TMDB-Anzeigeporträts sind nicht mit dem Gesichtserkennungs-Referenzspeicher unter `references/` oder dem Altbestand unter `portraits/` identisch.
- **Abschalten.** Funktion im Dashboard ausschalten und speichern: keine neuen TMDB-Abrufe, gespeicherte Zusatzeinträge werden nicht mehr angezeigt, abgeschlossene Fenster mit `tm-`-Treffern werden verworfen. Der Cache bleibt für eine spätere Reaktivierung bis zur Frist erhalten.

## Löschung und Rückbau

TMDB-Daten existieren in Smart X-Ray an mindestens drei Stellen; hinzu kommen Metadaten:

1. **Anzeige-Credits:** Tabelle `tmdb_cache` in `<DataPath>/smart-xray/cache.db`.
2. **Anzeige-Porträts:** `<DataPath>/smart-xray/tmdb/portraits/`.
3. **Gesichtsreferenzen (optional):** Zeilen mit `source='tmdb'` in `face_references` und die zugehörigen Dateien unter `<DataPath>/smart-xray/references/` (erkennbar an den Metadaten; die Dateinamen sind zufällig).
4. **Metadaten:** `face_reference_fetches` (Abrufstatus), `face_windows.ref_sources`/`diag` (Herkunft und Befund) und die `__auth__`-Zeile in `tmdb_cache` (Hash aus Quelle und Schlüssel). Sie enthalten keine Bilder oder Schlüsselwerte.

**Einzelne TMDB-Referenzen löschen:** Im Dashboard bei der Person **Löschen** wählen. Der Server entfernt Datensatz und verwaltete Datei, setzt den Abrufstatus der Identität zurück und verwirft alle Gesichtsfenster. Der Knopf ist nur sichtbar, solange die TMDB-Referenz als nutzbar gelistet ist. Nach einem Entzug der Selbstauskunft erscheinen gespeicherte TMDB-Referenzen nicht mehr in der Liste; dann ist **Alle TMDB-Referenzen löschen** der Weg.

**Alle TMDB-Referenzen löschen (Batch):** Der Dashboard-Knopf **Alle TMDB-Referenzen löschen** im Bereich **Gesichtsreferenzen** ist unabhängig von der TMDB-Selbstauskunft nutzbar (nur eine Titelauswahl ist nötig). Nach der Bestätigung sendet er `POST /SmartXRay/References/Tmdb/Delete` (Administratorrechte), zeigt die Anzahl entfernter Referenzen (`{"deleted": n}`) und lädt Liste und Statistik neu. Die Route entfernt alle Zeilen mit `source='tmdb'` in `face_references` samt ihren verwalteten Dateien, leert `face_reference_fetches` und verwirft alle Gesichtsfenster – auch vorgemerkte und laufende. Operator-, Jellyfin- und Altbestandsreferenzen bleiben unberührt. Sie ist für die Bereinigung nach Entzug der Selbstauskunft geeignet, **nicht aber für einen vollständigen Widerruf oder bei unklarer Herkunft**: Dann können auch Admin-Uploads, Jellyfin-Bilder und Altbestandskopien TMDB-Inhalt enthalten. Alternativ bei gestopptem Dienst `DELETE FROM face_references WHERE source='tmdb'` und die zugehörigen Dateien unter `references/` entfernen.

**Alle Referenzen verwerfen:** **Gesichtsergebnisse verwerfen** verwirft alle Gesichtsfenster (auch vorgemerkte und laufende) und **keine** Referenzen. Für eine vollständige Löschung aller Referenzen (auch Operator-, Jellyfin- und Altbestandskopien) Jellyfin stoppen, `<DataPath>/smart-xray/references/` entfernen und die Tabelle `face_references` leeren; zusätzlich `face_reference_fetches` leeren. Solange die Jellyfin-/Altbestandsquelle aktiv ist, werden diese Quellen beim nächsten Bedarf erneut importiert. Das Abschalten der Gesichtserkennung verwirft alle Gesichtsfenster; Referenzen bleiben dabei erhalten.

**Anzeige-Cache entfernen:** Funktion ausschalten, Jellyfin stoppen, `<DataPath>/smart-xray/tmdb/portraits/` entfernen und die Zeilen der Tabelle `tmdb_cache` in `cache.db` löschen. Ein Löschen der gesamten `cache.db` entfernt zugleich Zeitachsen, Stimmenkorrekturen und Gesichtsergebnisse und sollte nur bewusst erfolgen. Der automatische 180-Tage-Lauf entfernt Cache-Inhalte auch ohne manuellen Eingriff.

**Einzelne Funktion abschalten:** TMDB-Anzeige im Dashboard ausschalten und speichern; keine neuen Anzeigeabrufe, gespeicherte Zusatzeinträge werden nicht mehr angezeigt, abgeschlossene Fenster mit `tm-`-Treffern werden verworfen. Den Cache bei Bedarf wie oben entfernen. Für die Referenzquelle `FaceTmdbReferences` ausschalten (verwirft alle Gesichtsfenster) und `SMARTXRAY_TMDB_FACE_REFERENCES=1` aus der Dienstkonfiguration entfernen; Jellyfin neu starten.

**Vollständige Löschung nach TMDB-Kündigung, Widerruf oder bei unklarer Herkunft:** Wenn TMDB die Lizenz beendet, die Sondervereinbarung widerrufen wird oder die Herkunft von Referenzen unklar ist, verlangt §1.D die unverzügliche Löschung aller TMDB-Inhalte einschließlich Caches. Es reicht **nicht**, nur `source='tmdb'` zu löschen: Auch Admin-Uploads, Jellyfin-Personenbilder und der Altbestand können TMDB-Inhalt enthalten. Dann:

1. Gesichtserkennung und TMDB-Anzeige im Dashboard ausschalten; `SMARTXRAY_TMDB_FACE_REFERENCES=1` aus der Dienstkonfiguration entfernen; Jellyfin neu starten.
2. Jellyfin stoppen und sichern, falls nötig.
3. **Alle** Referenzen entfernen: `DELETE FROM face_references;` und `DELETE FROM face_reference_fetches;` sowie alle Dateien unter `<DataPath>/smart-xray/references/`. Zusätzlich prüfen und löschen, was TMDB-Inhalt enthalten kann: Admin-Uploads, Jellyfin-Personenbilder (Jellyfin-Bildspeicher) und der Altbestand `<DataPath>/smart-xray/portraits/` (Originale; Smart X-Ray verwaltet diese Bestände nicht). Die Quellenkennzeichnung in `face_references` beweist keine Herkunft.
4. Den Anzeige-Cache (`tmdb_cache`) und die Anzeige-Porträts (`tmdb/portraits/`) entfernen. Soll die gesamte `cache.db` nicht gelöscht werden, gezielt `DELETE FROM tmdb_cache;` ausführen; das entfernt auch die `__auth__`-Zeile und alle Anzeige-Credits. Ein Löschen der ganzen `cache.db` entfernt zusätzlich Zeitachsen, Stimmenkorrekturen und Gesichtsergebnisse und sollte nur bewusst erfolgen.
5. Den TMDB-Schlüssel in der Dienstumgebung bzw. der TMDb-Plugin-Konfiguration entfernen und beim Anbieter widerrufen.
6. **Sicherungen bereinigen:** Ältere Backups des Datenordners (einschließlich `cache.db`, `references/`, `portraits/` und `tmdb/portraits/`) können TMDB-Inhalte über die Frist hinaus enthalten. Aufbewahrungsfristen und Löschkonzept für Sicherungen anpassen und auch dort alle Referenzen entfernen.
7. Prüfen, ob TMDB-Bilder in Jellyfin-Personenbildern oder im Altbestand `smart-xray/portraits/` stammen und dort gelöscht werden müssen. Diese Bestände verwaltet Smart X-Ray nicht; die Kopien unter `references/` werden mit entfernt.

Das Plugin erkennt eine Kündigung oder einen Widerruf nicht automatisch. Die 150-/180-Tage-Bereinigung ist keine Reaktion auf eine Kündigung. Die vollständige Löschung ist Betreiberaufgabe; diese Schritte sind eine technische Anleitung, keine Rechtsberatung.
