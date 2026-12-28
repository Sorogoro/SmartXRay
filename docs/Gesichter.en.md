**English** · [Deutsch](Gesichter.md) · [Back to README](../README.md)

> The Smart X-Ray interface is currently in German. UI labels are quoted in German with English glosses in parentheses.

# Setting up and operating local face recognition

For **movies and series episodes without existing scene data**, Smart X-Ray can locally recognize the cast already listed in Jellyfin. The feature is optional and off by default. It runs on the server; at runtime, the worker downloads nothing from the network and stores no face crops or feature vectors in the database. Reference images, by contrast, are stored permanently (see [Reference sources and rights](#reference-sources-and-rights)).

Recognition is deliberately limited: only people who are in the Jellyfin cast and for whom a usable reference exists are matched. Unknown people are not identified, and new roles or dub voices are not inferred. The value returned is a cosine similarity, not a probability.

**Reference sources and TMDB.** As reference images, the defaults are local Jellyfin person images and the existing legacy cache under `<DataPath>/smart-xray/portraits/`; their provenance is **unverified**, and the source can be switched off in the administration. Administrators can additionally upload their own reference images with an explicit rights confirmation. TMDB portraits can be used as an additional reference source only if the operator confirms an explicit written TMDB permission for biometric matching, enables the `FaceTmdbReferences` setting, and sets the server environment variable `SMARTXRAY_TMDB_FACE_REFERENCES=1`. The TMDB reference source is off by default. The [TMDB display](TMDB.en.md) remains independent of this. Details are under [Reference sources and rights](#reference-sources-and-rights).

## How it works at a glance

1. **Only on demand.** A single 60-second window is triggered by **Minute prüfen** (Check minute) in the administration or by playback events of a non-paused, non-automated session. Fetching the X-Ray panel does not trigger face recognition. There is no library scan and no subsequent bulk analysis. Titles with existing scene data are not analyzed.
2. **Trickplay first.** The service uses existing Jellyfin Trickplay images of the matching version. It does not request new Trickplay generation. If usable previews are available, no video is decoded.
3. **FFmpeg only on demand.** The **Bei fehlenden Trickplay-Bildern FFmpeg verwenden** (Use FFmpeg when Trickplay images are missing) option is off by default. Only if it is enabled and fewer than two usable observations from Trickplay are available are up to four stills extracted from the local file. This increases server load.
4. **Local matching with multiple references.** The Python worker detects faces with YuNet and compares them with up to **64 reference images** of up to **64 actors**. For each actor, the maximum of that actor's reference scores counts; the top-1 margin of **0.10** is computed between actors, not between images of the same actor. A match is accepted only if it reaches the minimum similarity, differs sufficiently from the second-best actor, and is confirmed by a nearby neighboring observation.
5. **Result.** Only detected appearance intervals are stored, with cast key, cosine score, and image source. The display remains „Allgemeine Besetzung“ (General cast) when there is insufficient evidence. References alone do not prove presence.

## Prerequisites

- Jellyfin Server 12.4.0 with Smart X-Ray 0.4.0.0 or newer.
- **CPython 3.10 to 3.14** with `venv` and `pip`. The bundled, hashed packages cover glibc Linux (x86_64/AArch64, e.g. Ubuntu) and Windows x86_64; musl systems, PyPy, and free-threaded builds are not guaranteed.
- Write access to the setup target while the script runs. Later, the Jellyfin service needs only **read access** to `venv/` and `models/`.
- **Network.** The setup script needs network access for the two model files and the Python packages. The worker code contains no network calls; network isolation at the operating-system level is not implemented. Reference images are obtained by the server process: Jellyfin may fetch a person image via `ConvertImageToLocal`, and TMDB references are retrieved only with complete permission.
- By default, roughly 512 MiB of memory is reserved for the worker. The models together occupy about 37 MiB; the Python environment, packages, and an unpacked Trickplay sheet require additional space. Expect several hundred MiB of memory use. The worker is started only for the duration of a window and is terminated after 90 seconds of idle time.
- The optional FFmpeg fallback uses the FFmpeg file configured in Jellyfin. Pure Trickplay use requires no FFmpeg.

The models are **not** part of the installation archive. The setup script downloads only the following files, pinned by SHA-256, from the official OpenCV Zoo:

| File | Size | SHA-256 | License |
|---|---:|---|---|
| `models/face_detection_yunet_2023mar.onnx` | 232,589 bytes | `8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4` | MIT |
| `models/face_recognition_sface_2021dec.onnx` | 38,696,353 bytes | `0ba9fbfa01b5270c96627c4ef784da859931e02f04419c829e83484087c34e79` | Apache-2.0 |

The models come from the [OpenCV Zoo](https://github.com/opencv/opencv_zoo). The license texts are located there in the respective model directory. OpenCV Zoo itself is under Apache-2.0; the Python packages are subject to the licenses of OpenCV (Apache-2.0), NumPy (BSD-3-Clause), and CPython (PSF). The script downloads the models directly from `media.githubusercontent.com`. For these files, the normal `raw.githubusercontent.com` addresses serve only Git LFS pointers and are therefore not used.

## Reference sources and rights

Reference images are the templates for local face matching. Without a usable reference, a person does not appear as a face match.

### Sources at a glance

| Source | Default | Requirement | Rights label | Expiration | Storage |
|---|---|---|---|---|---|
| **Jellyfin person image** (`jellyfin`) | **on** (`FaceJellyfinReferences=true`) | The Jellyfin person in the cast has an image; localized on demand with `ConvertImageToLocal` | `library-origin-unverified` (provenance unverified) | no expiration | Stored on first demand as a managed copy under `<DataPath>/smart-xray/references/`; the original in Jellyfin remains untouched |
| **Legacy cache** (`jellyfin-cache`) | **on** (as above) | `<DataPath>/smart-xray/portraits/<personGuidN>.jpg` present | `library-origin-unverified` (provenance unverified) | no expiration | Stored on first demand as a managed copy under `references/`; the original remains untouched |
| **Admin upload** (`operator`) | possible, not a default | Rights confirmation `rightsConfirmed=true` on every upload | `operator-confirmed` (confirmed by the operator) | no expiration | `<DataPath>/smart-xray/references/` (random name) and table `face_references` |
| **TMDB** (`tmdb`) | **off** (`FaceTmdbReferences=false`) | Setting **and** `SMARTXRAY_TMDB_FACE_REFERENCES=1` **and** TMDB key; additionally the operator's written TMDB permission | `tmdb-written-permission-attested` (written TMDB permission attested) | 150 days, after which no longer used and cleaned up | the same reference store as operator uploads, **separate** from the TMDB display cache |

**Important – not legal advice:** The provenance and rights labels are technical markers. They are **not proof** that the images are actually free of third-party rights or permissible for biometric matching. Rights verification and legal assessment (in particular copyright, personality rights, and data protection law) are the operator's responsibility.

- **Jellyfin portraits and the legacy cache are not rights-cleared.** Jellyfin person images are often obtained through metadata plugins and can – like the legacy cache under `smart-xray/portraits/` – come from third-party sources, for example TMDB. The operator verifies the rights before use. Anyone who cannot clarify the provenance switches the source off and uses only their own, rights-checked uploads. The default „an“ (on) preserves the previous behavior and is not a recommendation.
- **Read the legacy cache only.** The cache `<DataPath>/smart-xray/portraits/` is not refilled and is not deleted through the reference management. It can be maintained or removed manually (see [Disabling, updating, and rolling back](#disabling-updating-and-rolling-back)).
- **One-time import, no update.** Jellyfin and legacy cache images are imported as a copy on first demand and then used from the reference store. **Later changes to the Jellyfin image or to the legacy cache are not detected automatically.** The copies are ordinary references, count toward the limit of 8, and cannot be deleted through the dashboard. To update, remove the relevant row in `face_references` and the associated file under `references/` while the service is stopped; on the next demand, the current image is imported again. In 0.4.0.0, no such update path is provided as a convenience feature in the dashboard.
- **Admin uploads only with confirmation.** Without `rightsConfirmed=true`, the server accepts no upload. The confirmation is the administrator's self-attestation. It does not replace a rights check; the operator is liable for the uploaded images. JPEG, PNG, and WebP up to 8 MiB are allowed; per identity, at most 8 references are stored **in total**.
- **TMDB only with explicit permission.** TMDB's standard terms prohibit the use of TMDB content in connection with machine learning or AI (API Terms §1.C; see [TMDB guide](TMDB.en.md#legal-limits-and-attribution)). Biometric matching with TMDB portraits therefore requires the operator's explicit written TMDB permission. The plugin cannot technically verify this permission. The server environment variable `SMARTXRAY_TMDB_FACE_REFERENCES=1` is a **self-attestation**, not proof. The operator obtains the permission, keeps it on file, and attests to it by setting the variable. Without permission, setting, or key, the source remains ineffective; no TMDB references are loaded.
- **Separate paths.** The TMDB display (credits and display portraits under `<DataPath>/smart-xray/tmdb/portraits/`) is **never** read as a face reference. TMDB face references are retrieved only at an explicit admin request, at most 6 images per person, valid for 150 days, and **never** used as a display portrait. The worker code makes no network calls; network isolation at the operating-system level is not implemented.
- **Written permission and biometric processing.** Facial features for unique identification can be special categories of personal data (Art. 9 GDPR). The fact that processing is local and embeddings are not stored reduces the risk but does not eliminate that classification. The operator is responsible for the legal basis, transparency, and the rights of the people depicted; before productive or public operation, a legal review is required. This documentation is not legal advice.
- **Rights in images.** Even TMDB permission does not automatically clarify the rights of photographers, agencies, or depicted people to individual portraits. TMDB states that it does not claim ownership of images; that does not replace your own verification.

### Identities and candidates

- Identities are `tmdb:<personId>` (preferred when the Jellyfin person has a valid TMDB ID), otherwise `jf:<32hex>` (Jellyfin person), otherwise `name:<32hex>` (stable name hash). Additional TMDB people have `tmdb:<personId>`.
- The local cast is grouped by actor. Actors with multiple credits for the same person are no longer discarded; the first credit (episode credit before series credit) provides the canonical key, and all credits are retained for display.
- Additional TMDB people come from the existing display cache if they are not present locally. They become face candidates **only with complete TMDB reference permission** (setting, `SMARTXRAY_TMDB_FACE_REFERENCES=1`, key) and only if the display credits are already in the cache. Without permission, they remain display-only. When the TMDB display is switched off, only local Jellyfin actors remain candidates; local people with a TMDB ID can still receive references. Without permission, operator uploads to `tmdb:` identities are at most stored but not effective as candidates.
- Additional TMDB people appear only with a face match in the scene, not automatically as present. Matches for them are marked as estimated matches with a TMDB note.

## Portraits, candidates, and limits

- **Multiple references per person.** Per identity, up to **8 references** can be stored – across sources; Jellyfin and legacy cache copies count toward the limit. Per analysis, at most **64 reference images** from at most **64 actors** are embedded. Distribution across actors is fair (round-robin, up to 8 rounds) so that one actor with many images does not displace the others. Further stored references remain available for later analyses.
- **Jellyfin localization.** Jellyfin often stores person images only as a remote link. If the image is not local, it is fetched into the local Jellyfin image store on demand via `ILibraryManager.ConvertImageToLocal` and then imported as a managed copy. If this fails, the person remains without this reference; the other sources remain usable.
- **File validation.** Regular, non-linked files up to 8 MiB are accepted; JPEG, PNG, and WebP are detected by file content, not by extension. Stored references are saved atomically under `<DataPath>/smart-xray/references/` with random file names; responses and logs contain no paths, image bytes, or keys.
- **One face per portrait.** The worker accepts a reference image only if exactly **one** face with sufficient detector confidence is detected. Group photos and ambiguous images are discarded. This also applies to operator uploads; an unsuitable image can be uploaded but is skipped during matching. A missing match is then not a face recognition error. **This suitability check is not shown in the dashboard as „unbrauchbar“ (unusable)**; the reference appears there as stored.
- **Minimum size.** Very small or blurry faces, masks, strong profile views, and different image crops can lower the match rate. The cosine score is not a calibrated probability.
- **Limits.** With very large ensembles, people listed later may be missing. No new actor profiles are created and no third-party portraits are sought. References alone do not prove presence.

## Administration: reviewing, uploading, and deleting face references

The administration shows the reference situation of a title without exposing image paths or image bytes.

### Settings in the „Lokale Gesichtserkennung“ (Local face recognition) section

Visible and active only when face recognition is enabled:

- **Jellyfin-Porträts und Altbestand als Referenzen verwenden** (Use Jellyfin portraits and the legacy cache as references) (`faceJellyfinReferences`, default **on**). Note in the interface: „Herkunft nicht verifiziert: Jellyfin-Personenbilder und vorhandene Porträts aus dem Smart-X-Ray-Altbestand können aus fremden Quellen stammen. Der Betreiber prüft die Rechte vor der Nutzung. Die Quelle ist hier abschaltbar.“ (“Provenance unverified: Jellyfin person images and existing portraits from the Smart X-Ray legacy cache may come from third-party sources. The operator verifies the rights before use. The source can be switched off here.”)
- **TMDB-Porträts zusätzlich als Referenzen verwenden (Standard: aus)** (Use TMDB portraits additionally as references (default: off)) (`faceTmdbReferences`, default **off**). Note: „Nur nach ausdrücklicher schriftlicher TMDB-Freigabe für den biometrischen Abgleich und gesetzter Server-Umgebungsvariable SMARTXRAY_TMDB_FACE_REFERENCES=1. Ohne beides bleibt die Quelle wirkungslos; es werden keine TMDB-Referenzen geladen. Die TMDB-Anzeige von Besetzung und Porträts bleibt davon unabhängig.“ (“Only after explicit written TMDB permission for biometric matching and with the server environment variable SMARTXRAY_TMDB_FACE_REFERENCES=1 set. Without both, the source remains ineffective; no TMDB references are loaded. The TMDB display of cast and portraits remains independent of this.”)

If the TMDB switch is set but the permission is missing, the administration warns: „TMDB-Referenzen sind eingeschaltet, aber die Freigabe fehlt: Die schriftliche TMDB-Freigabe für den biometrischen Abgleich ist nicht bestätigt oder die Server-Umgebungsvariable SMARTXRAY_TMDB_FACE_REFERENCES=1 ist nicht gesetzt. Es werden keine TMDB-Referenzen geladen.“ (“TMDB references are enabled, but permission is missing: the written TMDB permission for biometric matching is not attested or the server environment variable SMARTXRAY_TMDB_FACE_REFERENCES=1 is not set. No TMDB references are loaded.”) Corresponding notes appear when the key is missing or face recognition is switched off.

The overview shows the state under **Referenzquellen** (Reference sources), for example „Jellyfin/Altbestand an · TMDB aus“ (“Jellyfin/legacy cache on · TMDB off”), „… · TMDB wirkungslos (Freigabe fehlt)“ (“… · TMDB ineffective (permission missing)”), „… · TMDB wirkungslos (Schlüssel fehlt)“ (“… · TMDB ineffective (key missing)”), or „Aus“ (“Off”) when face recognition is switched off.

### Title-specific „Gesichtsreferenzen“ (Face references) section

After selecting a title in the tool area:

- **Quellenstatus** (Source status): Jellyfin/Altbestand (An/Aus), TMDB-Referenzen (An/Aus), TMDB-Freigabe (Erteilt/Fehlt), TMDB-Schlüssel (Vorhanden/Fehlt) — the pairs mean On/Off, On/Off, Granted/Missing, Present/Missing. The permission display reflects the environment self-attestation and the key status, not proof of the written permission.
- **Per actor:** name, role, identity, sources, „Referenzen: n von max. 8“ (“References: n of max. 8”). Per reference: provenance, rights („vom Betreiber bestätigt“ (“confirmed by the operator”), „schriftliche TMDB-Freigabe bestätigt“ (“written TMDB permission attested”), „Herkunft nicht verifiziert“ (“provenance unverified”)), size, „Kein Ablauf“ (“No expiration”) or „Gültig bis TT.MM.JJJJ“ (“Valid until DD.MM.YYYY”), optional note.
- **Missing references** are listed with a reason: `no_references` („Keine Referenz gespeichert oder auffindbar.“ (“No reference stored or found.”)), `jellyfin_disabled`, `jellyfin_image_missing`, `tmdb_disabled`, `tmdb_permission` („Keine schriftliche TMDB-Freigabe bestätigt (SMARTXRAY_TMDB_FACE_REFERENCES=1 fehlt).“ (“No written TMDB permission attested (SMARTXRAY_TMDB_FACE_REFERENCES=1 missing).”)), `tmdb_key_missing`, `tmdb_image_missing`. Missing reasons appear only when no usable reference is present.
- **TMDB-only actors:** note „Nur TMDB-Zusatzperson: Sie erscheint ausschließlich als geschätzter Treffer und nicht automatisch als anwesend.“ (“TMDB-only additional person: appears exclusively as an estimated match and not automatically as present.”)

### How to use it

1. **Upload a reference.** For the actor, choose a file (JPEG, PNG, or WebP, max. 8 MiB), optionally record a note, and set the mandatory confirmation: „Ich habe die Rechte für dieses Bild geprüft und bestätige, dass ich es für den biometrischen Abgleich verwenden darf.“ (“I have verified the rights for this image and confirm that I may use it for biometric matching.”) Without confirmation, the administration reports „Ohne bestätigte Rechte kein Upload. Bitte die Rechteprüfung bestätigen.“ (“No upload without confirmed rights. Please confirm the rights check.”); the server additionally requires `rightsConfirmed=true`. The button is labeled **Referenz hochladen** (Upload reference). Errors: 400 (invalid or missing rights), 413 (too large), 409 (limit reached), 404 (unknown Jellyfin identity).
2. **Delete a reference.** The **Löschen** (Delete) button appears only for stored operator and TMDB references; Jellyfin and legacy cache references are read-only. Confirmation: „Referenz für „<Name>“ endgültig löschen? Die gespeicherte Datei wird vom Server entfernt.“ (“Permanently delete the reference for “<Name>”? The stored file will be removed from the server.”) Afterwards, all face windows are discarded.
3. **Load TMDB references.** The **TMDB-Referenzen laden** (Load TMDB references) button is active only when TMDB references are switched on, the permission is attested, and a key is present. Otherwise it is disabled and explains the reason. Only missing TMDB references are loaded, for candidates with a TMDB ID, at most 6 per person and at most 16 candidates per call; the response reports `saved` and `skipped`. Without complete permission, no retrieval takes place.
4. **Discard face results.** The **Gesichtsergebnisse verwerfen** (Discard face results) button asks for confirmation („Alle Gesichtsergebnisse verwerfen? Alle Gesichtsfenster – auch vorgemerkte und laufende Prüfungen – werden verworfen; erkannte Auftritte erscheinen danach nicht mehr. Referenzen und Einstellungen bleiben erhalten.“ (“Discard all face results? All face windows – including queued and running checks – are discarded; detected appearances will no longer appear afterwards. References and settings are retained.”)) and discards all face windows. It deletes **no** references.
5. **Delete all TMDB references.** The **Alle TMDB-Referenzen löschen** (Delete all TMDB references) button is available in the reference area as soon as a title is selected – explicitly also without TMDB permission and without a key, for example after permission is revoked. The static note reads: „‚Alle TMDB-Referenzen löschen‘ entfernt ausschließlich von TMDB geladene Referenzen (z. B. nach Widerruf der Freigabe). Admin-Uploads und Jellyfin-Porträts bleiben erhalten; der Server setzt alle Gesichtsergebnisse zurück (auch vorgemerkte und laufende Prüfungen). Die Aktion ist auch ohne TMDB-Freigabe möglich.“ (“‘Alle TMDB-Referenzen löschen’ removes exclusively references loaded from TMDB (e.g. after permission is revoked). Admin uploads and Jellyfin portraits are retained; the server resets all face results (including queued and running checks). The action is also possible without TMDB permission.”) After confirmation („Alle von TMDB geladenen Referenzen endgültig löschen? Es werden nur TMDB-Referenzen entfernt; Admin-Uploads und Jellyfin-Porträts bleiben erhalten. Alle Gesichtsergebnisse – auch vorgemerkte und laufende Prüfungen – werden zurückgesetzt.“ (“Permanently delete all references loaded from TMDB? Only TMDB references are removed; admin uploads and Jellyfin portraits are retained. All face results – including queued and running checks – are reset.”)), the administration sends `POST /SmartXRay/References/Tmdb/Delete`, reports „N TMDB-Referenzen gelöscht.“ (“N TMDB references deleted.”), and reloads the reference list and statistics. Only TMDB references are removed; operator, Jellyfin, and legacy cache references are retained. The button is intended for license revocation and cleanup after permission is withdrawn.
6. **Liste neu laden** (Reload list) refreshes the display. When the TMDB display is active, this can update the display credits so that additional TMDB people appear as candidates; TMDB reference images are not loaded in the process.

After a successful upload, deletion, TMDB retrieval with at least one stored image, or changed source permission, **all** face windows – including queued and running ones – are automatically discarded and views are invalidated, so that revoked references do not leave old positive estimates in place. References and settings are retained. The initial automatic import of Jellyfin/legacy cache images discards only completed windows; queued and running windows remain and use the new reference.

**After TMDB permission is withdrawn**, stored TMDB references are no longer usable and no longer appear in the list; a **Löschen** button is then no longer visible for them. For complete removal, there is the **Alle TMDB-Referenzen löschen** button (independent of permission) or the admin route `POST /SmartXRay/References/Tmdb/Delete` (response `{deleted:n}`), which removes all TMDB references along with their files and discards all face windows; operator, Jellyfin, and legacy cache references remain untouched. Alternatively, remove the TMDB rows and files via SQLite/file system while the service is stopped.

## Setup on Ubuntu

Run the commands from the installation archive and install the server beforehand. The setup target is created with `sudo` and is located separately from the plugin and data folders, by default `/opt/smart-xray/face`. The worker setup is unchanged from 0.3.0.0; the setup script and the models remain valid.

1. **Install Python and the venv module**, if not already present:

   ```bash
   sudo apt-get update
   sudo apt-get install -y python3 python3-venv
   python3 --version
   ```

2. **Change into the extracted plugin folder** and run the setup. The script creates the virtual environment, installs the hashed packages, downloads the models, checks size and SHA-256, and runs a short test of the real worker. It aborts on any error. A second run is possible and skips models that are already valid.

   ```bash
   cd "/var/lib/jellyfin/plugins/Smart X-Ray_0.4.0.0"
   sudo bash face-worker/setup.sh /opt/smart-xray/face
   ```

   The script uses `python3` from `PATH`. For a specific installation, `PYTHON` can be set, for example `sudo env PYTHON=/usr/bin/python3.12 bash face-worker/setup.sh /opt/smart-xray/face`. The target directory must be absolute and must not be a symbolic link. An existing `venv/` is reused only if it contains a supported Python version and `pip`; otherwise the script asks you to remove `venv/`. Running with `sudo` is the easiest way to make `/opt/smart-xray/face` readable for the service. Alternatively, a user with the appropriate permissions can install into their own directory; `SMARTXRAY_FACE_HOME` must then point to it.

3. **Check that the service user is allowed to read.** The script sets `umask 022`; for a target directory created earlier with different permissions, check the permissions:

   ```bash
   sudo -u jellyfin test -x /opt/smart-xray/face/venv/bin/python
   sudo -u jellyfin test -r /opt/smart-xray/face/models/face_detection_yunet_2023mar.onnx
   sudo -u jellyfin test -r /opt/smart-xray/face/models/face_recognition_sface_2021dec.onnx
   ```

   Each of these checks must end without an error message. The script sets `umask 022` and therefore creates files and directories readable or executable by default. If the target directory was created earlier with restrictive permissions, correcting the directory permissions is usually sufficient, for example:

   ```bash
   sudo chmod 755 /opt/smart-xray /opt/smart-xray/face
   ```

   Then check the permissions of the files created by the script again. A `chown -R` on system libraries or symbolic links is neither necessary nor recommended.

4. **Set `SMARTXRAY_FACE_HOME` for the Jellyfin service.** The variable from the administrator's shell does not reach the service. For the native systemd installation:

   ```bash
   sudo systemctl edit jellyfin
   ```

   Insert the following in the editor:

   ```ini
   [Service]
   Environment="SMARTXRAY_FACE_HOME=/opt/smart-xray/face"
   ```

   Save, then:

   ```bash
   sudo systemctl daemon-reload
   sudo systemctl restart jellyfin
   systemctl cat jellyfin
   ```

   The service configuration must contain `SMARTXRAY_FACE_HOME=/opt/smart-xray/face`; do not print the full service environment with key values. Check the effect in the dashboard (**Gesichtserkennung** / Face recognition: **Eingerichtet** / Configured). If the default target `/opt/smart-xray/face` is used, the variable is strictly speaking not necessary because the code has the same default value. Setting it explicitly, however, prevents confusion with different targets. An empty variable is not allowed. For an older installation with `/etc/default/jellyfin`, the variable can alternatively be set there; the actual startup configuration of the service is authoritative.

5. **Enable in the administration.** In the dashboard, open **Plugins → Smart X-Ray**. Under **Bibliotheken und Datenquellen** (Libraries and data sources), allow the desired library, check **Lokale Gesichtserkennung aktivieren** (Enable local face recognition), and click **Einstellungen speichern** (Save settings). For the first attempt, leave **Bei fehlenden Trickplay-Bildern FFmpeg verwenden** (Use FFmpeg when Trickplay images are missing) switched off. The reference source **Jellyfin-Porträts und Altbestand als Referenzen verwenden** (Use Jellyfin portraits and the legacy cache as references) is on by default; the TMDB reference source remains off as long as no written permission is present. After **Statistik aktualisieren** (Refresh statistics), **Gesichtserkennung** (Face recognition) must show the value **Eingerichtet** (Configured). If it does not, first check the items under [Troubleshooting](#troubleshooting).

6. **Run the setup script again** if Python, packages, or models are to be updated. It checks the models again and installs the packages pinned in `requirements.txt`. Then restart Jellyfin.

### Manual model download

If the server has no internet access, the two files can be downloaded on another machine from the following addresses, verified by SHA-256, and copied to the server into the target directory under `models/`:

- `https://media.githubusercontent.com/media/opencv/opencv_zoo/48b10fa505aeb51fbd127fc60a5c660040e823b7/models/face_detection_yunet/face_detection_yunet_2023mar.onnx`
- `https://media.githubusercontent.com/media/opencv/opencv_zoo/48b10fa505aeb51fbd127fc60a5c660040e823b7/models/face_recognition_sface/face_recognition_sface_2021dec.onnx`

Then verify on the server:

```bash
cd /opt/smart-xray/face/models
sha256sum -c <<'EOF'
8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4  face_detection_yunet_2023mar.onnx
0ba9fbfa01b5270c96627c4ef784da859931e02f04419c829e83484087c34e79  face_recognition_sface_2021dec.onnx
EOF
```

In this case, the Python packages must likewise be installed from the source package on a machine with a suitable Python environment; alternatively, a local package proxy for `pip` is used. The checksums in `face-worker/requirements.txt` are binding for this. Without the matching environment and models, the administration reports **Einrichtung fehlt** (Setup missing).

## Setup on Windows

Windows is supported by the plugin and the Python worker. The tested configuration is Windows x64 with CPython 3.12 and the 64-bit Windows build of the pinned packages. For Windows there is `face-worker/setup.ps1` (PowerShell 5.1 or newer). It requires no Git Bash installation.

1. **Install Python 3.10–3.14 (64-bit)** with `venv` and `pip`. The `py` launcher or `python` in `PATH` is detected automatically; Store alias stubs are skipped in the process. Alternatively, specify the full path of the real interpreter with `-Python`. The test server for this release used CPython 3.12.14.
2. **Open PowerShell in the extracted folder** and run the setup into a directory outside the plugin folder. The default target is `C:\ProgramData\SmartXRay\face`. Administrator rights are required for the target and for later service system variables; the script itself does not elevate privileges.

   ```powershell
   Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass
   .\face-worker\setup.ps1 -Target 'C:\ProgramData\SmartXRay\face'
   ```

   Optionally use a specific interpreter:

   ```powershell
   .\face-worker\setup.ps1 -Target 'D:\SmartXRayFace' -Python 'C:\Python312\python.exe'
   ```

   The script creates the venv, installs the hashed packages, downloads and verifies the models, and starts the real worker with an empty request. The smoke test uses `-I -B -u` and writes no image data to disk. A second run is idempotent. If an existing venv is incomplete or contains an unsupported Python version, the script refuses further reuse and names the directory; after checking it yourself, remove that directory and set it up again.
3. **Set `SMARTXRAY_FACE_HOME` system-wide.** In a PowerShell with administrator rights:

   ```powershell
   [Environment]::SetEnvironmentVariable('SMARTXRAY_FACE_HOME', 'C:\ProgramData\SmartXRay\face', 'Machine')
   ```

   The target must be absolute. The Jellyfin service picks up the variable only after a restart. Determine the service name with `Get-Service *jellyfin*` and then restart it in the service manager or via `Restart-Service`.
4. **Enable it in the dashboard** as described in the Ubuntu section. For an uninstallation/reinstallation, remove the Python environment and the models outside the plugin folder separately.

PowerShell 5.1 reads scripts without a BOM as ANSI. `setup.ps1` is therefore deliberately written ASCII-only and uses ASCII transliterations of umlauts in its messages. Setup under Git Bash with `bash face-worker/setup.sh` also works, but is not the recommended Windows path; the script recognizes a Windows venv with `Scripts/python.exe`. When using Git Bash, `SMARTXRAY_FACE_HOME` must still be a Windows path (`C:\...`), not a `/c/...` path.

## Operation and what appears in the player

1. In the dashboard, under **Titel prüfen, Szenen importieren und Stimmen bearbeiten** (Check titles, import scenes, and edit voices), search for a movie or an episode and select the desired version. Searching and selecting does not start an analysis.
2. In the **Lokale Gesichtserkennung** (Local face recognition) area, enter a position in seconds and choose **Minute prüfen** (Check minute). The half-open 60-second window `floor(Position / 60000) * 60000` to `min(Fensterbeginn + 60000, Laufzeit)` is checked. HTTP **202** means queued, **204** means a valid result already exists for this window. **404** means the version cannot be resolved, **409** means face recognition is not available for the resolved version (for details, see [Troubleshooting](#troubleshooting)).
3. After a short while, click **Statistik aktualisieren** (Refresh statistics). **Geprüfte Zeitfenster** (Checked time windows) counts completed 60-second windows, **Erkannte Auftritte** (Detected appearances) the intervals stored in them. A window without a match is counted, but does not increase the appearance count. If references were changed, deleted, or uploaded, or TMDB references were retrieved, all face windows are discarded; the affected windows must be checked again. **Gesichtsergebnisse verwerfen** (Discard face results) resets all windows without deleting references or settings.
4. In the web player, jump to the position and open **X-Ray**. For a detected appearance, **Geschätzt · Ähnlichkeit 0,xx** (Estimated · similarity 0.xx) appears; the tooltip names the image source (`Lokaler Gesichtsabgleich · Trickplay` (Local face matching · Trickplay) or `… · FFmpeg`). The value is a cosine score, not a percentage of recognition confidence. Without a reliable assignment, **Allgemeine Besetzung** (General cast) remains visible.
5. If a scene entry with appearances already exists, it takes precedence; face recognition is no longer triggered for that version. An imported timeline with an empty scene list can be merged with the estimates. A later confirmed import with scenes removes the local face windows for that version.

Playback can also trigger a window: at playback start and on progress reports of a non-paused, non-automated session, provided face recognition is active and the library is allowed. The panel does not need to be open for this. Automated playback does not trigger face recognition. A panel fetch or a pure title lookup does not trigger it either.

### When is which image source used?

- **Trickplay.** Existing Jellyfin Trickplay images are always checked first. The service does not request generation and does not change any Trickplay settings. Per 60-second window, up to 12 tiles are selected evenly; the timestamp is an approximation from tile index, interval, and half an interval. A resolution near 480 pixels wide is preferred; up to three usable resolutions are considered. Outdated or implausible tiles are discarded. Tiles that cannot be decoded count as unusable.
- **FFmpeg.** Only when **Bei fehlenden Trickplay-Bildern FFmpeg verwenden** is active and fewer than two usable Trickplay observations are available are up to four stills loaded from the local file: a pair near the requested position and a pair in the other half of the window, with at most three seconds between images within a pair. This takes up to four FFmpeg calls per run (one image each); if a hardware attempt fails, one CPU attempt per image is added. Hardware acceleration from the general settings is attempted when needed. The FFmpeg budget (`ramMb`, threads, active time) and the worker (`faceRamMb`) are separate settings.
- **Live playback.** With throttling active, a window continues during playback only if exactly one stream is active and it belongs to the requested file; additionally, at most once per 60 seconds. Otherwise the service postpones the window by five seconds. During playback, the worker receives one thread, and the FFmpeg fallback receives at most 30% active time. Outside playback, `cpuThreads` and `dutyPercent` apply.
- **Queue.** Per file, at most one automatically queued window remains. A position jump does not queue the minutes in between. A manual request takes over an automatically queued window of the same minute; conversely, a manual window persists across later automatic events. A manual window is processed before automatic windows. Failures are retried after 30 and 60 seconds, after which the window is discarded.

### Threshold and result lifetime

- **Minimum similarity (cosine)** defaults to **0.55** and is limited to 0.50–0.85. A higher value restricts matches. The value is not a calibrated probability. In addition, the gap to the second-best **actor** must be at least 0.10 if more than one actor with embedded references is present; this is hard-coded in the worker. Additional images of the same actor do not compete as second-best.
- A single match is not enough. In the immediately neighboring observation of the same window, the same key must likewise be usable, reach the threshold, and lie 500 to 12,000 ms away. Each confirmed observation produces an appearance from 2.5 seconds before to 2.5 seconds after, limited to the window and to the midpoints to the neighbors. This way, no appearances are extrapolated across large unsampled gaps; visible gaps can remain between widely spaced samples. Brief cuts between two samples are not detected.
- A window with at least one appearance is not automatically queued again for **30 days**, one without a match for **24 hours**. An administrator can re-queue a window without a match using **Minute prüfen** (Check minute). An unchanged valid result returns HTTP 204 on a repeated manual request. Changes to `faceThreshold`, `faceFfmpeg`, `faceRecognition`, or the reference sources discard all face windows; requesting them again queues them anew.
- **404** means the version cannot be resolved through library permission and the catalog: for example, if the library is not allowed, the plugin is disabled, settings are invalid, or the ID is unknown. **409** means the version was resolved but face recognition is not available: feature not enabled, setup missing, no candidates (neither local cast nor – with complete TMDB reference permission and existing display credits – additional TMDB people), shortcut/no local file, or an existing timeline. If usable references are missing or all reference images are unsuitable, the window is still executed and counts as checked without a match. **400** means a position outside the runtime. **401/403** result from a missing login or missing administrator rights.

## Load, privacy, and security

- **Local processing.** The worker runs as a separate process under the Jellyfin service account. It is started as a single consumer by the background service, runs at most once concurrently, and is terminated after 90 seconds of idle time. The worker receives local file paths to reference images and Trickplay tiles; optional FFmpeg stills are passed as Base64 content in the JSON request via the child process's standard input. None of this goes over the network. The worker receives an environment reduced to a few system variables, runs without a shell, with `-I -B -u` and reduced process priority. Its standard error stream is discarded and not logged.
- **Reference images on disk.** Operator and TMDB references as well as the copies of Jellyfin and legacy cache images are stored as image files under `<DataPath>/smart-xray/references/`; the originals in Jellyfin or under `portraits/` remain in place. The mapping (identity, provenance, rights, expiration, checksum, size, note) is in the table `face_references`. The reference images are personal data and belong in the protected server area and in a controlled backup.
- **No biometrics in the database.** Facial features (128-dimensional SFace vectors) exist only in the worker's memory. Reference images are read in for matching and stored as files, but are not written to the database; embeddings are not persisted. Videos, face crops, and video frames are neither stored permanently nor sent to the API, the catalog service, or third parties. SQLite holds window status, timestamps, cast keys, cosine score, source label, and the reference metadata. The SQLite file and backups therefore contain personal inferences (who is visible when) and belong in the protected server area. The model hashes are verified at worker startup; the worker returns only keys, match scores, timestamps, and usability. The parent process validates the response.
- **Network.** At runtime, face recognition itself does not establish a network connection; the worker code makes no network calls, and network isolation at the operating-system level is not implemented. Jellyfin may fetch a person image from the network via `ConvertImageToLocal` on behalf of reference retrieval if Jellyfin's configuration allows this for the image. TMDB references are retrieved exclusively by the server process and only with confirmed permission. The usual rules for the scene catalog and FFmpeg remain separate.
- **Rights and access.** Manual requests, reference management, and TMDB reference retrievals are reserved for administrators (`RequiresElevation`). The display remains bound to Jellyfin user authorization and the version check. Responses and logs contain no keys, tokens, image paths, or image bytes. The store may be written to only by trusted operators. No URLs are opened from portraits or metadata (except for controlled TMDB retrieval).
- **Resource control.** `faceRamMb` (256–2048 MiB, default 512) limits the worker's budget and the size of a decoded Trickplay sheet. The process monitors itself and is additionally monitored by the parent process; if a limit is exceeded or a timeout occurs, the process tree is terminated. These are soft limits for the worker, not a guarantee for the entire Jellyfin process, driver memory, or VRAM. Model inference runs on the CPU; the hardware option affects only the optional FFmpeg fallback. The worker limits the number of threads, the number of faces per image (at most eight), the reference images (at most 64 from at most 64 actors), and the embedded reference vectors (up to 96 in memory). There is no additional artificial pause time within inference. That is why one thread is used during playback.
- **Biometrics/GDPR.** Processing face images and features for face matching can involve special categories of personal data (Art. 9 GDPR). Local processing, the absence of embedding persistence, and the absence of transmission of face data to third parties reduce risk but do not exempt from the law. The legal classification (legal basis, private/household exemption, transparency, rights of the people depicted) is an open point and rests with the operator; this documentation is not legal advice.
- **Model licenses.** The models are not distributed with the plugin. During operation, the terms of the model files apply. The operator should have commercial or public use reviewed legally; the information in this documentation does not replace legal advice.

## Troubleshooting

| Symptom | Possible cause and action |
|---|---|
| **Gesichtserkennung: Einrichtung fehlt** (Face recognition: Setup missing) | `SMARTXRAY_FACE_HOME` is missing from the service or points to the wrong target; restart Jellyfin after setting it. Check the systemd configuration with `systemctl cat jellyfin` and the effect in the dashboard; do not print the full service environment. The target must contain `venv/bin/python` (Windows: `venv\Scripts\python.exe`), `models/` with both files, and the `face-worker/worker.py` supplied with the plugin. The administration checks only for presence; the worker performs initialization. `faceReady` is not a guarantee of success for a run. |
| **Setup missing despite files being present** | The service user cannot read/execute `venv/` or `models/`, the target is a relative or empty path, or the server was not restarted. Repeat the checks from the Ubuntu section. On Windows, the service needs a machine-level system variable and a restart. |
| **404 on „Minute prüfen“** (Check minute) | The version cannot be resolved for the signed-in user: library not allowed, plugin disabled, settings invalid, version removed, or missing rights. Check library permission and settings. |
| **409 on „Minute prüfen“** (Check minute) | The version was resolved, but face recognition is not available: feature not enabled or not set up, no candidates (neither local cast nor, with complete TMDB reference permission, additional TMDB people), the version is a shortcut or not a local file, or scenes already exist. With existing scenes, 409 is intentional: the import takes precedence. |
| **202, but no matches** | The worker could not achieve sufficiently confirmed matches. In the **Gesichtsreferenzen** (Face references) area, check whether usable references are available and whether the worker skips group photos or unsuitable crops. If Trickplay images are missing or unreadable, enable the option **Bei fehlenden Trickplay-Bildern FFmpeg verwenden** (Use FFmpeg when Trickplay images are missing) or generate Trickplay in Jellyfin. Check portrait quality, threshold, image crop, and spacing of the samples. A checked window without a match is not an error and appears in the statistics. |
| **Actor without a reference** | Check the reasons shown in the **Gesichtsreferenzen** area. `jellyfin_disabled`: source is switched off. `jellyfin_image_missing`: no local Jellyfin portrait and no legacy cache. `tmdb_*`: TMDB source, permission, or key is missing, or TMDB has no portrait. For `no_references`, upload a reference or enable a source. |
| **„Referenz hochladen“ (Upload reference) has no effect** | The mandatory confirmation is missing, the file is not JPEG/PNG/WebP, is larger than 8 MiB or is a link, or the limit of 8 references has been reached. Check server errors 400/413/409/404. |
| **„TMDB-Referenzen laden“ (Load TMDB references) is disabled** | TMDB references are switched off, the written TMDB permission is not attested (`SMARTXRAY_TMDB_FACE_REFERENCES=1` missing), or the TMDB key is missing. The interface states the reason. Without permission, no retrieval takes place. |
| **Old positive matches disappear after a reference change** | Intentional: after a successful upload, deletion, TMDB retrieval, or changed source permission, all face windows are discarded. Check the windows again. **Gesichtsergebnisse verwerfen** (Discard face results) does not delete references. |
| **Reference image is not used** | The worker accepts only images with exactly one face of sufficient confidence. Group photos, very small faces, or unsuitable crops are skipped. Upload a different, frontal single portrait. The dashboard does not mark such images as unusable. |
| **TMDB references are no longer used after 150 days** | Intentional: expired TMDB references are not used and are cleaned up. If permission is still valid, click **TMDB-Referenzen laden** (Load TMDB references) again in the dashboard. |
| **„Alle TMDB-Referenzen löschen“ (Delete all TMDB references) fails** | 401/403: admin rights are missing. 404: the server/plugin does not support the route (update the plugin). Otherwise check the server connection and admin rights. The action is also possible without TMDB permission and key; it removes only TMDB references and resets all face windows. |
| **Changed Jellyfin portrait or legacy cache image has no effect** | Intentional in 0.4.0.0: Jellyfin and legacy cache images are imported only once as a managed copy. To update, remove the relevant row in `face_references` and the file under `references/` while the service is stopped; see [Disabling, updating, and rolling back](#disabling-updating-and-rolling-back). |
| **Worker does not start / setup was reported as present** | Run the smoke test on the server: `printf '%s\n' '{"portraits":[],"frames":[],"threshold":0.55,"margin":0.1}' \| /opt/smart-xray/face/venv/bin/python -I -B -u /pfad/plugin/face-worker/worker.py --models /opt/smart-xray/face/models --threads 1 --memory-mb 512`. `{"ok":true,...}` is expected. Errors usually occur with the wrong architecture, missing system libraries for OpenCV, the wrong Python, or a model hash mismatch. The plugin deliberately logs only the error type (`Smart X-Ray face window failed`), not worker content or local paths. |
| **OpenCV module or venv is missing** | On Ubuntu, install `python3-venv` and run the setup again. Check whether the `python3` interpreter is supported (3.10–3.14) and matches the architecture of the packages. The script uses only binary packages with hashes; nothing is built from sources. |
| **Model download fails** | Check internet access, proxy, or the GitHub LFS media host. The `raw.githubusercontent.com` URLs are unsuitable (LFS pointers). Alternatively, use the manual download with the stated SHA-256 values. |
| **Memory/time budget exceeded** | Increase `faceRamMb` or choose less memory-intensive Trickplay resolutions/titles; during playback, the worker is deliberately more frugal. Take parallel analysis jobs and streams into account. If timeouts persist, check the Jellyfin log for the error type, not for worker details. |
| **Wrong or missing assignment** | The feature recognizes only already listed actors with suitable references. Check whether the reference contains exactly one face, whether the person is assigned to the correct role, and whether the threshold is too strict. With Trickplay, different image crops, subtitles, logos, masks, and large time gaps can lower the match rate. The cosine score is not a percentage. |
| **New portrait file is not used** | The person must be listed in the Jellyfin cast of the version and have a valid person ID; the file must be at `<Jellyfin-DataPath>/smart-xray/portraits/<32-hex>.jpg`, regular, and readable. When it is imported for the first time, a managed copy is created; later changes are not imported automatically (see above). Refresh the statistics if necessary, but only with a Jellyfin cast present and after a restart. |

## Disabling, updating, and rolling back

- **Temporarily disable the reference source:** In the administration, clear **Jellyfin-Porträts und Altbestand als Referenzen verwenden** (Use Jellyfin portraits and the legacy cache as references) and save; the source is then ineffective for matching. All face windows are discarded. Remove `SMARTXRAY_TMDB_FACE_REFERENCES=1` from the service configuration and switch off the `FaceTmdbReferences` setting; afterwards there are no more TMDB reference retrievals. Removing the environment variable takes effect only after a restart; at startup, the service removes completed windows with matches to additional TMDB people, while locally recognized matches remain. The TMDB display and face recognition itself remain separately switchable.
- **Temporarily off (face recognition):** In the administration, clear **Lokale Gesichtserkennung aktivieren** (Enable local face recognition) and save. **All** face windows are discarded; no old estimates remain. After re-enabling, windows must be checked again. References and settings are retained.
- **Delete references:** Remove individual operator/TMDB references via **Löschen** (Delete); Jellyfin/legacy cache references are read-only. All TMDB references can be removed via **Alle TMDB-Referenzen löschen** (Delete all TMDB references) or `POST /SmartXRay/References/Tmdb/Delete`. For complete deletion of all stored references, stop Jellyfin, remove `<DataPath>/smart-xray/references/`, and empty the `face_references` table in `cache.db` (e.g. with SQLite tools while the service is stopped). **Gesichtsergebnisse verwerfen** (Discard face results) discards all windows but no references. Remove the legacy cache `<DataPath>/smart-xray/portraits/` only after checking it yourself; it is not managed by Smart X-Ray.
- **Update a Jellyfin/legacy cache reference:** With the service stopped, delete the relevant row in `face_references` and remove the associated file under `references/`. On the next demand, the current Jellyfin image or the legacy cache is imported again as a copy. No dashboard button exists for this in 0.4.0.0.
- **TMDB termination / revocation:** If TMDB demands deletion of all TMDB content, the TMDB display cache (`<DataPath>/smart-xray/tmdb/portraits/`, table `tmdb_cache`) and all TMDB references must also be deleted. TMDB references can be removed with **Alle TMDB-Referenzen löschen** (Delete all TMDB references) in the reference area – also without permission (equivalent to `POST /SmartXRay/References/Tmdb/Delete`; alternatively `source='tmdb'` in `face_references` together with the files while the service is stopped). Clean up backups and revoke the key. The plugin does not detect a termination automatically; see [TMDB guide](TMDB.en.md#deletion-and-rollback).
- **Permanently remove the worker:** First switch off the feature in the dashboard and stop Jellyfin. Then remove the setup target (by default `/opt/smart-xray/face`) and remove `SMARTXRAY_FACE_HOME` from the service configuration. The plugin folder can then be removed as described in [INSTALL guide](../INSTALL.en.md). Stored estimates and references remain, like other local data; for complete deletion, remove the file or the data directory after taking a backup. The model and Python licenses apply regardless.
- **Update:** Install the new plugin archive and restart Jellyfin. The worker setup (venv, models, `SMARTXRAY_FACE_HOME`) remains unchanged from 0.3.0.0 and does not need to be repeated; the setup script can be run again if needed (it verifies the models by their hashes and installs the pinned packages). The database migration extends `face_references` additively (`user_version=4`); existing timelines, corrections, face windows, and the TMDB display cache are retained. If there is a conflict with an old plugin folder, keep only one copy of the same plugin ID. Back up before upgrading; rolling back to 0.3.0.0 is not tested as a supported path.

## Evidence and limits of this release

- **Test status.** In the final run: **106/106 .NET tests passed** with `X_RAY_FFMPEG` and `SXR_FACE_PROOF_HOME`/`SXR_FACE_PROOF_SCRIPT` set (without these variables, 103 passed, 3 skipped depending on the environment), **16/16 Python tests** with fixtures (12 offline/protocol tests and 4 model inference tests; without fixtures, 12 passed, 4 skipped), **33/33 DOM tests**; the Jellyfin integration test including web browser E2E is fully green (FFmpeg and Trickplay matches, series episode, reference API including rights, upload, deletion, gates and reset, hover panel). Details and limits are in the [Change report 0.4.0.0](Änderungsbericht-0.4.0.0.en.md#tests-and-evidence).
- **Setup.** The setup scripts were tested on 28.12.2026 under Windows x64 with CPython 3.12.14 in fresh target directories: venv creation, installation of the hashed packages, model downloads from the pinned LFS media URLs, size and SHA-256 verification, worker smoke test, and an idempotent second run; `setup.sh` also under Git Bash. Both scripts rejected an existing model that had been replaced by a 131-byte LFS pointer. A native Ubuntu run of the scripts is still pending. The worker setup is unchanged from 0.3.0.0.
- **Reference store.** Tests verify the additive migration to `user_version=4`, the mandatory rights confirmation, size and format hardening, the limit of 8 per identity, expiration, deletion, and invalidation.
- **Candidates.** Tests verify multiple credits, Jellyfin localization, disabled source, legacy cache, TMDB ID mapping, TMDB extra candidates only with complete permission, and the limits of 64 references/64 actors.
- **TMDB references.** Tests with a fake HTTP handler verify that no HTTP occurs without the environment permission or source, that at most 6 images are loaded with permission, that the 150-day limit applies, that storage is separate, and that the display cache is not read. **No real requests to TMDB** are sent; a live run with a real key and actual written permission is not part of the automated tests. The software does not verify the permission.
- **Worker.** .NET and Python tests verify multiple references per actor, maximum aggregation per actor, the margin between actors, mixed and duplicate keys, limits, protocol and memory control, and real model inference with local test images.
- **Display and UI.** Tests verify TMDB extras as estimated matches with attribute, local/imported assignment, no wrong name without a reference or with a doubtful reference, source/rights notes, rights confirmation, upload/deletion, and the absence of paths and secrets in responses and logs.
- **End-to-end.** With approved fixtures, at least one confirmed match, one negative case without a reference, and one contradictory case without a name are checked. The fixtures are synthetic or locally approved; they demonstrate the technical function, not the match rate on real commercial movies and series.
- **Not tested / open.** No calibrated accuracy measurement; no live TMDB run; no verification of rights in images or of the written TMDB permission; no legal review of the GDPR classification; no native Ubuntu/systemd run of the scripts in this release. Further test numbers and limits are in the [Change report 0.4.0.0](Änderungsbericht-0.4.0.0.en.md#tests-and-evidence) and in [TMDB guide](TMDB.en.md).
- Unknown faces are deliberately not clustered, no names are read from the image, no roles are guessed from a portrait, no language is inferred from the face, and no timeline is extrapolated across uncertain gaps.

## Short manual test

```bash
# 1. Verify the worker directly (after setup)
printf '%s\n' '{"portraits":[],"frames":[],"threshold":0.55,"margin":0.1}' | \
  /opt/smart-xray/face/venv/bin/python -I -B -u \
  "/var/lib/jellyfin/plugins/Smart X-Ray_0.4.0.0/face-worker/worker.py" \
  --models /opt/smart-xray/face/models --threads 1 --memory-mb 512

# 2. After enabling it in the dashboard, request a window (adjust token and base URL)
curl -sS -o /dev/null -w '%{http_code}\n' -X POST \
  -H 'Authorization: MediaBrowser Client="Test", Device="Test", DeviceId="test", Version="1", Token="<token>"' \
  'http://127.0.0.1:8096/SmartXRay/Items/<itemId>/Faces?positionMs=87000'

# 3. Check a title's reference status (metadata only, no paths/secrets)
curl -sS -H 'Authorization: MediaBrowser Client="Test", Device="Test", DeviceId="test", Version="1", Token="<token>"' \
  'http://127.0.0.1:8096/SmartXRay/Items/<itemId>/References'
```

The worker response is expected to be `{"ok":true,"referenceCount":0,"frames":[]}`. The HTTP response to the window request is 202 (queued), 204 (already checked), or an error code according to the table. The Python tests are in the source archive under [`face-worker/test_worker.py`](../face-worker/test_worker.py).
