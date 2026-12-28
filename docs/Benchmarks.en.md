**English** · [Deutsch](Benchmarks.md) · [Back to README](../README.md)

# Benchmark measurements for Smart X-Ray 0.5.0.0

**When a timeline already exists, FFmpeg and face recognition stay off.** The most important performance gain is the work that is skipped. The measurements so far do not demonstrate a general speedup of recognition. The comparison programs perform different work steps and test the assignment with known data.

The measurements in this document were taken without model inference, without the optional local face recognition available since 0.2.0, without the optional TMDB display available since 0.3.0.0, and without the optional reference management available since 0.4.0.0. They describe display, storage, and image anchor preparation, not face recognition, TMDB requests, or the resolution, loading, and embedding of reference images. No measurement of CPU time, memory, latency, or accuracy for these features is available. This also applies to the 0.4.1.0 follow-up: fetch state, rotation, cooldowns, top-up, provenance trail, finding diagnostics, and periodic cleanup are technically tested but not measured. The 0.5.0.0 extension adds local character metadata, cast overlays, and the in-scene player sheet; it introduces no new scan or analysis workload, but its view and UI overhead were not benchmarked in this pass. The figures below remain the previous baseline.

## Comparison on the same dataset

Two hours, ten fictional persons, 240 intervals with one documented appearance each. The input file comes from the real `ResultStore` of the earlier plugin. Test environment: Windows x64, Ryzen 7 9850X3D, eight logical CPUs visible to the process, .NET 10.0.16, Release. Three separate processes per measurement series. The series with the median runtime for the respective step and its CPU value is reported. CPU equals the sum of process CPU time divided by elapsed time. 100 % corresponds to one fully occupied logical core. Runtime services and garbage collection can use additional cores.

| Test | Previous X-Ray | Smart X-Ray |
|---|---:|---:|
| Read JSON and build the time view, without SQLite write, 1,000 runs | 1.989 ms · 118.6 % CPU | 0.998 ms · 104.8 % CPU |
| 10,000 positions in a ready-built view, 100 runs | 3.999 ms · 140.7 % CPU | 4.094 ms · 141.2 % CPU |
| Correct test positions | 10,000 / 10,000 | 10,000 / 10,000 |
| Storage of one title | 20,728 B JSON | 61,440 B SQLite including schema, indexes, and metadata |
| Image preparation for a 65-second test clip, 30 runs | 110.98 ms incl. FFprobe or 48.52 ms with known image size | 43.68 ms with known runtime |
| CPU of the .NET process in the video test | 35.2 % or 23.6 % | 17.9 % |

The previous client searches linearly in prepared data. The Smart X-Ray measurement additionally constructs the display object per position with language selection and verifies the correct identity. The CPU measurement of the video test excludes child processes. The plugins produce different intermediate results, namely 26 image descriptions and eight anchor candidates, respectively. The test settings do without artificial pauses. Details and exact reproduction are in the [comparison with the original code](Vergleich.en.md).

The test measures neither network latency nor Jellyfin permission checks, browser rendering, model inference, or the actual identity of a person. All assignments are specified in the test file. The 100 % is a consistency test for time intervals. No accuracy for real movies, unknown alternate cuts, or voice roles can be derived from it.

## Local face recognition

There are no measurements for face recognition in this document. The figures above and the storage measurement below include neither the starting of the Python worker nor face recognition, feature extraction, the resolution and embedding of multiple reference images per actor, or the optional FFmpeg sampling. They therefore demonstrate no runtime, CPU, or memory usage of this feature.

The feature is implemented and is tested in technical tests on Windows with synthetic test media. These tests demonstrate the wiring, not a recall rate on real movies, a native Ubuntu run, or a hardware-accelerated run of the FFmpeg sampling. For a robust assessment, separate measurements would be needed with and without existing trickplay images, with an empty and a warm cache, and during active playback. The following would need to be recorded: the image source actually used, window duration, CPU time and memory of the entire process tree, the number of recognized appearances, and precision and recall measured on annotated titles. The cosine score of portrait similarity is not a calibrated match probability.

## Face references (0.4.0.0)

For the reference acquisition expanded in 0.4.0.0 and the multi-reference matching, too, there are **no measurements**. The figures above do not include:

