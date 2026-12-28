[English](Dienst.en.md) · **Deutsch** · [Zur Startseite](../README.de.md)

# Optionaler Szenenkatalog für mehrere Server

Der [Referenzdienst](../service/Program.cs) ist eine separate, nur lesende ASP.NET-Core-Anwendung. Er enthält keine fremden Szenendaten. Der Betreiber legt die freigegebenen Zeitachsen im Dateisystem ab. Für einen einzelnen Jellyfin-Server genügen in der Regel der lokale Import und die SQLite-Datenbank. Bei ausgeschalteter externer Quelle entfällt dieser Dienst vollständig.

## HTTP-Vertrag

Ein authentifizierter Aufruf von `GET /v1/timelines/{art}/{anbieter}/{id}` liest eine Zeitachse. Der Aufrufer setzt `Authorization: Bearer <individuelles Token>`. Keine Parameter im Querystring, keine Nutzdaten, keine Upload- oder Suchfunktion. Alle gültigen Tokens dürfen denselben freigegebenen Bestand lesen. Für getrennte Rechtebereiche jeweils einen eigenen Dienst und Katalog betreiben.

| Externer Pfad | Freigegebene Datei | Pflichtfeld `mediaId` |
|---|---|---|
| `/v1/timelines/movie/tmdb/123` | `movie.tmdb.123.json` | `movie:tmdb:123` |
| `/v1/timelines/episode/imdb/tt789` | `episode.imdb.tt789.json` | `episode:imdb:tt789` |
| `/v1/timelines/episode/tvdb/456` | `episode.tvdb.456.json` | `episode:tvdb:456` |

Film und Episode sind mit jedem der drei Anbieter kombinierbar. Für Episoden gilt die ID der einzelnen Episode. Erlaubt sind positive Ziffernfolgen, bei IMDb mit vorangestelltem `tt`, insgesamt maximal 20 Zeichen. Das Plugin verwendet die erste vorhandene Kennung in der Reihenfolge TMDB, IMDb, TVDB.

Die Datei enthält genau eine Referenzfassung im Format `smart-xray/1`. Der [gemeinsame Importer](../src/Model.cs) prüft unter anderem Kennung, `source`, `license`, `edition`, Laufzeit, Personen, Zeitbereiche und mindestens drei chronologische Bildanker. Anfrage und Dateiname müssen zur Kennung passen. Die Größenobergrenze beträgt 4 MiB je Ein- und Ausgabe. Fremde Felder und lokale Bildverweise werden vor der Antwort entfernt. Der Server setzt `requireSync` auf `true`. Erst ein erfolgreicher Abgleich auf dem Jellyfin-Server erlaubt eine Szenenanzeige.

Eine Lizenzangabe ist eine technische Voraussetzung. Der Betreiber prüft die tatsächliche Weitergabeberechtigung einschließlich Bildsignaturen und Synchronrollen vor der Veröffentlichung. Nur zur Weitergabe geprüfte JSON-Dateien in ein eigenes, für das Dienstkonto schreibgeschütztes Verzeichnis legen. Keine Medien, persönlichen Daten, Tokens, symbolischen Links oder privaten Metadaten dort speichern. Geänderte Dateien außerhalb des Katalogs vorbereiten und atomar austauschen.

| Status | Bedeutung |
|---|---|
| 200 | Geprüfte JSON-Zeitachse mit Cache-Control `private, no-store` |
| 400 / 405 | Unzulässiger Abfrageparameter, Request-Body oder unzulässige Methode |
| 401 | Bearer-Token fehlt oder ist ungültig |
| 404 | Kein freigegebener, lesbarer und passender Datensatz |
| 429 | Minutenkontingent verbraucht, `Retry-After` in Sekunden beachten |

## Build und Test

Im Stammverzeichnis der Quellen mit .NET SDK 10.0.405 ausführen. Für den Integrationstest ist zusätzlich Node.js erforderlich. Getestet mit Node.js 24.

```bash
dotnet restore service --locked-mode
dotnet build service -c Release --no-restore
node service/test.mjs
dotnet publish service -c Release --no-restore -o artifacts/catalog
```

Der [HTTP-Test](../service/test.mjs) startet den kompilierten Dienst lokal auf einem freien Port, erzeugt zwei zufällige Tokens und einen künstlichen Datensatz. Er prüft Authentifizierung, Lesezugriff, Schreibverbot, Quoten je Token, Lizenzpflicht und fehlerhafte Medienkennungen. Er startet keinen TLS-Proxy.

