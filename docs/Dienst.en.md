**English** · [Deutsch](Dienst.md) · [Back to README](../README.md)

# Optional scene catalog for multiple servers

The [reference service](../service/Program.cs) is a separate, read-only ASP.NET Core application. It contains no third-party scene data. The operator stores the permitted timelines in the file system. For a single Jellyfin server, local import and the SQLite database are generally sufficient. When the external source is switched off, this service is omitted entirely.

## HTTP contract

An authenticated call to `GET /v1/timelines/{art}/{anbieter}/{id}` reads a timeline. The caller sets `Authorization: Bearer <individual token>`. No query-string parameters, no payload, no upload or search function. All valid tokens may read the same permitted collection. For separate rights scopes, operate a separate service and catalog for each.

| External path | Permitted file | Required field `mediaId` |
|---|---|---|
| `/v1/timelines/movie/tmdb/123` | `movie.tmdb.123.json` | `movie:tmdb:123` |
| `/v1/timelines/episode/imdb/tt789` | `episode.imdb.tt789.json` | `episode:imdb:tt789` |
| `/v1/timelines/episode/tvdb/456` | `episode.tvdb.456.json` | `episode:tvdb:456` |

Movies and episodes can be combined with any of the three providers. For episodes, the ID of the individual episode applies. Allowed are positive digit sequences, for IMDb with a leading `tt`, at most 20 characters in total. The plugin uses the first available identifier in the order TMDB, IMDb, TVDB.

The file contains exactly one reference version in the format `smart-xray/1`. The [shared importer](../src/Model.cs) checks, among other things, the identifier, `source`, `license`, `edition`, runtime, persons, time ranges, and at least three chronological image anchors. Request and file name must match the identifier. The size limit is 4 MiB per input and output. Foreign fields and local image references are removed before the response. The server sets `requireSync` to `true`. Only a successful matching run on the Jellyfin server permits scene display.

A license entry is a technical requirement. The operator verifies the actual redistribution rights, including image signatures and dub roles, before publication. Place only JSON files approved for redistribution in a dedicated directory that is read-only for the service account. Do not store any media, personal data, tokens, symbolic links, or private metadata there. Prepare changed files outside the catalog and swap them atomically.

| Status | Meaning |
|---|---|
| 200 | Validated JSON timeline with Cache-Control `private, no-store` |
| 400 / 405 | Disallowed query parameter, request body, or disallowed method |
| 401 | Bearer token missing or invalid |
| 404 | No permitted, readable, and matching record |
| 429 | Per-minute quota exhausted; observe `Retry-After` in seconds |

## Build and test

Run the following commands in the source root with .NET SDK 10.0.405. The integration test additionally requires Node.js. Tested with Node.js 24.

```bash
dotnet restore service --locked-mode
dotnet build service -c Release --no-restore
node service/test.mjs
dotnet publish service -c Release --no-restore -o artifacts/catalog
```

The [HTTP test](../service/test.mjs) starts the compiled service locally on a free port, generates two random tokens and an artificial data set. It checks authentication, read access, write prohibition, quotas per token, license requirement, and faulty media identifiers. It does not start a TLS proxy.

## Operation on Ubuntu

The service requires the ASP.NET Core runtime 10. In a protected administrative shell, this example creates two files for **one** consumer. Replace the example domain with your own HTTPS name beforehand.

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

- **Catalog host.** Transfer only `catalog.env` as a root-readable file with mode 0600 to `/etc/smartxray/catalog.env`. The directory `/srv/smartxray` must exist. Copy the contents of `artifacts/catalog/` to `/opt/smartxray-catalog/`. The following excerpt shows a systemd unit for a host with `/usr/bin/dotnet`.
- **Jellyfin host.** Transfer only the matching `jellyfin.env` to the respective server over a protected channel and include it as a root-readable systemd environment file of the Jellyfin service. Restart Jellyfin. Explicitly enable the external source and local image matching. The token remains server-side. After the transfer, remove the temporary copies.
- **Further installations.** Generate a new random token for each installation. The `SMARTXRAY_TOKEN_HASHES` variable contains 1 to 256 distinct SHA-256 hex values separated by commas. To revoke a token, remove its digest and restart the catalog service. `SMARTXRAY_RPM` sets 1 to 60 requests per fixed one-minute window and token, default 30. Restarts reset the counters. The [ASP.NET limits](https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit?view=aspnetcore-10.0) apply per process.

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

The dynamic service account needs read permissions for the application and all permitted catalog files. [Kestrel](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/kestrel/endpoints?view=aspnetcore-10.0) binds exclusively to `127.0.0.1`, by default port 8787, alternatively `SMARTXRAY_PORT`. On the same host, place an HTTPS reverse proxy with a trusted certificate in front. Forward only the described GET path, including the Authorization header, unchanged to `http://127.0.0.1:8787`. Keep the internal port closed to external access. The plugin accepts exclusively HTTPS base addresses with a trailing slash and does not follow redirects. [Protection of bearer tokens](https://datatracker.ietf.org/doc/html/rfc6750#section-5)

The catalog sees the proxy's IP address, access patterns, token, and requested work identifier. The proxy additionally sees the client IP. Disable access logs and caching for this path and also limit invalid requests at the proxy. The application itself writes no request logs. For offline operation, local data remains available in the plugin.
