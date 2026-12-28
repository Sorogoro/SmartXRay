**English** · [Deutsch](Analyse.md) · [Back to README](../README.md)

# Align alternate cuts locally

Smart X-Ray can transfer **already documented appearances** from a reference version to other files of the same work. It does this by comparing short image signatures of the entire frame. If the assignment is unclear, the gap in the timeline remains. The interface shows the general cast there. Image similarity alone cannot determine either an actor or a voice role.

This document describes image matching between alternate cuts. Local face recognition is a separate process for versions without scene data: it assigns faces from already documented cast portraits and produces estimates for the respective 60-second window. Setup and limitations are described in [Gesichter.en.md](Gesichter.en.md).

For matching, local analysis must be enabled in the dashboard. The central API is optional. A dedicated import for exactly the file at hand also works without analysis. For external versions that happen to have the same runtime, explicitly set `"requireSync": true` in the import. Data from the central interface always requires matching. If runtimes differ by more than 250 ms, the import also requests matching.

## Prepare the reference

The basis is a verified timeline in the `smart-xray/1` format for the **reference file**. Before enrichment, roles, appearance times in milliseconds, and the cut must match this file. The local helper in the source package requires the .NET SDK from `global.json` as well as `ffmpeg` and `ffprobe` from the same directory. Example in the project directory on Ubuntu

```bash
dotnet restore tools/anchors --locked-mode
dotnet run --no-restore -c Release --project tools/anchors -- \
  /usr/lib/jellyfin-ffmpeg/ffmpeg /media/Referenz.mkv \
  eingabe.json referenz-mit-ankern.json
```

The helper reads the runtime from the media container, checks the deviation, and generates the anchors in sections for exactly this file. The output replaces the `anchors` field. An existing output file is rejected. All other fields remain unchanged in content. The full structural validation, including the media ID, takes place during plugin import. A successful self-comparison only confirms that the image sequence is distinguishable. It does not verify the factual correctness of the roles.

For example, an anchor has the form `{"atMs":15000,"hash":"ffc0ff03e03cce66"}`. The array must contain ascending, unique times smaller than `durationMs`. At most 20,000 anchors are permitted, with a total maximum of 4 MiB of JSON. Import the reference as administrator with `requireSync` for the target title, or place it as `Film.smartxray.json` next to `Film.mkv`. The plugin can also use a timeline already imported in the same library folder, with matching external media identifier and anchors, as a local reference.

## Evaluation

1. The background service works in 60-second sections. After each section, it stores the image signatures and the next position in SQLite. After an interruption, the last partially processed section may be processed again.
2. The sampler checks existing Jellyfin trickplay tiles. It prefers the smallest suitable resolution and discards stale or implausible data. It keeps at most one decoded tile permanently in memory. It does not request new trickplay generation.
3. Without usable tiles, FFmpeg evaluates keyframes with priority. For gaps of 18 seconds or more, the sampler additionally looks for a single frame in the middle of the gap, at most three times per section. The time values come from FFmpeg's output statistics. [FFmpeg documents the timestamps](https://ffmpeg.org/ffmpeg.html#stats_005fenc_005fpre) and [image skipping](https://ffmpeg.org/ffmpeg-all.html#Codec-Options).
4. Each image is scaled to 9 × 8 grayscale values. For each row, comparing two adjacent pixels yields one bit. If the right value is greater, a one is set. The 64 bits run row by row from the top left, starting at the most significant bit. The representation uses 16 hexadecimal digits. Images with very low contrast are excluded. A spacing of ten seconds is typical. For larger image changes with 16 or more differing bits, spacings down to two seconds are possible.
5. Two anchors count only if each chooses the other as its best match. The Hamming distance may be at most four. The second-best candidate must show at least three additional bit errors. Repeated shots and flashbacks may therefore intentionally remain unconsidered.
6. At least three consistent pairs spanning at least eight seconds form an interval. On the reference side, the pairs may be at most 30 seconds apart. The linear time factor must lie between 0.95 and 1.05. After an extension, previous anchors may deviate from the new line by at most 250 ms. This allows offsets before and after an insert to differ. The projection clips appearances to documented intervals. There is no extrapolation into the intro or credits.

