**English** · [Deutsch](Szenen.md) · [Back to README](../README.md)

# In-scene tab, characters and voices

This page describes the released Smart X-Ray **0.5.4.0** with the **In scene** player tab, multilingual original and dub voices, masked characters, multiple roles and twins. Version 0.5.4.0 is published through the plugin repository (tag `v0.5.4.0`); 0.5.3.0, 0.5.2.0, 0.5.1.0, 0.5.0.0 and older versions remain available as history. The existing database and `smart-xray/1` documents remain usable.

## 1. Player integration and client status

### What is implemented

`src/Web/player.js` extends the HTML5 player of Jellyfin Web with a player sheet and a capsule-style tab bar:

- **In dieser Szene** (English: *In scene*; the UI label itself remains German for now) shows the performers belonging to the current playback position as horizontal, scrollable cards with portrait, performer name, role name, character hints and — when documented — original and dub voices.
- **X-Ray** shows the previous vertical list with sources, estimates and the compact TMDB mark. The complete mandatory text remains reachable in the admin area and via the info control of the mark.
- The previous X-Ray hover and pin behaviour remains available as an alternative.
- Cards update during playback from the position, react to seeks and audio-track changes, and load only while the player area is visible. The existing six-second and race guards remain in force.
- Mouse, touch and keyboard are supported: scrolling/swiping, focusable cards, Enter/Space for details, arrow/Home/End navigation in the tab bar and Escape to close with focus returned. Focus rings are visible, touch targets are at least 44 px, and `prefers-reduced-motion` is respected.
- Since 0.5.4.0 the scene sheet sits at the lower left above the controls; it is at most 30 rem wide and 40 vh high, and its cards are 4.9–5.9 rem wide. Sheet, cards, and hover panel use a translucent glass look with blur (the hover panel remains 19 rem wide). On narrow displays the sheet becomes a full-width bottom sheet. The cards stay horizontal; the content is not converted into a desktop table.

The player also looks for a host tab list. If a player actually exposes a `role="tablist"` with suitable player sections, a tab can be attached there. Jellyfin Web 12.4 has no such bar. There the additional OSD button opens the player sheet with its own tab bar. No existing section named “Info”, “Chapters” or “Queue” is replaced or rebuilt.

### Verified client support

This assessment is based on source review and the existing automated DOM tests; only Jellyfin Web 12.4 was actually executed in this project.

| Client | Player base | Existing Info/Chapters/Queue surface | Smart X-Ray integration | Status |
|---|---|---|---|---|
| **Jellyfin Web 12.4** | HTML5 legacy OSD, embedded by the modern video route | No shared tab bar; info/chapters/audio/settings are buttons and Queue is a separate page | Own tab bar in the player sheet plus OSD button; optional host tab-list adapter | **Tested** with jsdom; not cross-checked in a production Jellyfin installation with real video |
| **Swiftfin** | Native SwiftUI app (iOS/tvOS), MPV by default | **Yes:** capsule tabs for Info, Chapters and Queue | Server plugins cannot inject SwiftUI. A fourth “In scene” supplement would be a change to Swiftfin itself (PR/fork) using the existing API | **Not integrated, untested**; best UI anchor |
| **Jellyfin Android** | Native ExoPlayer by default; WebView and external players are options | Info/chapter/queue controls in the native player, but no shared tab bar | The script could only apply in “Web player” mode with the HTML5 player; native/external players need app code | **Not integrated, untested** |
| **Streamyfin** | React Native/Expo; MPV by default, ExoPlayer optional | Own chapter/episode/info overlays and sheets, no shared tab bar | Requires an app view and Jellyfin SDK call | **Not integrated, untested** |
| **Wholphin** | Kotlin/Jetpack Compose for Android TV; ExoPlayer or MPV | Separate chapters and queue rows/overlays, no shared info/tab bar | Requires a Compose extension | **Not integrated, untested** |
| **Jellyfin Desktop** (formerly Jellyfin Media Player) | Qt WebEngine plus libmpv | Web OSD, but no native tab bar | The MPV path has no HTML5 `<video>`; the current script does not apply there. A desktop-specific integration would be needed | **Not integrated, untested** |
| Other TV, desktop, cast and third-party clients | Varies | Not examined | Authenticated API with media ID, position and audio language is usable | No UI integration; no guarantee |

