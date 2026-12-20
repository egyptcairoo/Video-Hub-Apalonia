# Video Hub — Avalonia rebuild

This branch is the native Avalonia/.NET rebuild. The original Angular/Electron app remains the reference implementation.

## Development prerequisites

- .NET 10 SDK
- FFmpeg and FFprobe installed and available on PATH (or configured in appsettings)
- Windows, macOS, or Linux desktop environment supported by Avalonia

## Run locally

Start the desktop app:

```sh
dotnet run --project src/VideoHub.Desktop/VideoHub.Desktop.csproj
```

The desktop builds and launches the backend as a separate local process automatically. If you prefer to run the backend independently, start it with `dotnet run --project src/VideoHub.Backend/VideoHub.Backend.csproj --urls http://127.0.0.1:5080`; the desktop will connect to that service.

The desktop connects to the backend at `http://127.0.0.1:5080`. To import an existing VHA2 JSON file, POST its raw bytes to `/api/import/vha` with `Content-Type: application/json`. Add only the folders you want indexed. The service does not scan all drives automatically.

The SQLite database defaults to the current user's application-data directory under `VideoHub/library.db`. Override `VideoHub:DatabasePath`, `VideoHub:FfprobePath`, and `VideoHub:FfmpegPath` with normal ASP.NET Core configuration (for example environment variables).

## Current implementation

- SQLite persistence for registered roots and indexed media.
- Explicit, recursive folder scans for common video extensions.
- VHA2 JSON import, including v2 `inputDir` upgrade and v3 `inputDirs` roots; raw hub and per-video legacy fields are retained in SQLite.
- Saved metadata-column layouts with selectable, reorderable, resizable, hideable fields.
- Duplicate review separating repeated library listings, byte-identical SHA-256 groups, and unverified quick-signature candidates.
- Basic library health counts for offline registered roots and missing files.
- Global and per-folder extraction profile editor with extension, duration and directory filters.
- FFprobe extraction of container, video, and audio stream metadata.
- Quick file signatures used to recognize likely moves/renames and retain existing metadata and asset references.
- Duplicate-candidate endpoint. Candidate groups are not deletion recommendations; verify with full content fingerprints before cleanup.
- Avalonia folder picker, scan action, indexed-video list, and selected-file full path.

## Not yet implemented

Still in progress: FFmpeg thumbnail/storyboard/preview generation, perceptual fingerprint sampling and duration-specific sample rules, safe duplicate cleanup/quarantine, richer drive/offline reconciliation, advanced search and smart collections, multi-display support, tests and cross-platform packaging. The current profile editor persists the requested settings; not every extraction toggle is wired to a media-generation job yet.
