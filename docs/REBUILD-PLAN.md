# Video Hub Avalonia rebuild

## Target architecture

- VideoHub.Desktop: native cross-platform Avalonia desktop UI.
- VideoHub.Backend: separate .NET service for persistence, scanning, FFprobe/FFmpeg, fingerprints, duplicate analysis, relocation and background jobs.
- VideoHub.Core: shared domain models and contracts, independent of UI and process hosting.
- SQLite: durable library database with schema migrations.
- FFmpeg / FFprobe: media extraction and preview generation.

The Angular/Electron application remains the behavioral reference. Avalonia is a full replacement, not an embedded web UI or hybrid.

## Migration rules

1. Preserve existing library data and provide import for .vha / .vha2 libraries.
2. Do not scan every drive on startup. Scan configured roots or explicit user requests only.
3. Distinguish duplicate library entries from physically duplicated files.
4. Reuse metadata, thumbnails, storyboards, clips and fingerprints when a moved or renamed file's content identity is verified.
5. Keep media processing independent of the UI; scans can pause, resume, cancel and continue while views change.
6. Make destructive cleanup opt-in, reviewable and recoverable. Never silently delete source media.

## Planned milestones

- [x] Establish Avalonia / .NET solution and project boundaries.
- [x] Initial SQLite schema and registered-folder persistence (schema evolution and .vha/.vha2 import remain).
- [x] Initial FFprobe metadata extraction and explicit folder scan endpoint (queues and granular extraction profiles remain).
- [ ] Thumbnails, storyboards, preview clips and fingerprint sampling.
- [x] Initial duplicate review: repeated library listings, exact SHA-256 groups and quick-signature candidates (safe cleanup remains).
- [x] Quick-signature relocation reuse and basic library health counters (offline-drive reconciliation remains).
- [x] Configurable metadata columns and saved layouts; advanced search and smart collections remain.
- [ ] Multi-display behavior and cross-platform packaging.
- [x] GitHub Actions build workflow added; build execution and automated tests still need verification.

## Existing feature reference

The original FinalObject / ImageElement model includes input roots, relative paths, file size, timestamps, duration, dimensions, FPS, bitrate, ratings, tags, playback history and screenshot settings. The supplied duplicates/offline-index patch adds fingerprinting, duplicate relations, drive synchronization, file operations, extraction repair, media-info display and table/library-manager workflows. These behaviors will be translated into .NET domain services rather than copied as TypeScript UI code.