- resolving the references per title (grouping the cast by actor, loading the display credits, merging the sources),
- locating Jellyfin person images for the first time via `ILibraryManager.ConvertImageToLocal`, including the copy under `<DataPath>/smart-xray/references/`,
- hashing, atomic writing, and validation of reference images up to 8 MiB in size, queries to the `face_references` table, or the cleanup of expired TMDB references,
- the explicit TMDB reference fetch (`/person/{id}/images`, up to 6 images `h632` per person, up to 16 candidates per call, 30 s per person and 60 s per call) and its network latency,
- the worker with up to 64 reference images from up to 64 actors, the round-robin distribution, the maximum aggregation per actor, or the additional embedding time compared with a single portrait.
- the fetch rotation, cooldowns (24 h for empty/404 galleries, 1 h for incomplete downloads), top-up after partial fetches, the background run for 150-day cleanup (about every ten minutes), the provenance trail, and the finding diagnostics (a small JSON per window) added in 0.4.1.0. The diagnostics show whether reference images were usable and whether observations for confirmation were missing; they are not an accuracy measurement.

For a later measurement, window duration, CPU time and memory of the entire process tree at 1, 8, 32, and 64 reference images, the number of usable reference images per actor, the number of recognized appearances, and precision and recall on annotated titles would need to be recorded—in each case with and without a TMDB source and with cold and warm reference storage. The tests for reference management demonstrate technical properties (migration, permissions, limits, gate and self-attestation rules, invalidation), not runtime or accuracy. [Gesichter.en.md](Gesichter.en.md) · [TMDB.en.md](TMDB.en.md)

## TMDB display

For the optional TMDB display and the optional TMDB face reference source, too, this document contains no measurements. The figures above and the storage measurement include no TMDB requests, no network latency, no TMDB portraits, and no `tmdb_cache`; equally, they include neither the TMDB reference images under `references/` nor the rows of the `face_references` table. The TMDB and reference tests check the implementation with a fake HTTP handler; a load or latency test against the real TMDB API is not part of the measurements. For a later measurement, the following would need to be recorded, among other things: the number of external credits and image requests per opened title, the response times and error rates including backoff, the size of `tmdb_cache` and the portrait folder, and the additional time by which a normal worker job finishes later because of a TMDB fetch. According to the API terms, TMDB content may be stored for at most six months; the hard cache limit for display data is 180 days, and TMDB face references expire after 150 days. [TMDB.en.md](TMDB.en.md)

## SQLite with large libraries

The [measurement program](../benchmarks/Smart/Program.cs) creates the entries explicitly. In normal server operation, this happens only for requested titles. For each file, ten short cast data records are stored. The first media item and every tenth further media item receive the full timeline mentioned above. The database size applies after the connection is closed, without an active journal and without separate image files.

| Versions recorded | Timelines | SQLite | Creation per additional version | Import per additional timeline |
|---:|---:|---:|---:|---:|
| 1,500 | 151 | 5,316,608 B · 5.07 MiB | 0.429 ms · 36.4 % CPU | 1.407 ms · 66.6 % CPU |
| 10,000 | 1,001 | 35,086,336 B · 33.46 MiB | 0.433 ms · 13.6 % CPU | 1.505 ms · 36.6 % CPU |

The second stage adds 8,500 versions and 850 timelines. The import duration covers file reading, validation, creation of the time view, serialization, and the SQLite transaction for the already known title. The cache test with one million repetitions on the last title was at about 0.19 µs per call within the same process in both stages. It always queries the same point in time in the already loaded entry. For 10,000 changing positions including access to the memory cache, the result was 3.608 ms per series. Fluctuations in runtime optimization explain why individual series can come out shorter despite additional work. These figures are not API response times. A cold start with concurrent clients or a collection consisting exclusively of timelines will produce different values.

The library measurement creates only `media` and `timelines` entries; `face_windows`, `tmdb_cache`, and `face_references` are not populated. The storage requirements of stored face results, of reference metadata and images, of the TMDB cache and TMDB portraits, and the cost of querying them are not included.

Raw data for Smart X-Ray are in [Run 1](../benchmarks/Smart/run1.csv), [Run 2](../benchmarks/Smart/run2.csv), and [Run 3](../benchmarks/Smart/run3.csv). The original comparison data are in [results.csv](../benchmarks/Upstream/results.csv).

## Reproduction

In the root directory of the sources, first generate the original project and the test data as described in [Vergleich.en.md](Vergleich.en.md#reproduction-on-ubuntu). Then run the following in the same terminal using the variable `d` set there.

```bash
dotnet restore benchmarks/Smart --locked-mode
dotnet build benchmarks/Smart -c Release --no-restore
for run in 1 2 3
do
  dotnet benchmarks/Smart/bin/Release/net10.0/Smart.dll \
    "$d/data-1/movie.xray.json" "$d/smart-$run" | tee "$d/smart-$run.csv"
done
```

A native Ubuntu comparison with manually annotated, lawfully available movies and model inference enabled in the previous plugin is still pending. For this test, separately record the share of covered time, precision, recall, and false matches per alternate cut and audio track. Measure CPU and memory of the entire process tree including FFmpeg and GPU workers. Report the case without a reference as abstention.
