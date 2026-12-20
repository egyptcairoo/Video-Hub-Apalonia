namespace VideoHub.Core.Scanning;

/// <summary>Persisted global or per-folder extraction and scan policy.</summary>
public sealed record ExtractionProfile
{
    public bool MetadataEnabled { get; init; } = true;
    public bool ThumbnailsEnabled { get; init; } = true;
    public bool StoryboardsEnabled { get; init; } = true;
    public bool PreviewClipsEnabled { get; init; } = true;
    public bool DuplicateDetectionEnabled { get; init; } = true;
    public bool FingerprintsEnabled { get; init; } = true;

    public int ThumbnailWidth { get; init; } = 320;
    public int ThumbnailHeight { get; init; } = 180;
    public int StoryboardWidth { get; init; } = 320;
    public int StoryboardHeight { get; init; } = 180;
    public int StoryboardFrameCount { get; init; } = 12;
    public int PreviewClipHeight { get; init; } = 240;
    public int PreviewSnippetsPerClip { get; init; } = 3;
    public int PreviewSecondsPerSnippet { get; init; } = 10;

    public int FingerprintIntervalSeconds { get; init; } = 10;
    public int MaxFingerprintSamples { get; init; } = 30;
    public List<DurationFingerprintRule> DurationFingerprintRules { get; init; } =
    [
        new() { MinimumDurationSeconds = 900, MaximumDurationSeconds = 1200, Samples = 4 },
        new() { MinimumDurationSeconds = 7200, Samples = 30 }
    ];

    public string[] IncludeExtensions { get; init; } = [];
    public string[] ExcludeExtensions { get; init; } = [];
    public double? MinimumDurationSeconds { get; init; }
    public double? MaximumDurationSeconds { get; init; }
    public string[] SkipDirectories { get; init; } = [];
    public List<ExtensionScanRule> ExtensionRules { get; init; } = [];

    public int MaxParallelWorkers { get; init; } = 2;
    public int CpuLimitPercent { get; init; } = 75;
    public int MemoryLimitMegabytes { get; init; } = 2048;
}

public sealed record DurationFingerprintRule
{
    public double MinimumDurationSeconds { get; init; }
    public double? MaximumDurationSeconds { get; init; }
    public int Samples { get; init; }
}

public sealed record ExtensionScanRule
{
    public string[] Extensions { get; init; } = [];
    public double? MinimumDurationSeconds { get; init; }
    public double? MaximumDurationSeconds { get; init; }
    public double? MinimumFrameRate { get; init; }
    public double? MaximumFrameRate { get; init; }
}