## Betrieb unter Ubuntu

Der Dienst benötigt die ASP.NET-Core-Laufzeit 10. In einer geschützten administrativen Shell erzeugt dieses Beispiel zwei Dateien für **einen** Konsumenten. Die Beispieldomain vorher durch den eigenen HTTPS-Namen ersetzen.

```bash
umask 077
secrets=$(mktemp -d)
token=$(openssl rand -hex 32)
digest=$(printf '%s' "$token" | sha256sum | cut -d' ' -f1)
printf 'SMARTXRAY_URL=https://szenen.example.org/\nSMARTXRAY_TOKEN=%s\n' "$token" > "$secrets/jellyfin.env"
printf 'SMARTXRAY_CATALOG=/srv/smartxray\nSMARTXRAY_TOKEN_HASHES=%s\n' "$digest" > "$secrets/catalog.env"
unset token digest
printf 'Geschütztes Verzeichnis %s\n' "$secrets"
```

- **Kataloghost.** Nur `catalog.env` als root-lesbare Datei mit Modus 0600 nach `/etc/smartxray/catalog.env` übernehmen. Das Verzeichnis `/srv/smartxray` muss existieren. Den Inhalt von `artifacts/catalog/` nach `/opt/smartxray-catalog/` kopieren. Der folgende Ausschnitt zeigt eine systemd-Unit für einen Host mit `/usr/bin/dotnet`.
- **Jellyfin-Host.** Nur die passende `jellyfin.env` über einen geschützten Kanal zum jeweiligen Server übertragen und als root-lesbare systemd-Umgebungsdatei des Jellyfin-Dienstes einbinden. Jellyfin neu starten. Externe Quelle und lokalen Bildabgleich ausdrücklich einschalten. Das Token bleibt serverseitig. Nach der Übernahme die temporären Kopien entfernen.
- **Weitere Installationen.** Je Installation ein neues zufälliges Token ausgeben. Die Variable `SMARTXRAY_TOKEN_HASHES` enthält 1 bis 256 unterschiedliche SHA-256-Hexwerte, durch Kommas getrennt. Zur Sperrung einen Digest entfernen und den Katalogdienst neu starten. `SMARTXRAY_RPM` setzt 1 bis 60 Anfragen pro festem Minutenfenster und Token, standardmäßig 30. Neustarts setzen die Zähler zurück. Die [ASP.NET-Limits](https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit?view=aspnetcore-10.0) gelten jeweils pro Prozess.

```ini
[Unit]
Description=Smart X-Ray Szenenkatalog

[Service]
DynamicUser=yes
EnvironmentFile=/etc/smartxray/catalog.env
WorkingDirectory=/opt/smartxray-catalog
ExecStart=/usr/bin/dotnet /opt/smartxray-catalog/CatalogService.dll
Restart=on-failure
NoNewPrivileges=yes
ProtectSystem=strict
ProtectHome=yes
PrivateTmp=yes

[Install]
WantedBy=multi-user.target
```

Das dynamische Dienstkonto benötigt Leserechte für die Anwendung und alle freigegebenen Katalogdateien. [Kestrel](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/kestrel/endpoints?view=aspnetcore-10.0) bindet ausschließlich an `127.0.0.1`, standardmäßig Port 8787, alternativ `SMARTXRAY_PORT`. Auf demselben Host einen HTTPS-Reverse-Proxy mit vertrauenswürdigem Zertifikat vorschalten. Nur den beschriebenen GET-Pfad inklusive Authorization-Header unverändert an `http://127.0.0.1:8787` weiterleiten. Den internen Port für externe Zugriffe geschlossen halten. Das Plugin akzeptiert ausschließlich HTTPS-Basisadressen mit abschließendem Schrägstrich und folgt keinen Weiterleitungen. [Schutz von Bearer-Tokens](https://datatracker.ietf.org/doc/html/rfc6750#section-5)

Der Katalog sieht IP-Adresse des Proxys, Zugriffsmuster, Token und angefragte Werkskennung. Der Proxy sieht zusätzlich die Client-IP. Zugriffsprotokolle und Caching für diesen Pfad deaktivieren und auch ungültige Anfragen am Proxy begrenzen. Die Anwendung selbst schreibt keine Anfragelogs. Für den Offlinebetrieb bleiben lokale Daten im Plugin verfügbar.
