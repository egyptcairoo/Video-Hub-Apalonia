namespace VideoHub.Backend.Library;

public sealed class LibraryOptions
{
    public string DatabasePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VideoHub", "library.db");
    public string FfprobePath { get; set; } = "ffprobe";
    public string FfmpegPath { get; set; } = "ffmpeg";
    public string AssetDirectory { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoHub", "assets");
}

public sealed record AddFolderRequest(string Path, bool IncludeSubfolders = true);
public sealed record ScanRequest(IReadOnlyList<string>? FolderPaths = null);
public sealed record ScanStatus(string State, int Discovered, int Indexed, int Skipped, int Failed, string? CurrentPath);