**Important:** In the examined upstream clients the **Info / Chapters / Queue** triad is verified only in Swiftfin. No examined client already contains an “In scene” tab. The original description matches Swiftfin’s capsule-tab style; no concrete screenshot file was available during implementation. The web implementation follows that style but is not a Swiftfin integration. A support claim for Swiftfin requires an app change and its own runtime test.

## 2. Extended data model

The extension is additive. A `smart-xray/1` document without the new fields behaves as before. Existing keys (`people[].key`) remain the scene IDs; the new fields describe the role and cast behind them.

```json
{
  "format": "smart-xray/1",
  "edition": "Demo version",
  "durationMs": 40000,
  "source": "Permitted, documented metadata source",
  "license": "CC0-1.0",
  "characters": [
    {
      "id": "hero",
      "name": "Hero",
      "aliases": ["Hero / Person X"],
      "masked": true,
      "twinGroup": null,
      "image": true
    }
  ],
  "people": [
    {
      "key": "hero-a",
      "name": "Demo Performer A",
      "role": "Hero",
      "characterId": "hero",
      "actorId": "demo-a",
      "assignment": "estimated",
      "masked": true,
      "characterImage": true,
      "voices": [
        { "language": "en", "name": "Demo original voice", "original": true, "source": "Documented original cast" },
        { "language": "de", "name": "Demo German dub", "original": false, "source": "Documented German dub cast" },
        { "language": "it", "name": "Demo Italian dub", "original": false, "source": "Documented Italian dub cast" }
      ]
    }
  ],
  "scenes": [
    { "startMs": 0, "endMs": 10000, "key": "hero-a", "confidence": 1.0, "source": "Demo timeline" }
  ]
}
```

### `characters`

Optional, at most 2,000 entries:

| Field | Meaning |
|---|---|
| `id` | Stable character ID, with the same character restrictions as `people[].key` (1–80 ASCII letters, digits, `-`, `_`). |
| `name` | Canonical role/character name. |
| `aliases` | Optional, up to 20 alternative names such as masked identity and civilian name. No free image URL. |
| `masked` | `true` for masked or fully costumed characters. A costume is not proof of a performer; see section 4. |
| `twinGroup` | Optional ID of a twin group. Characters with the same ID stay separate but are treated as hard to distinguish by face estimates. |
| `image` | `true` when a local character image is stored under the character ID. |

### Additional fields in `people[]`

| Field | Meaning |
|---|---|
| `characterId` | References a character. Default when omitted: the role key itself. Several `people` entries with the same `characterId` are multiple castings/appearances of the same role. |
| `actorId` | Stable performer ID. Several roles played by the same performer carry the same `actorId`; different people — especially twins — must have different `actorId` values. When omitted, an ID is derived from the normalised name. Set it explicitly for people with identical names and for unambiguous twins. |
| `assignment` | `confirmed` or `estimated`. A masked/costumed assignment without this field defaults to `estimated`; set `confirmed` explicitly only when the role information is documented. |
| `masked`, `characterAliases`, `twinGroup` | Optional role-specific overrides of the character data. |
| `characterImage` | As before: a local role/character image. In addition, `characters[].image` can enable the image for all castings of the same character. |

In the display JSON, each entry contains the previous fields plus:

| Response field | Meaning |
|---|---|
| `characterId`, `characterName`, `characterAliases` | Resolved character association. |
| `masked`, `twinGroup` | Resolved masking and twin information. |
| `actorId` | Resolved performer ID. |
| `assignmentCertainty` | `confirmed` or `estimated`. Scene presence can additionally be marked as a face estimate through `estimated` and `source`. |
| `originalVoices[]`, `dubVoices[]` | Complete lists of documented voices for the original track and the active audio language. `originalVoice`/`dubVoice` still contain the first voice for older clients. |

The complete API description is in the [API documentation](API.en.md#in-scene-characters-and-voices).

## 3. Voices for animation and dubs

- **Explicit claims only.** Voices come exclusively from `voices[]` in an authorised import or from a manual correction. Missing data stays empty. Nothing is derived from role names, performer names, TMDB credits, the audio-format label or face recognition.
- **Multiple languages.** Each voice has `language`, `name`, `original` and `source`. Any normalised language code is accepted, especially `de`, `en` and `it`.
- **Original and dub separate.** Original voices are always shown regardless of the active audio track. Dub voices appear only for the active language. Without a reported language no dub voices are shown. An original voice in the same language is not presented as a dub voice.
- **Multiple speakers.** Multiple original voices and multiple dub voices per language are allowed (for example age versions or different castings). Exact duplicates are rejected. A manual correction still replaces exactly one slot (original or one language) with one voice; **Remove correction** restores the imported state.
- **No invented sources.** `source` is required. The plugin does not verify factual accuracy or usage rights; the import is the operator’s confirmation. TMDB remains display-only for cast and portraits and is not interpreted as a voice source. There is no automatic external original/dub voice lookup. Missing speakers are therefore not guessed; the operator must import the data from a permissible, documented source.
- **Example animation:** [Animation.smartxray.json](../examples/Animation.smartxray.json) contains a fictional role with two castings/age versions, multiple dub voices (DE/IT) and one performer with two roles. The data is explicitly synthetic.

## 4. Masked characters and costumes

A visible costume or mask is never evaluated as proof of a performer. The association must come from documented role information, a permitted character reference, an existing scene timeline or a manual confirmation.

- If `masked` is set and no explicit assignment exists, `assignmentCertainty` is **`estimated`**. This also applies to a manual override that only sets `masked=true`.
- `confirmed` is an explicit operator statement, not an automatic check by the plugin. Source and rights must be reviewed before setting it.
- Face recognition changes no character assignment and produces no mask-to-performer inference. If a local face matches a performer associated with several distinct characters, none of those roles is forced for the scene; the general cast remains visible. This prevents a false role being chosen for a performer with multiple roles or for twins played by the same performer.
- A face hit additionally remains `estimated=true` with the source `Lokaler Gesichtsabgleich · …` (local face match); the similarity is not a probability.
- Example: [MaskedTwins.smartxray.json](../examples/MaskedTwins.smartxray.json) contains a deliberately `estimated` masked assignment and a confirmed second casting. The data is synthetic.

## 5. Multiple roles and twins

### One performer, several roles

Several `people` entries with different `key` and `characterId` values but the same `actorId` remain separate roles. The general cast shows both. The scene timeline may show them at different times.

### One role, several performers

Several `people` entries with the same `characterId` but different `actorId` values are permitted castings or age versions. The role then appears with several cards. The scene timeline selects through the respective `key`.

### Twins

- Twins receive **different `characterId` and `actorId` values**. Similar names or faces never cause a merge.
- The shared `twinGroup` is declarative. It can be set on `characters[]` or `people[]`.
- For two performers in the same `twinGroup`, local face recognition uses a stricter margin of **0.15 instead of 0.10** between the two best performers. If the gap is insufficient, the hit is discarded. The margin applies only when both best candidates are documented members of the same twin group.
- A performer who plays several distinct characters is not resolved through a twin margin: role-level face hits for that performer are discarded so none of the roles is forced. This also covers twins played by the same performer.
- Twins are not merged automatically across episodes or versions. Within a series, the same character and performer IDs may be reused in imported per-episode timelines; the plugin does not derive that link itself.
- A scene’s assignment to a twin comes from the timeline or documented role data. Face recognition is only a presence estimate, not an identity guarantee.

## 6. Manual assignments

### Admin interface

Under **Titel prüfen, Szenen importieren und Stimmen bearbeiten → Charaktere und Zuordnungen** the operator can set character ID, character name, aliases, performer ID, display name, masking, assignment certainty, twin group and local character image for a role. The fields are prefilled with the currently effective values. **Zuordnung speichern** replaces the manual override for that role; **Überschreibung entfernen** deletes it. A change never replaces the scene timeline.

The page shows the effective state in plain text, such as “maskiert/kostümiert” (masked/costumed) and “Zuordnung geschätzt” (assignment estimated). Masked assignments without explicit confirmation remain visibly estimated.

### API

- `GET /SmartXRay/Items/{itemId}/Cast` (administrator): returns the current entries and manual overrides.
- `POST /SmartXRay/Items/{itemId}/Cast` (administrator): stores a complete override for an existing role key. Body:

```json
{
  "key": "hero-a",
  "characterId": "hero",
  "characterName": "Hero",
  "aliases": ["Hero / Person X"],
  "actorId": "demo-a",
  "actorName": null,
  "masked": true,
  "twinGroup": null,
  "assignment": "estimated",
  "characterImage": true
}
```

Fields set to `null` are not forced; `aliases: []` clears the manual alternative names. `assignment` is `confirmed` or `estimated`; when omitted, masked figures safely default to an estimate again. Invalid IDs, more than 20 aliases, unknown roles or invalid assignment values result in 400.

- `DELETE /SmartXRay/Items/{itemId}/Cast/{key}` (administrator): removes the manual override.
- A manual override is deleted when a new import gives the same role a different identity or the file version changes. An old assignment therefore cannot silently remain attached to a newly credited role.

## 7. Character images

Character images are display images, not biometric references. They are not automatically passed to face recognition.

A local JPEG between 4 bytes and 2 MiB is accepted at:

```text
<Jellyfin-DataPath>/smart-xray/characters/<itemId>/<key>.jpg
<Jellyfin-DataPath>/smart-xray/characters/<itemId>/<characterId>.jpg
```

The first is the previous role-keyed location. The second allows a shared image for several castings/appearances of the same character. The server checks path, file type and magic bytes; the image route remains bound to the Jellyfin session and access to the version. The client cannot inject an arbitrary URL. When no image exists, the card shows initials.

## 8. Performance, security and rights

- **No library scan.** The extension introduces no new full scans. Display, manual assignments and imports work on demand for the requested version. The existing trickplay, cache, scene and face-window mechanisms are unchanged.
- **No video data leaves the server.** Characters, voices and assignments are built locally from imported/manual data. Videos, face images, references and embeddings do not leave the server. The addition introduces no new external transfer.
- **External metadata remains optional.** TMDB display and TMDB face references keep their separate switches, rights notices and deadlines. There is no new automatic voice-actor query and no TMDB voice inference.
- **Rights.** The import confirms that the data is permitted for this version. The plugin does not verify copyright, personality or neighbouring rights. Image and voice data may contain personal data; the operator must document origin and scope of use.
- **No face linking.** Faces are not linked through roles or names. Matching remains limited to existing references; twins get a stricter margin. Accuracy on real productions is neither calibrated nor guaranteed.
- **Data minimisation.** The new table stores only manual assignments; it contains no images, videos, embeddings or voice profiles. Character images are separate files under the stated directory.

## 9. Database, migration and compatibility

- The schema is raised additively to **`PRAGMA user_version=6`**. The only new table is `cast_edits` (`id`, `key`, `doc`, `updated`) with a foreign key to `media` and delete cascade.
- Existing tables `media`, `timelines`, `voices`, `jobs`, `face_windows`, `tmdb_cache`, `face_references` and `face_reference_fetches` remain unchanged. Existing timelines, voice corrections, face windows and references are not rewritten.
- Old databases are migrated additively on open. The previous schema-5 tests are updated to schema 6; one test opens a database with a foreign marker and `user_version=5`, verifies that its data is retained, and checks the new version.
- Old `smart-xray/1` documents without `characters` and the new `people` fields remain valid. Scene and voice output then contains the previous values; `characterId` equals the role key, `actorId` is derived from the name, and the assignment counts as `confirmed`.
- A backup before upgrading is still recommended. Downgrading to an older plugin version is not intended; old versions ignore the new table and do not know the new JSON fields.
- Version **0.5.0.0** is published on `main` with tag `v0.5.0.0`; package, manifest, checksums and this documentation were updated together. The previous package **0.4.1.0** and older releases remain available as history.

## 10. Acceptance and test status

### Automated checks

| Area | What is checked | Result |
|---|---|---|
| Full .NET suite | previous functions plus the new extension | **123/123 passed** with the optional fixtures set (`X_RAY_FFMPEG`, `SXR_FACE_PROOF_HOME`/`SXR_FACE_PROOF_SCRIPT`); without them, 120 passed and 3 were skipped. Skipped tests are not counted as passed. |
| Extended timelines | characters, aliases, two performers for one role, two roles for one performer, twins, multiple original/dub voices | passed |
| Language selection | DE, EN, IT, missing language, unknown language; no invented dub voice; manual correction replaces only its slot | passed |
| Masks | default estimate for masked data, explicit confirmation, manual override without confirmation stays estimated | passed |
| Face safety | a multi-role performer is not assigned to a character by face; twin margin 0.15; twin-group validation; real worker proof with local fixtures | passed (margin logic checked directly in the worker test; no real twin-specific model run and no calibrated accuracy) |
| Manual overrides | persistence, reopen, removal, revocation on role change and file-version change | passed |
| Migration | additive schema-6 migration, retention of a foreign marker, old timeline format | passed |
| Example documents | all three shipped examples parse | passed |
| Face worker (Python) | 14 offline tests including twin margin and protocol validation | passed |
| Installer (syntax, helper mock, Bash sandbox) | run without a real Jellyfin for 0.5.0.0 | **8/8 passed**; real Jellyfin API test skipped |
| Player web tests | see the [web player documentation](Web.en.md#tests); results for this state are recorded there | **46/46 passed** (13 new, 33 existing) |

### Not or only partially tested

- **No real Jellyfin 12.4 run with the new player script and real video** in this change. The checks are DOM tests with the original player HTML and simulated API behaviour. A run with Jellyfin Web 12.4, Edge and a real movie remains open for acceptance.
- **No runtime test in Swiftfin, Jellyfin Android, Streamyfin, Wholphin or Jellyfin Desktop.** Client statements come from source analysis; only Jellyfin Web 12.4 is marked as tested.
- **No calibrated face-recognition accuracy** for commercial films, masks or twins. The twin margin is a safety rule against forced mismatches, not a guarantee.
- **No automatic external voice source.** For real animated titles, verified, permitted data must be imported or maintained manually. The examples are synthetic.
- **No complete UI translation.** The web and admin interfaces remain German; “In scene” is the English name of the same function, not a language switch.

## 11. Limits and deliberate decisions

- The integration is an extension for the HTML5 player, not a change to Jellyfin Web files and not a native client extension.
- An additional Swiftfin tab would be an app change; it is not implemented here.
- Multiple roles are recognised as belonging together only when `actorId` matches. Multiple performers of one role are recognised as the same role only when `characterId` matches. When IDs are missing, nothing is merged.
- The display can only be as complete as the imported data. Missing voices, characters, aliases or images are neither replaced nor estimated.
- RTL languages, non-linear regional language variants and different dubbing studios for the same language remain undistinguished.