The confidence score of an interval is a heuristic value of 0.98 minus 0.03 per differing bit of the worst accepted match. The lower value of the reference and the interval determines what is displayed. This number is not an empirically measured match probability. A different framing, different keyframes, black bars, broadcaster logos, static animations, and new edits can reduce coverage. Short cuts between two anchors may remain undetected.

## Load and privacy

The analysis runs locally and starts FFmpeg without a shell, using a list of permitted media containers. The only allowed input is a local file. The image signatures are not face profiles. They remain in the local database or the explicitly generated JSON file. A server uploads neither its own anchors nor images.

Decoder and filter threads are configurable for background work. The sampler limits FFmpeg's single allocation and checks the child process's resident memory approximately every 100 ms during longer calls. It aborts when the limit is exceeded. Short-term peaks, driver memory, VRAM, and the Jellyfin main process fall outside this soft limit. Every started FFmpeg call has a time limit of 60 seconds. The default pause after a call is two thirds of its runtime. This yields approximately 60 percent active time per call. It is not a fixed CPU quota.

On Linux, for GPU index 0 the hardware option first selects VAAPI via `/dev/dri/renderD128` if the device exists. Otherwise, it tries CUDA with this index. Further indices increase the respective device number. A failed hardware call is retried on the CPU. Device access and codec support depend on the server. There is no GPU percentage or VRAM guarantee. [FFmpeg explains device selection and limitations](https://ffmpeg.org/ffmpeg.html#Advanced-Video-options). When stream throttling is active, the service delays the next section as long as a stream is running.

The information on threads, the memory limit, pauses, and the GPU in this section concerns image matching. Face recognition has its own limits: it prefers existing trickplay images and starts FFmpeg only when the option is explicitly enabled and too few usable previews are available. The optional Python worker has its own memory and time budget. Details are in [Gesichter.en.md](Gesichter.en.md) and [Architecture](Architektur.en.md#local-face-recognition).

## Distinction from face recognition

Image anchors and face recognition answer different questions and are controlled separately. Image matching compares signatures of the entire frame to transfer known appearance times between versions. It does not create a person identity and requires a reference with anchors. Optional face recognition uses reference images of the Jellyfin cast (by default local Jellyfin portraits and the legacy portrait cache, plus optional admin uploads and—only under an express written special agreement with TMDB outside the standard API terms—TMDB references; the software does not verify the agreement) and looks for their recognition in a requested movie or episode window. It is usable even without a reference and without an external catalog, but provides only estimates for already known cast and no identity of unknown persons.

Face results are not stored as anchors, not incorporated into `timelines`, and not transferred to other alternate cuts; they serve display only. Conversely, image anchors do not flow into face recognition. For image matching, `requireSync` remains required unchanged, even when face recognition is active. A timeline with appearances takes precedence over face results.

The optional [TMDB display](TMDB.en.md) is likewise not part of image matching. It provides only cast and portraits, no scenes, no appearance times, no image anchors, and no face references. Neither its presence nor its absence changes the synchronization described here or the requirements for `requireSync`. The optional TMDB **face reference source** is a separate path (only under an express written special agreement outside the standard API terms, with the setting, environment self-attestation, and key; see [Gesichter.en.md](Gesichter.en.md) and [TMDB.en.md](TMDB.en.md)) and is also not part of image matching.

## Integration test

The „Aktive FFmpeg-Zeit“ (Active FFmpeg time) setting changes the pauses between calls for CPU and GPU. At 100 percent, the artificial pause is omitted. At 10 percent, it is nine times the call duration. Stream throttling can still delay entire sections.

```bash
X_RAY_FFMPEG=/usr/lib/jellyfin-ffmpeg/ffmpeg \
  dotnet test tests -c Release --filter FullyQualifiedName~AnalysisTests
```

The optional FFmpeg test generates 40 seconds of geometric patterns itself, a second version with three seconds of lead-in and doubled resolution, and a JPEG grid. It checks that second 20 maps to second 23, also with an unreadable video file and usable trickplay images. The Jellyfin managers are simulated in the test. Further checks cover ambiguity, interruption, time windows, and cut changes. The test does not cover a real GPU or movie-level accuracy.

The acceptance test for face recognition with local test media, portraits, and models is described in [Gesichter.en.md](Gesichter.en.md).
