**English** · [Deutsch](Vergleich.md) · [Back to README](../README.md)

# Comparison with Jellyfin X-Ray

**The main saving arises when a reliable assignment already exists.** In the experiment, the existing X-Ray was able to build a stored timeline quickly. After a successful import, Smart X-Ray does not need to decode images for position queries. For the rarer case where image matching is required, the second table shows the cost of the respective image preparation. The [SQLite and import measurements for Smart X-Ray](Benchmarks.en.md) supplement the figures here.

## How the measurements were taken

- The [measurement application](../benchmarks/Upstream/Program.cs) references original classes from [jobinlawrance/jellyfin-xray, commit 10faf6c](https://github.com/jobinlawrance/jellyfin-xray/tree/10faf6c87192189620ccaa2fff72ac4cd1fecdea). For `ResultStore`, minimal test objects provide only the paths and the item ID. Real files are written and read. Measurements without HTTP, Jellyfin process, user validation, external metadata, or browser.
- System with AMD Ryzen 7 9850X3D, eight logical CPUs visible to the process, Windows x64 Build 26300, SDK 10.0.405, .NET 10.0.16, Release. The values come from a running desktop system. Separate measurements are needed for the target server on Ubuntu.
- One warm-up run per phase, then `n` repetitions in a loop. Three independent measurement series with new processes. For each phase, the tables give the series with the median runtime and its CPU values. The range covers the three series means. [Raw data as CSV](../benchmarks/Upstream/results.csv)
- `Stopwatch` measures elapsed time. `Process.TotalProcessorTime` measures the CPU time of all threads of the .NET process, including runtime, JIT, and garbage collection. 100 % corresponds to one continuously busy logical core. Small values fluctuate due to timer resolution. **The video runtime includes FFmpeg and FFprobe. Their CPU time is not included in the CPU column.**

## Existing X-Ray result and synthetic evaluation

The test document contains ten persons and 240 contiguous intervals of 30 seconds each, corresponding to two hours. In interval `j`, only person `j % 10` is entered. The position sequence is `(i × 73) % 7200 + 0.5` seconds for `i = 0 … 9999`. The associated one-byte placeholder tests the file comparison and is never decoded.

| Operation in the existing X-Ray | n | Time per operation | Range | CPU time | CPU |
|---|---:|---:|---:|---:|---:|
| Load JSON and build the entire timeline | 1,000 | 1.989 ms | 1.60–2.03 ms | 2.359 ms | 118.6 % |
| Look up 10,000 positions in an already loaded timeline | 100 | 3.999 ms | 2.44–4.05 ms | 5.625 ms | 140.7 % |
| Prepare 3,600 synthetic RGB images and divide them into scenes | 3 | 290.28 ms | 285.98–291.01 ms | 286.46 ms | 98.7 % |
| Group and label 3,600 already available synthetic vectors | 3 | 382.49 ms | 376.12–390.84 ms | 369.79 ms | 96.7 % |

The first row uses `ResultStore.LoadAsync` and `Timeline.Build` with a warm summary and threshold 0.4. The second reproduces the web client's linear search in C#. A comparison with 10,000 individual database or HTTP requests would be misleading. In the browser, a title's timeline is usually loaded once.

**Storage and assignment.** The JSON file requires 20,728 bytes (SHA-256 `4aaa0bd78c45eb74d1a1eed845cf90f8bdf3493ddc6b81e0566cadcce22d6beb`). It contains neither facial features nor preview images. Directory and file system overhead, models, and progress files are excluded. All 10,000 positions match the specification. This checks the temporal assignment in the test document.

The last two rows use prepared single-color images at 320 × 180 pixels and exactly distinguishable artificial 512-dimensional vectors. `FrameLook` and `SceneDetector` deliver all 240 expected scenes exactly. `FaceClusterer` and `CastLabeller` assign all 3,600 test vectors to the correct ten groups. The inputs were deliberately constructed to be unambiguous. The times cover individual processing stages. They contain no face recognition and allow no statement about its real accuracy.

## Same video, different image preparation

65 seconds of synthetic H.264 test video at 320 × 240 pixels, 24 frames/s, and at most 60 frames between keyframes. FFmpeg 8.1.3-Jellyfin was used with software decoding and one decoder thread. Smart X-Ray receives the runtime from the experiment, uses a 256 MiB memory budget, and has no artificial wait times for this measurement.

| Work per clip | n | Time | Range | .NET CPU time | .NET CPU |
|---|---:|---:|---:|---:|---:|
| X-Ray with VideoInfo, sample selection, RGB, and FrameLook | 30 | 110.98 ms | 109.83–126.14 ms | 39.06 ms | 35.2 % |
| X-Ray with known image size and preselected keyframe mode | 30 | 48.52 ms | 45.25–51.87 ms | 11.46 ms | 23.6 % |
| Smart X-Ray with FrameProbe.VideoAsync | 30 | 43.68 ms | 43.24–43.86 ms | 7.81 ms | 17.9 % |

X-Ray creates 26 detailed image descriptions. Smart X-Ray keeps eight candidates for time anchors from downscaled grayscale images. A large part of the difference from the first row disappears when two FFprobe calls are omitted. With such a short clip, process startup weighs particularly heavily. None of these measurements includes the later comparison with reference data, model inference, or the actual identification of performers. An extrapolation to an entire library would therefore be inadmissible.

## Reproduction on Ubuntu

Prerequisites are Git, .NET SDK 10.0.405, and Jellyfin FFmpeg with FFprobe. The commands run in the root directory of the Smart X-Ray source package. The benchmark is separate from the plugin build. It compiles selected GPL source files from the specified commit. The Git working copy and all generated data remain in the newly created test directory.

```bash
set -eu
d=$(mktemp -d)
rev=10faf6c87192189620ccaa2fff72ac4cd1fecdea
git init -q "$d/upstream"
git -C "$d/upstream" fetch --depth 1 https://github.com/jobinlawrance/jellyfin-xray.git "$rev"
git -C "$d/upstream" checkout --detach FETCH_HEAD
test "$(git -C "$d/upstream" rev-parse HEAD)" = "$rev"
dotnet build benchmarks/Upstream -c Release -p:XRayRoot="$d/upstream" \
  -p:RestoreLockedMode=true --artifacts-path "$d/build"
app="$d/build/bin/Upstream/release/Upstream.dll"
ff=/usr/lib/jellyfin-ffmpeg
"$ff/ffmpeg" -hide_banner -loglevel error -f lavfi -i testsrc2=s=320x240:r=24:d=65 \
  -threads 1 -c:v libx264 -g 60 -pix_fmt yuv420p "$d/clip.mp4"
for run in 1 2 3
do
  dotnet "$app" --video "$d/clip.mp4" "$ff/ffmpeg" "$ff/ffprobe"
  dotnet "$app" "$d/data-$run"
done
printf 'Testdateien in %s\n' "$d"
```

To generate only the import, after the build `FIXTURE_ONLY=1 dotnet "$app" "$d/fixture"` is sufficient. Every target directory must be new. The parameters produce a deterministic `movie.xray.json` and the matching media placeholder.

For a robust comparison of real recognition, a locally approved set of annotated titles in several cuts and languages is needed. Query the same points in time for each variant, count confirmed and unknown names separately, and report precision, recall, and share with scene data. General cast counts as abstention. Record CPU of server and child processes together, and measure GPU time separately. Cold start without data, first import, and repetition with a warm cache are separate experiments. A complete test with licensed face models and real movies is still pending.
