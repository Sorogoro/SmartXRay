# TMDB-Besetzung und -Porträts (Anzeige und optionale Gesichtsreferenzen)

Smart X-Ray kann seit 0.3.0.0 optional fehlende Besetzungsangaben und Porträts für Filme und Serienfolgen aus TMDB ergänzen. Die Funktion ist **standardmäßig aus**, benötigt einen vom Betreiber selbst bereitgestellten TMDB-Schlüssel und ist für die Anzeige bestimmt: Sie liefert keine Szenenzeiten.

Seit 0.4.0.0 gibt es zusätzlich eine **davon getrennte, standardmäßig ausgeschaltete** Möglichkeit, TMDB-Personenbilder als Referenzen für die lokale Gesichtserkennung zu nutzen. Sie ist nur zulässig, wenn der Betreiber eine **ausdrückliche schriftliche TMDB-Freigabe für den biometrischen Abgleich** besitzt und diese über die Serverumgebungsvariable `SMARTXRAY_TMDB_FACE_REFERENCES=1` bestätigt. Ohne diese Freigabe bleibt die TMDB-Referenzquelle wirkungslos; die TMDB-Anzeige bleibt davon unabhängig.

Die Ergänzung ist eine Anzeige-Hilfe, keine geprüfte Szenenzuordnung. Ob und wie TMDB-Daten genutzt werden, entscheidet der Betreiber nach eigener Prüfung der [TMDB-API-Bedingungen](https://www.themoviedb.org/api-terms-of-use). Diese Doku ist keine Rechtsberatung.

## Zweck und Grenzen der Anzeige

- **Ergänzt Besetzung.** Für Filme werden die Film-Credits, für Episoden die Credits der konkreten Staffel und Folge (jeweils `cast` und `guest_stars`) abgefragt. Serienweite Aggregate, Such- oder Find-Endpunkte werden nicht verwendet.
- **Nur fehlende Personen.** Zusätzliche Einträge entstehen nur, wenn der normalisierte Name nicht bereits in der lokalen Jellyfin-Besetzung oder in einer importierten Zeitachse vorkommt. Ein bereits vorhandener Eintrag wird nicht um ein TMDB-Bild ergänzt. Bei gleichem normalisierten Namen und gleicher Rolle oder bei einem Schlüsselkonflikt wird der TMDB-Eintrag ausgelassen.
- **Ein Eintrag pro Person, höchstens 100.** Doppelte TMDB-Personen-IDs werden zusammengeführt. Eine einzelne Antwort enthält höchstens 100 zusätzliche Einträge. Ungültige Namen, Rollen, Profile oder Bestellwerte werden verworfen.
- **Nur im View-Layer.** TMDB-Anzeigedaten werden erst beim Aufbau der Anzeigeansicht ergänzt. `Media.Cast` bleibt die lokale Jellyfin-Besetzung; `media.credits` in SQLite wird nicht verändert. Die Zusatzeinträge haben den Schlüssel `tm-<tmdbPersonId>-<roleHash>`, `imageId: null` und `characterImageId: "tmdb"`.
- **Keine Szenenzeiten.** TMDB liefert nur Besetzung, Rollen und relative Profilpfade. Szenen, Auftrittszeiten, Stimmen und Sprachrollen kommen weiterhin ausschließlich aus importierten Zeitachsen, lokaler Gesichtserkennung oder manuellen Korrekturen. TMDB verbessert die Szenengenauigkeit nicht.
- **Anzeige-Porträts nie als Referenz.** Die TMDB-Anzeige-Porträts (`w185` unter `<DataPath>/smart-xray/tmdb/portraits/`) und die Credits in `tmdb_cache` werden **nicht** als Gesichtsreferenz, nicht als Einbettungsgrundlage und nicht als Ersatz für lokale Porträts verwendet. Für Gesichtsreferenzen gibt es einen eigenen, nur auf ausdrückliche Admin-Anfrage befüllten Speicher (siehe unten).
- **TMDB liefert keine Gesichtsreferenzen an die Anzeige.** Die optionale TMDB-Referenzquelle (unten) ist kein Bestandteil der Anzeige und ändert weder `Media.Cast` noch Anzeige-Porträts. TMDB-Zusatzpersonen können als geschätzte Gesichtstreffer erscheinen; das ist getrennt von der Anzeige-Anreicherung.
- **Kein Vollscan.** Es gibt keine TMDB-eigene Warteschlange und keinen Bibliotheksscan. Vorhandene Worker-Jobs rufen TMDB für geöffnete oder gespielte Titel auf; siehe [Wann TMDB abgefragt wird](#wann-tmdb-abgefragt-wird).

## Abgrenzung: Anzeige und Gesichtsreferenzen

Die beiden TMDB-Wege sind technisch und datenschutzrechtlich getrennt:

| Merkmal | TMDB-Anzeige (seit 0.3.0.0) | TMDB-Gesichtsreferenzen (0.4.0.0) |
|---|---|---|
| Zweck | Besetzung, Rollen und Porträts anzeigen | Referenzbilder für den lokalen Gesichtsabgleich |
| Schalter | `Tmdb` (Default aus) + Schlüssel | `FaceTmdbReferences` (Default aus) + `SMARTXRAY_TMDB_FACE_REFERENCES=1` + Schlüssel + schriftliche TMDB-Freigabe (Selbstauskunft) |
| Abfrage | Credits des Films/der Episode; Porträt `w185` bei Bedarf | Personenbilder der Person (`/person/{id}/images`), Bilder in `h632` |
| Auslösung | on-demand über vorhandene Hintergrundjobs beim Öffnen/Spielen/Importieren | ausschließlich ausdrückliche Admin-Anfrage im Dashboard; kein automatischer Abruf während der Analyse |
| Ablage | Tabelle `tmdb_cache`; Porträts unter `<DataPath>/smart-xray/tmdb/portraits/` | Tabelle `face_references`; Bilder unter `<DataPath>/smart-xray/references/` |
| Frist | 30 Tage frisch, bis 180 Tage stale, danach bereinigt | 150 Tage, danach nicht mehr genutzt und bereinigt |
| Umfang | bis 100 Zusatzpersonen; max. 2 MiB pro Porträt | max. 6 Bilder pro Person und Aufruf; max. 16 Personen pro Aufruf; max. 8 Referenzen pro Identität |
| Zugriff auf den anderen Weg | liest und schreibt nie `face_references` oder `references/` | Der Referenzabruf liest und schreibt keine Anzeige-Credits und keinen Anzeige-Porträtstatus; aus `tmdb_cache` nutzt er nur die gemeinsame `__auth__`-Sperrzeile. Anzeige-Porträts werden nie kopiert. Die Kandidatenauflösung liest gecachte Anzeige-Credits nur bei vollständig offenem Gate für TMDB-Zusatzkandidaten (kein HTTP; siehe unten) |
| Rechte | TMDB-Bedingungen, Attribution; kommerzielle Nutzung nur mit Vereinbarung | zusätzlich schriftliche TMDB-Freigabe für den biometrischen Abgleich; Nachweis beim Betreiber |

**Gemeinsam** ist nur die TMDB-Schlüsselauflösung und die 24-Stunden-Sperre nach einer 401/403-Antwort: Lehnt TMDB den Schlüssel ab, gilt die Sperre für weitere TMDB-Abrufe beider Wege. Die Anzeige- und Referenzdaten selbst bleiben getrennt.

**Kandidatenbildung nur bei vollständiger Freigabe:** Die Gesichtserkennung liest die bereits gecachten Anzeige-Credits (Namen, Rollen, TMDB-Personen-IDs) nur dann, um TMDB-Zusatzpersonen als Kandidaten zu führen, wenn die TMDB-Referenzquelle vollständig freigegeben ist: Einstellung `FaceTmdbReferences=true`, Umgebungsfreigabe `SMARTXRAY_TMDB_FACE_REFERENCES=1` und vorhandener Schlüssel. Ohne diese Freigabe bleiben TMDB-Extras reine Anzeige und gelangen nicht in den Gesichtserkennungspfad; lokale Jellyfin-Schauspieler mit TMDB-ID bleiben normale lokale Kandidaten. Es werden nie Anzeige-Porträts in die Gesichtserkennung kopiert und durch die Kandidatenbildung wird kein TMDB-Abruf ausgelöst. Die schriftliche TMDB-Freigabe sollte die Verwendung von TMDB-Credits als Kandidaten ausdrücklich einschließen. Bei ausgeschalteter TMDB-Anzeige bleiben nur lokale Jellyfin-Akteure Kandidaten; lokale Personen mit TMDB-ID können weiterhin Referenzen erhalten. Die Route `GET /SmartXRay/Items/{itemId}/References` aktualisiert bei aktiver TMDB-Anzeige zuvor die Anzeige-Credits, damit TMDB-Zusatzpersonen im Dashboard erscheinen.

## Rechtliche Grenzen und Attribution

Die [TMDB-API-Bedingungen](https://www.themoviedb.org/api-terms-of-use) (zuletzt aktualisiert 20.10.2023) untersagen in §1.C, die TMDB-APIs oder TMDB-Inhalte „in connection with, including for training, a machine learning (ML) or artificial intelligence (AI) based Application“ zu nutzen. §1.A stellt klar, dass TMDB sich die Nutzung für ML/KI vorbehält. Die Klausel ist nicht auf Training beschränkt: Auch die Verwendung von TMDB-Bildern als Referenz für ein ML-Gesichtsmodell fällt nach dem Wortlaut darunter. Smart X-Ray verwendet TMDB-Daten deshalb für die Anzeige und – nur nach ausdrücklicher schriftlicher Freigabe – als getrennte Referenzquelle; die TMDB-Referenzquelle ist standardmäßig aus. Es werden keine TMDB-Daten zum Trainieren oder Validieren von Modellen verwendet.

**Schriftliche Freigabe.** Die Bedingungen nennen eine schriftliche Vereinbarung ausdrücklich nur für kommerzielle Nutzung (§2.A); ein öffentlich dokumentiertes Verfahren für eine ML-Freigabe gibt es nicht. Der Betreiber muss eine ausdrückliche schriftliche TMDB-Freigabe für den biometrischen Abgleich einholen und aufbewahren. Die Umgebungsvariable `SMARTXRAY_TMDB_FACE_REFERENCES=1` ist nur eine Selbstauskunft; das Plugin kann die Freigabe nicht prüfen. Ohne Freigabe bleibt die Referenzquelle wirkungslos. Öffentliche Forenantworten von TMDB zu deterministischen Empfehlungen oder Text-Embeddings für die Suche sind keine Freigabe für die Gesichtserkennung; zu Gesichtserkennung mit TMDB-Porträts wurde keine allgemeine Ausnahme veröffentlicht.

**Attribution und Branding.** Die API-Bedingungen (§3) verlangen die Verwendung des TMDB-Logos und folgenden Pflichttext:

> This program uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.

Die [Developer-FAQ](https://developer.themoviedb.org/docs/faq) verlangt die Attribution außerdem in einem „About“- oder „Credits“-Bereich und nennt eine kürzere, abweichende Formel („This product uses the TMDB API but is not endorsed or certified by TMDB.“). Smart X-Ray verwendet den Wortlaut der API-Bedingungen.

Smart X-Ray zeigt das TMDB-Logo und den Pflichttext im Dashboard unter **Quellen und Lizenzen**; bei TMDB-Inhalten im Player erscheint der Pflichttext zusammen mit dem deutschen Hinweis „Besetzung und Bilder teilweise von TMDB. Nicht von TMDB unterstützt oder zertifiziert.“ Das Logo wird unverändert von den offiziellen [TMDB Logos & Attribution](https://www.themoviedb.org/about/logos-attribution) bezogen, ist weniger prominent als die Smart-X-Ray-Kennzeichnung und verlinkt auf <https://www.themoviedb.org>. Es darf nicht umgefärbt, verzerrt, gespiegelt oder gedreht werden. Die Attribution ist unabhängig davon Pflicht, ob nur die Anzeige oder zusätzlich die Gesichtsreferenzen genutzt werden.

**Rechte an Bildern.** Die Attribution ist keine Aussage über die Rechte an einzelnen Porträts oder Inhalten. TMDB beansprucht nach eigenen Angaben kein Eigentum an Bildern oder Daten und entfernt beanstandete Inhalte nach dem DMCA-Verfahren; die Rechte von Fotografen, Agenturen und abgebildeten Personen sind gesondert zu prüfen.

Weitere Pflichten des Betreibers:

- **Keine kommerzielle Nutzung ohne gesonderte Vereinbarung.** Die API-Bedingungen erlauben kommerzielle Nutzung nur mit einer separaten schriftlichen Vereinbarung mit TMDB (§2.A). Ob eine Nutzung kommerziell ist, muss der Betreiber prüfen.
- **Cache-Grenze.** TMDB-Inhalte dürfen höchstens sechs Monate gespeichert werden (§1.C). Smart X-Ray setzt 180 Tage für den Anzeige-Cache und 150 Tage für TMDB-Gesichtsreferenzen.
- **Löschung nach Beendigung.** Nach §1.D muss der Betreiber bei Beendigung/Entzug der Lizenz alle TMDB-Inhalte einschließlich Caches unverzüglich löschen. Das Plugin erkennt eine Kündigung nicht automatisch; siehe [Löschung und Rückbau](#löschung-und-rückbau).
- **Datenschutz und Persönlichkeitsrechte.** §1.C verbietet eine Nutzung, die Rechte von Personen verletzt. Die Verarbeitung von Gesichtsbildern zum Abgleich kann besondere Kategorien personenbezogener Daten betreffen (Art. 9 DSGVO); siehe [Gesichter.md](Gesichter.md#last-datenschutz-und-sicherheit).
- **Sonstige Bedingungen.** Die vollständigen Bedingungen, Änderungen und die Datenschutzerklärung von TMDB gelten zusätzlich. TMDB darf die Bedingungen jederzeit ändern (§10.H).

**Kandidatenbildung.** TMDB-Zusatzpersonen aus den gecachten Anzeige-Credits werden nur bei vollständig freigegebener TMDB-Referenzquelle als Gesichtskandidaten geführt (Einstellung + Umgebungsfreigabe + Schlüssel). Ohne Freigabe bleiben sie reine Anzeige. Die schriftliche TMDB-Freigabe sollte diesen Umfang – Verwendung von TMDB-Credits als Gesichtskandidaten – ausdrücklich einschließen. Diese Doku ist keine Rechtsberatung. Eine Übersicht der Anforderungen und offenen Punkte steht unter [Einhaltung – Kurzübersicht](#einhaltung--kurzübersicht).

## Schlüsselquellen und Status

Der Schlüssel wird ausschließlich serverseitig aufgelöst. Die Reihenfolge ist fest:

1. `SMARTXRAY_TMDB_TOKEN`: TMDB-v4-Bearer-Token (Länge 20–2048, nur ASCII-Buchstaben, Ziffern, `.`, `_`, `-`). Wird als `Authorization: Bearer …` gesendet.
2. `SMARTXRAY_TMDB_KEY`: TMDB-v3-API-Schlüssel (genau 32 Hexzeichen). Wird als `api_key` an die TMDB-Anfrage-URL angehängt; diese URL verlässt den Server nicht.
3. `<IApplicationPaths.PluginConfigurationsPath>/Jellyfin.Plugin.Tmdb.xml`, Feld `TmdbApiKey` (32 Hexzeichen). Die Datei wird nur gelesen, wenn sie regulär, nicht verlinkt und höchstens 128 KiB groß ist; es werden keine DTDs oder externen Entitäten zugelassen. Der Schlüssel wird nicht verändert.
4. Ein fest eingebauter Fallback-Schlüssel des Jellyfin-TMDB-Plugins wird **absichtlich nicht verwendet**.

Nur ein formal gültiger Schlüssel wird akzeptiert. Ist eine Umgebungsvariable vorhanden, aber formal ungültig, wird sie übersprungen und die nächste Quelle versucht. Der Schlüssel erscheint nicht in den Plugin-Einstellungen, in API-Antworten, in Logs oder in der SQLite-Datenbank. Gespeichert werden nur Status, Quellbezeichnung (`environment`, `jellyfin-plugin`) und Zeitpunkte; der Schlüsselwert selbst wird nicht persistiert. Umgebungsvariablen werden bei einem Dienstneustart neu gelesen.

`GET /SmartXRay/Admin` liefert zusätzlich `tmdb: {"ready": bool, "keySource": …}`. `keySource` ist `missing`, `environment`, `jellyfin-plugin` oder `invalid`. Die Verwaltungsseite zeigt:

| Anzeige | Bedeutung |
|---|---|
| **Aus** | `settings.tmdb` ist aus; es werden keine TMDB-Anzeigedaten ergänzt und keine TMDB-Anfragen für die Anzeige ausgelöst. |
| **Bereit** | Ein Schlüssel ist vorhanden und aktuell nicht als abgelehnt markiert. Das ist kein Live-Test: der Schlüssel kann bei der ersten Anfrage trotzdem abgelehnt werden. |
| **Schlüssel fehlt** | Die Funktion ist aktiviert, aber keine der drei Quellen liefert einen formal gültigen Schlüssel. |
| **ungültig** | TMDB hat den Schlüssel mit 401/403 abgelehnt; die Quelle ist für 24 Stunden gesperrt. |

`ready` und `keySource` im API-Objekt können auch bei ausgeschalteter Funktion einen Schlüsselstatus melden; maßgeblich für das Abrufen ist `settings.tmdb` zusammen mit dem Schlüsselstatus. Eine 401/403-Sperre gilt für 24 Stunden **gemeinsam** für Anzeige und Referenzabruf. Ein neuer Schlüssel, ein Wechsel der Quelle oder **Einstellungen speichern** setzt die Sperre zurück.

## Aktivierung der TMDB-Anzeige

1. Einen eigenen TMDB-Schlüssel beim Anbieter beantragen und die API-Bedingungen prüfen. Der Installer setzt **keinen** TMDB-Schlüssel; er prüft höchstens lesend, ob die Jellyfin-TMDB-Konfiguration bereits einen Eintrag enthält.
2. Schlüssel gemäß [Schlüsselquellen und Status](#schlüsselquellen-und-status) serverseitig setzen. Die TMDb-Konfigurationsseite in Jellyfin 12.4.0 bietet kein Schlüsselfeld; setze den Schlüssel deshalb über die Dienstumgebung und starte Jellyfin neu (siehe Abschnitt „Schlüssel auf einem nativen Ubuntu-/systemd-Server setzen“ weiter unten). Die XML-Quelle bleibt als Alternative für manuell gepflegte Konfigurationen nutzbar.
3. Im Dashboard unter **Plugins → Smart X-Ray → Bibliotheken und Datenquellen** die gewünschte Bibliothek freigeben und **TMDB-Besetzung und -Porträts ergänzen (nur Anzeige)** anhaken. **Einstellungen speichern.**
4. **Statistik aktualisieren** und die Zeile **TMDB** prüfen. Der erste Aufruf eines Titels oder eine Wiedergabe löst die on-demand-Anfrage aus; der erste Abruf kann bis zum nächsten Hintergrundlauf dauern.
5. Im Player erscheint die Ergänzung mit dem Attributionshinweis. Für eine reine TMDB-Anzeige ist keine Gesichtserkennung und kein lokales FFmpeg-Programm nötig.

Das Speichern der Einstellungen setzt eine bestehende 401/403-Sperre zurück und invalidiert aufbereitete Ansichten. Das Abschalten der Funktion stoppt neue Abrufe und blendet gespeicherte TMDB-Zusatzeinträge aus; der Cache bleibt bis zur Bereinigung oder manuellen Löschung bestehen.

Die TMDB-**Gesichtsreferenzquelle** wird getrennt aktiviert; die Voraussetzungen stehen unter [TMDB-Gesichtsreferenzen (0.4.0.0)](#tmdb-gesichtsreferenzen-0400). Kurz: schriftliche Freigabe einholen, `faceTmdbReferences` aktivieren, `SMARTXRAY_TMDB_FACE_REFERENCES=1` in der Dienstumgebung setzen, Jellyfin neu starten und im Bereich **Gesichtsreferenzen** **TMDB-Referenzen laden** wählen.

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

Diese Variable nur setzen, wenn die schriftliche TMDB-Freigabe für den biometrischen Abgleich vorliegt. Sie ist eine Selbstauskunft, kein Nachweis. Um sie zu entziehen, die Datei bzw. das Drop-in entfernen und Jellyfin neu starten; beim Start entfernt der Dienst abgeschlossene Gesichtsfenster mit Treffern zu TMDB-Zusatzpersonen, lokal erkannte Treffer bleiben. Zusätzlich kann **Gesichtsergebnisse verwerfen** ausgeführt werden.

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
- **`tmdb`-Flag:** `Result.tmdb` ist `true`, wenn die aktuell gelieferte Eintragsliste mindestens einen TMDB-Zusatzeintrag enthält; sonst `false`. Der Player zeigt den Attributionshinweis nur bei `true`. Auch ein geschätzter Gesichtstreffer zu einer TMDB-Zusatzperson setzt `tmdb=true` und zeigt den Hinweis.
- **Bildroute:** Für TMDB-Zusatzeinträge gilt `characterImageId: "tmdb"`. Der Player lädt das Bild über dieselbe geschützte Route wie lokale Charakterbilder: `GET /SmartXRay/Items/{itemId}/Characters/{key}/Image`. Die Route prüft Anmeldung, Benutzerzugriff auf die Fassung und ob der Schlüssel in der aktuellen Ansicht tatsächlich als TMDB-Zusatz markiert ist. Importierte oder bereits vorhandene Einträge können diesen Weg nicht für TMDB missbrauchen.
- **Lazy Download:** Fehlt das Bild lokal, lädt der Server es bei Bedarf von `https://image.tmdb.org/t/p/w185/<profilePath>` herunter, prüft HTTPS, Host, Pfad, Größe (höchstens 2 MiB) und Magic Bytes (JPEG, PNG oder WebP), schreibt es atomar nach `<DataPath>/smart-xray/tmdb/portraits/<personId>.jpg` und liefert es mit erkanntem Content-Type aus. Nach Ablauf der Frische wird es beim nächsten Bedarf aktualisiert. Die TMDB-Bild-URL und der relative Profilpfad werden nie an den Client gesendet; der Client erhält nur die Plugin-Bildroute. Bei Fehlern antwortet die Route mit 404, sofern kein gültig gespeichertes Bild vorliegt; die übrigen Einträge bleiben nutzbar.
- **Lokale Priorität:** Lokale Jellyfin-Credits und Zeitachsen-Credits haben Vorrang. TMDB ändert weder deren Schlüssel noch deren Bilder, Rollen oder Stimmen.
- **Geschätzte Treffer:** TMDB-Zusatzpersonen erscheinen nur mit einem Gesichtstreffer in der Szene, nicht automatisch als anwesend. Solche Treffer setzen voraus, dass eine vollständige TMDB-Referenzfreigabe bestand und eine nutzbare Referenz (bei TMDB-Zusatzpersonen typischerweise eine TMDB-Referenz) vorhanden war. Sie werden als geschätzte Treffer mit TMDB-Hinweis dargestellt.

Die vollständige Antwortstruktur steht in [API.md](API.md#anzeige).

## Cache, Fristen und Bereinigung

Die TMDB-Anzeige-Anreicherung ergänzt SQLite additiv um `tmdb_cache` (Schema 3; Gesamtschema seit 0.4.0.0: 4). Die Tabelle hat die Schlüssel `key` und speichert `state`, `doc`, `fetched`, `nextAttempt` und `attempts`. Es werden keine Szenen, Auftrittszeiten, Sprachrollen, Bilder oder Schlüsselwerte in der Tabelle abgelegt. Anzeige-Porträts liegen separat unter `<DataPath>/smart-xray/tmdb/portraits/`.

- **Frische 30 Tage.** Erfolgreich abgerufene Credits werden 30 Tage ohne neuen Abruf verwendet. Danach wird beim nächsten Bedarf aktualisiert.
- **Stale-Anzeige bis 180 Tage.** Schlägt eine Aktualisierung fehl, bleibt ein gültiger alter Stand bis zur harten Grenze von 180 Tagen nutzbar und wird weiter angezeigt. Für neue Ansichten wird er ab 180 Tagen nicht mehr verwendet; die nächste Bereinigung entfernt ihn und invalidiert die Ansichten.
- **Harte 180-Tage-Grenze.** Der Zeitstempel `fetched` beginnt mit jedem erfolgreichen Abruf neu. Ältere Zeilen werden bei der Bereinigung entfernt; die Ansicht ignoriert sie bereits vorher. Die Grenze hält die TMDB-Vorgabe von höchstens sechs Monaten Cache-Dauer ein.
- **Negative Frist 24 Stunden.** Antworten mit 404 oder leere Credits werden 24 Stunden negativ gespeichert.
- **Bereinigung.** Der Hintergrunddienst prüft höchstens alle zehn Minuten, ob Zeilen und Porträtdateien älter als 180 Tage sind, und entfernt sie. Die Bereinigung läuft unabhängig von einer gerade aktiven Wiedergabe. Ohne laufenden Dienst findet sie nicht statt.
- **Ansichten.** Erfolgreiche Abrufe, Fehlerstatus und Einstellungsänderungen invalidieren die betroffenen Ansichten. Die übrigen Caches (Metadaten, Szenenansichten) bleiben unberührt.

Eine TMDB-Antwort wird auf 1 MiB begrenzt; Bilder auf 2 MiB. Bei ungültigen oder übergroßen Antworten wird kein Inhalt gespeichert. **TMDB-Gesichtsreferenzen** haben einen eigenen Speicher und eigene Fristen (150 Tage, siehe unten); sie werden von dieser Bereinigung nicht erfasst.

## Fehler, Wiederholungen und Status

- **Netzwerk-, JSON- oder Formfehler sowie allgemeine 5xx-Antworten:** speichern einen Fehlerstatus und sperren den nächsten Versuch mit wachsendem Backoff (30 Sekunden, dann verdoppelnd bis höchstens eine Stunde). Ein noch gültiger Cache bleibt nutzbar.
- **HTTP 429 oder 503:** berücksichtigen `Retry-After`, begrenzt auf 30–3600 Sekunden. Ohne verwertbaren Header gilt eine Minute.
- **HTTP 404 oder leere Credits:** negative Frist von 24 Stunden.
- **HTTP 401 oder 403:** markieren die Schlüsselquelle 24 Stunden als ungültig; in dieser Zeit werden keine weiteren TMDB-Abrufe mit derselben Quelle versucht. Ein neuer Schlüssel, ein Wechsel der Quelle oder **Einstellungen speichern** setzt die Sperre zurück. Die Admin-Ansicht zeigt dann **ungültig**. Die Sperre gilt gemeinsam für Anzeige und Referenzabruf.
- **Timeout:** Jede Anfrage hat ein Zeitlimit von 10 Sekunden. Es werden ausschließlich die festen HTTPS-Hosts `api.themoviedb.org` und `image.tmdb.org` verwendet; Redirects und Cookies sind deaktiviert.
- **Fehlerisolation:** TMDB-Fehler brechen keinen Szenen-, Import- oder Gesichtsjob ab. Logs nennen nur die Fehlerart und keine URL, keinen Schlüssel und keine Bildpfade.
- **Status:** **Bereit** ist kein Live-Test. Ein Titel kann trotz Status „Bereit“ wegen eines 404, einer leeren Antwort, eines Netzwerkfehlers oder eines abgelehnten Schlüssels ohne Ergänzung bleiben. Gespeicherte Zusatzeinträge können bis zur harten Grenze weiter erscheinen, auch wenn ein späterer Aktualisierungsversuch fehlschlägt.
- **Referenzabruf:** Der Abruf hat ein Gesamtbudget von 30 Sekunden und 10 Sekunden je Bild. Fehler je Person oder Bild werden abgefangen; gespeicherte Bilder bleiben erhalten. Eine 401/403-Antwort setzt die gemeinsame 24-Stunden-Sperre. `saved`/`skipped` melden, wie viele Bilder gespeichert bzw. für wie viele Kandidaten keine neuen Bilder gespeichert wurden.

## TMDB-Gesichtsreferenzen (0.4.0.0)

### Voraussetzungen

Ein TMDB-Abruf für Gesichtsreferenzen findet nur statt, wenn **alle** Bedingungen erfüllt sind:

1. **Schriftliche TMDB-Freigabe.** Der Betreiber besitzt eine ausdrückliche schriftliche Freigabe von TMDB für den biometrischen Abgleich mit TMDB-Personenbildern und bewahrt sie auf. Die Software prüft das nicht.
2. **Einstellung.** In der Verwaltung unter **Lokale Gesichtserkennung** ist **TMDB-Porträts zusätzlich als Referenzen verwenden (Standard: aus)** aktiviert (`FaceTmdbReferences=true`).
3. **Umgebungsfreigabe.** Die Serverumgebungsvariable `SMARTXRAY_TMDB_FACE_REFERENCES` ist auf `1` gesetzt (nur der exakte Wert `1`, Leerraum wird ignoriert, zählt). Das ist die Selbstauskunft des Betreibers.
4. **TMDB-Schlüssel.** Ein formal gültiger Schlüssel ist gemäß [Schlüsselquellen und Status](#schlüsselquellen-und-status) vorhanden und nicht als abgelehnt gesperrt.
5. **Gesichtserkennung und Titel.** Die Gesichtserkennung ist aktiviert, die Bibliothek freigegeben und der Titel aufgelöst.

Fehlt eine Bedingung, ist der Button **TMDB-Referenzen laden** deaktiviert und die Verwaltung nennt den Grund. Ein `FaceTmdbReferences=true` ohne Umgebungsfreigabe bleibt wirkungslos. Umgekehrt bewirkt die Umgebungsvariable allein nichts. Die TMDB-**Anzeige** ist von alledem unabhängig und benötigt weder die Umgebungsvariable noch eine Gesichtsfreigabe.

### Ablauf und Grenzen

- **Nur auf ausdrückliche Admin-Anfrage.** Der Abruf erfolgt ausschließlich durch **TMDB-Referenzen laden** im Dashboard (`POST /SmartXRay/Items/{itemId}/References/Tmdb`, mit Elevation). Der Worker und die Analyse lösen keinen TMDB-Abruf aus. Ohne Freigabe antwortet die Route mit 409 und sendet kein HTTP an TMDB. Mit Freigabe kann die Route zuvor die normale TMDB-Anzeige-Anreicherung (Credits) anstoßen, sofern die Anzeige aktiviert ist; das ist kein Gesichtsreferenz-Abruf. Kandidaten mit TMDB-ID sind lokale Schauspieler mit TMDB-ID und – nur bei vollständig offenem Gate – TMDB-Zusatzpersonen aus dem Anzeige-Cache.
- **Endpunkt und Bilder.** Gelesen wird `https://api.themoviedb.org/3/person/{personId}/images`; die Bilder werden von `https://image.tmdb.org/t/p/h632/<Profilpfad>` geladen. Es gelten die festen Hosts, HTTPS, geprüfte Profilpfade und die bestehenden Größen- und Zeitgrenzen (Liste höchstens 256 KiB, Bild höchstens 8 MiB, 10 s pro Bild, 30 s gesamt). Nur JPEG, PNG und WebP mit passenden Magic Bytes werden gespeichert.
- **Mengen.** Pro Person und Aufruf werden höchstens **6** Bilder geladen und gespeichert. Pro Aufruf werden höchstens **16** Kandidaten mit TMDB-ID, ohne gültige TMDB-Referenz und mit freiem Platz unter 8 Referenzen kontaktiert; zuerst Kandidaten ohne nutzbare Referenz, danach lokale Besetzung vor TMDB-Zusatzpersonen. Ein Aufruf für einen Titel speichert also ggf. nicht für alle Kandidaten; ein erneuter Aufruf setzt fort. Die Antwort meldet `{ saved, skipped }`; `skipped` zählt die förderfähigen Kandidaten, für die in diesem Aufruf kein neues TMDB-Bild gespeichert wurde (über dem Aufruflimit, kein Bild verfügbar, voll oder Speicherfehler). Kandidaten ohne TMDB-ID oder mit bereits vollständiger TMDB-Referenz sind nicht Teil der Zählung.
- **Gültigkeit.** TMDB-Referenzen sind **150 Tage** ab Speicherung gültig. Abgelaufene Referenzen werden nicht mehr verwendet und bei der nächsten Auflösung bzw. Bereinigung aus `face_references` und `references/` entfernt. Eine erneute Anfrage kann sie bei weiterhin gültiger Freigabe neu laden.
- **Ablage und Rechte.** Die Bilder liegen mit Zufallsnamen unter `<DataPath>/smart-xray/references/`; die Metadaten in `face_references` mit `source='tmdb'`, `rights='tmdb-written-permission-attested'` und `expires`. Sie zählen zum Limit von 8 Referenzen pro Identität und können im Dashboard einzeln gelöscht werden.
- **Keine Anzeige-Wirkung.** TMDB-Referenzbilder erscheinen nicht als Anzeige-Porträts. TMDB-Referenzen werden nie in `tmdb_cache` (außer der gemeinsamen `__auth__`-Sperrzeile) oder `tmdb/portraits/` geschrieben. Ein bereits vorhandenes Anzeige-Porträt derselben Person wird nicht als Gesichtsreferenz kopiert.
- **Gemeinsame Auth-Sperre.** Lehnt TMDB den Schlüssel mit 401/403 ab, wird die Schlüsselquelle wie bei der Anzeige für 24 Stunden gesperrt; die Sperre gilt für beide TMDB-Wege. Geteilt wird nur diese `__auth__`-Zeile in `tmdb_cache`; Anzeige-Credits und Anzeige-Porträtstatus werden vom Referenzabruf nicht gelesen oder geschrieben. Andere Fehler werden abgefangen und brechen die Analyse nicht ab.
- **Nach dem Laden.** Werden neue TMDB-Referenzen gespeichert, werden **alle** Gesichtsfenster – auch vorgemerkte und laufende – verworfen und Ansichten invalidiert, damit alte oder laufende Schätzungen nicht auf einer geänderten Referenzbasis stehen bleiben. Fenster müssen erneut geprüft werden.
- **Entzug der Freigabe.** Wird `SMARTXRAY_TMDB_FACE_REFERENCES` entfernt oder die Einstellung ausgeschaltet, ist die Quelle wirkungslos. Die Einstellung auszuschalten verwirft alle Gesichtsfenster. Ein Entzug der Umgebungsvariablen wirkt erst nach einem Neustart; beim Start entfernt der Dienst abgeschlossene Fenster mit Treffern zu TMDB-Zusatzpersonen (`tm-…`), lokal erkannte Treffer bleiben. Zusätzlich kann **Gesichtsergebnisse verwerfen** ausgeführt werden.

### Einstellung und Anzeige in der Verwaltung

- **Schalter:** **TMDB-Porträts zusätzlich als Referenzen verwenden (Standard: aus)**. Hinweis: „Nur nach ausdrücklicher schriftlicher TMDB-Freigabe für den biometrischen Abgleich und gesetzter Server-Umgebungsvariable SMARTXRAY_TMDB_FACE_REFERENCES=1. Ohne beides bleibt die Quelle wirkungslos; es werden keine TMDB-Referenzen geladen. Die TMDB-Anzeige von Besetzung und Porträts bleibt davon unabhängig.“
- **Übersicht:** Kennzahl **Referenzquellen** mit „Jellyfin/Altbestand an · TMDB aus“, „… · TMDB wirkungslos (Freigabe fehlt)“ oder „… · TMDB wirkungslos (Schlüssel fehlt)“.
- **Titelbezogen:** Im Bereich **Gesichtsreferenzen** werden Quellenstatus, Freigabe (Erteilt/Fehlt), Schlüssel (Vorhanden/Fehlt), je Schauspieler Quellen, Rechte, Ablauf und Fehlgründe angezeigt. Fehlgründe: `tmdb_disabled`, `tmdb_permission`, `tmdb_key_missing`, `tmdb_image_missing` (nur wenn keine nutzbare Referenz vorhanden ist).
- **TMDB-only-Akteure:** „Nur TMDB-Zusatzperson: Sie erscheint ausschließlich als geschätzter Treffer und nicht automatisch als anwesend.“
- **Alle TMDB-Referenzen löschen:** Der Knopf im Bereich **Gesichtsreferenzen** ist unabhängig von der Freigabe nutzbar, entfernt ausschließlich TMDB-Referenzen samt Dateien und setzt alle Gesichtsfenster zurück. Er ist für den Widerruf der Freigabe gedacht; Einzel-Löschen ist nur bei als nutzbar gelisteten Referenzen sichtbar.

### Einhaltung – Kurzübersicht

| Anforderung | Umsetzung in Smart X-Ray 0.4.0.0 | Offener Punkt |
|---|---|---|
| Keine ML/KI-Nutzung ohne Freigabe (§1.C) | TMDB-Referenzquelle standardmäßig aus; dreifache Sperre für Referenzabruf **und** TMDB-Zusatzkandidaten; nur Admin-Anfrage; getrennte Ablage; keine Verwendung der Anzeige-Porträts als Referenzbilder | Schriftliche Freigabe wird nur per Selbstauskunft bestätigt, nicht geprüft; Auslegung von §1.C für Inferenz; Umfang der Freigabe (Credits als Kandidaten) |
| Cache höchstens 6 Monate (§1.C) | 150 Tage für TMDB-Referenzen; 180 Tage für Anzeige-Cache; abgelaufene Referenzen werden nicht genutzt und bereinigt | Sicherungen können ältere Kopien enthalten; Bereinigung ist an Auflösung/Bereinigung gekoppelt |
| Löschung nach Beendigung (§1.D) | Einzelnes Löschen; automatische Ablaufbereinigung | Keine automatische Kündigungserkennung; vollständige Löschung (inkl. Anzeige-Cache, Referenzen, Sicherungen) ist Betreiberaufgabe; siehe unten |
| Attribution (§3, FAQ) | Logo + Pflichttext im Dashboard unter „Quellen und Lizenzen“; Pflichttext und deutscher Hinweis im Player | FAQ- und Terms-Wortlaut weichen ab; Betreiber darf Attribution nicht entfernen |
| Keine kommerzielle Nutzung ohne Vereinbarung (§2.A) | – | Betreiberpflicht |
| Rechte an Bildern | Herkunft/Rechte gekennzeichnet | Betreiberpflicht; TMDB-Freigabe klärt keine Urheber-/Persönlichkeitsrechte |

## Datenschutz und Backup

- **Externer Abruf.** Bei aktivierter Anzeige geht der Titel als TMDB-Film- oder Serien-/Staffel-/Folgenkennung an `api.themoviedb.org`; der Schlüssel wird je nach Quelle im Header oder in der Anfrage-URL an TMDB übertragen. Porträts werden von `image.tmdb.org` geladen. Bei aktivierter Referenzquelle geht zusätzlich die TMDB-Personen-ID an `api.themoviedb.org` und es werden Personenfotos von `image.tmdb.org` geladen. Benutzer-ID, Wiedergabezeit, Jellyfin-Sitzung, Mediendateien und Gesichtserkennungsergebnisse werden dabei nicht an TMDB gesendet; die für den Abruf nötigen TMDB-Kennungen und der Schlüssel verlassen den Server. Wie bei jedem externen Abruf sieht TMDB die Server-IP und die angefragten Kennungen.
- **Kein Upload von TMDB-Daten an den Szenenkatalog.** TMDB-Abrufe und der optionale Szenenkatalog sind getrennt. Der Szenenkatalog erhält keine TMDB-Credits oder -Bilder.
- **Schutz des Schlüssels.** Schlüssel nur in der Dienstumgebung oder der Jellyfin-TMDB-Plugin-XML hinterlegen, nicht in Kommandozeilen, Browser-Einstellungen, Tickets oder Logs. Die Plugin-Einstellungen enthalten keinen Schlüssel; die API liefert nur Status und Quellbezeichnung.
- **Cache und Backup.** Der Anzeige-Cache liegt in `<DataPath>/smart-xray/cache.db` (Tabelle `tmdb_cache`) und `<DataPath>/smart-xray/tmdb/portraits/`. TMDB-Gesichtsreferenzen liegen in `face_references` und `<DataPath>/smart-xray/references/`. Alle gehören zum Datenordner `smart-xray` und damit in ein konsistentes Backup bei gestopptem Server. Die TMDB-Anzeigeporträts sind nicht mit dem Gesichtserkennungs-Referenzspeicher unter `references/` oder dem Altbestand unter `portraits/` identisch.
- **Abschalten.** Funktion im Dashboard ausschalten und speichern: keine neuen TMDB-Abrufe, gespeicherte Zusatzeinträge werden nicht mehr angezeigt. Der Cache bleibt für eine spätere Reaktivierung bis zur Frist erhalten.

## Löschung und Rückbau

TMDB-Daten existieren in Smart X-Ray an drei Stellen:

1. **Anzeige-Credits:** Tabelle `tmdb_cache` in `<DataPath>/smart-xray/cache.db`.
2. **Anzeige-Porträts:** `<DataPath>/smart-xray/tmdb/portraits/`.
3. **Gesichtsreferenzen (optional):** Zeilen mit `source='tmdb'` in `face_references` und die zugehörigen Dateien unter `<DataPath>/smart-xray/references/` (erkennbar an den Metadaten; die Dateinamen sind zufällig).

**Einzelne TMDB-Referenzen löschen:** Im Dashboard bei der Person **Löschen** wählen. Der Server entfernt Datensatz und verwaltete Datei; alle Gesichtsfenster werden verworfen. Der Knopf ist nur sichtbar, solange die TMDB-Referenz als nutzbar gelistet ist. Nach einem Entzug der Freigabe erscheinen gespeicherte TMDB-Referenzen nicht mehr in der Liste; dann ist **Alle TMDB-Referenzen löschen** der Weg.

**Alle TMDB-Referenzen löschen (Batch):** Der Dashboard-Knopf **Alle TMDB-Referenzen löschen** im Bereich **Gesichtsreferenzen** ist unabhängig von der TMDB-Freigabe nutzbar (nur eine Titelauswahl ist nötig). Nach der Bestätigung sendet er `POST /SmartXRay/References/Tmdb/Delete` (Administratorrechte), zeigt die Anzahl entfernter Referenzen (`{"deleted": n}`) und lädt Liste und Statistik neu. Die Route entfernt alle Zeilen mit `source='tmdb'` in `face_references` samt ihren verwalteten Dateien und verwirft alle Gesichtsfenster – auch vorgemerkte und laufende. Operator-, Jellyfin- und Altbestandsreferenzen bleiben unberührt. Sie ist der empfohlene Weg für einen Lizenzwiderruf oder eine Bereinigung nach Entzug der Freigabe. Alternativ bei gestopptem Dienst `DELETE FROM face_references WHERE source='tmdb'` und die zugehörigen Dateien unter `references/` entfernen.

**Alle Referenzen verwerfen:** **Gesichtsergebnisse verwerfen** verwirft alle Gesichtsfenster (auch vorgemerkte und laufende) und **keine** Referenzen. Für eine vollständige Löschung aller Referenzen (auch Operator-, Jellyfin- und Altbestandskopien) Jellyfin stoppen, `<DataPath>/smart-xray/references/` entfernen und die Tabelle `face_references` leeren. Solange die Jellyfin-/Altbestandsquelle aktiv ist, werden diese Quellen beim nächsten Bedarf erneut importiert. Das Abschalten der Gesichtserkennung verwirft alle Gesichtsfenster; Referenzen bleiben dabei erhalten.

**Anzeige-Cache entfernen:** Funktion ausschalten, Jellyfin stoppen, `<DataPath>/smart-xray/tmdb/portraits/` entfernen und die Zeilen der Tabelle `tmdb_cache` in `cache.db` löschen. Ein Löschen der gesamten `cache.db` entfernt zugleich Zeitachsen, Stimmenkorrekturen und Gesichtsergebnisse und sollte nur bewusst erfolgen. Der automatische 180-Tage-Lauf entfernt Cache-Inhalte auch ohne manuellen Eingriff.

**Einzelne Funktion abschalten:** TMDB-Anzeige im Dashboard ausschalten und speichern; keine neuen Anzeigeabrufe, gespeicherte Zusatzeinträge werden nicht mehr angezeigt. Den Cache bei Bedarf wie oben entfernen. Für die Referenzquelle `FaceTmdbReferences` ausschalten (verwirft alle Gesichtsfenster) und `SMARTXRAY_TMDB_FACE_REFERENCES=1` aus der Dienstkonfiguration entfernen; Jellyfin neu starten.

**Vollständige Löschung nach TMDB-Kündigung / Widerruf:** Wenn TMDB die Lizenz beendet oder die Freigabe widerruft, verlangt §1.D die unverzügliche Löschung aller TMDB-Inhalte einschließlich Caches. Dann:

1. Gesichtserkennung und TMDB-Anzeige im Dashboard ausschalten; `SMARTXRAY_TMDB_FACE_REFERENCES=1` aus der Dienstkonfiguration entfernen; Jellyfin neu starten.
2. Jellyfin stoppen und sichern, falls nötig.
3. TMDB-Referenzen (`face_references` mit `source='tmdb'` und zugehörige Dateien unter `references/`), den Anzeige-Cache (`tmdb_cache`) und die Anzeige-Porträts (`tmdb/portraits/`) entfernen.
4. Den TMDB-Schlüssel in der Dienstumgebung bzw. der TMDb-Plugin-Konfiguration entfernen und beim Anbieter widerrufen.
5. **Sicherungen bereinigen:** Ältere Backups des Datenordners können TMDB-Inhalte über die Frist hinaus enthalten. Aufbewahrungsfristen und Löschkonzept für Sicherungen anpassen.
6. Prüfen, ob TMDB-Bilder in Jellyfin-Personenbildern oder im Altbestand `smart-xray/portraits/` stammen und dort gelöscht werden müssen. Diese Bestände verwaltet Smart X-Ray nicht; die TMDB-Referenzkopien unter `references/` werden mit entfernt.

Das Plugin erkennt eine Kündigung oder einen Widerruf nicht automatisch. Die 150-/180-Tage-Bereinigung ist keine Reaktion auf eine Kündigung. Die vollständige Löschung ist Betreiberaufgabe; diese Schritte sind eine technische Anleitung, keine Rechtsberatung.

## Tests und nicht geprüfte Grenzen

- **Anzeige-Tests.** Die bestehenden TMDB-Entwicklertests prüfen mit einem Fake-HTTP-Handler die Anzeige: Schlüsselpriorität und Header, Film-/Episodenpfade, Normalisierung und Obergrenzen, Merge-Vorrang, Cache-Fristen, Backoff, 401/403-Sperre, Bildvalidierung und die Abwesenheit von Schlüssel und Anfrage-URL in Logs.
- **Referenz-Tests.** Zehn neue .NET-Tests prüfen die TMDB-Gesichtsreferenzen: kein HTTP ohne Umgebungsfreigabe/Quelle, 409 ohne Freigabe, mit Freigabe höchstens 6 Bilder je Person, 150-Tage-Ablauf, getrennte Ablage (kein Lesen/Schreiben von Anzeige-Credits und Anzeige-Porträtstatus; nur die gemeinsame `__auth__`-Sperrzeile), kein Anzeige-Cache als Referenz, Aufruflimit und `saved`/`skipped` (nur förderfähige Kandidaten), Rechte- und Größenprüfung, Batch-Löschung sowie TMDB-Zusatzpersonen nur bei vollständigem Gate.
- **DOM-Tests.** Sie prüfen die TMDB-Porträts über die Charakterbild-Route, bestehende Bildpfade, den Attributionshinweis, den Pflichttext mit Logo sowie im Dashboard den dauerhaften Bereich **Quellen und Lizenzen**, die Referenzverwaltung und den Bulk-Knopf für TMDB-Referenzen. Sie prüfen nicht die reale Darstellung im Browser.
- Die TMDB-Tests senden **keine echten Anfragen an TMDB** und prüfen keine echten Schlüssel, keine reale Verfügbarkeit oder Qualität der TMDB-Daten, keine Urheber- oder Nutzungsrechte einzelner Inhalte und keine schriftliche TMDB-Freigabe. Ein Live-Lauf mit einem echten Schlüssel und realen Titeln ist nicht Teil der automatisierten Prüfung.
- Ein nativer Ubuntu-/systemd-Lauf des Installers und ein Live-Betrieb mit echtem TMDB-Schlüssel wurden nicht geprüft. Im abschließenden Lauf waren **106/106 .NET-Tests** (mit `X_RAY_FFMPEG` und `SXR_FACE_PROOF_HOME`/`SXR_FACE_PROOF_SCRIPT`), **33/33 DOM-Tests** und der Jellyfin-Integrationstest einschließlich Web-Browser-E2E vollständig grün. Weitere allgemeine Testgrenzen und die genauen Testzahlen stehen in der [README](../README.md#build-und-tests).
- Die Software kann die TMDB-Freigabe nicht prüfen und entbindet den Betreiber nicht von seiner Rechte- und Sorgfaltspflicht. Ob die dargestellte Nutzung mit den TMDB-Bedingungen vereinbar ist, ist eine rechtliche Frage; diese Doku ist keine Rechtsberatung.
