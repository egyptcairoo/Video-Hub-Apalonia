namespace VideoHub.Core.Media;

public sealed record VideoRecord
{
    public required Guid Id { get; init; }
    public required string FullPath { get; set; }
    public required string FileName { get; set; }
    public string? DirectoryPath { get; set; }
    public long FileSizeBytes { get; set; }
    public DateTimeOffset? CreatedAt { get; set; }
    public DateTimeOffset? ModifiedAt { get; set; }
    public double? DurationSeconds { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public double? FrameRate { get; set; }
    public long? BitRate { get; set; }
    public string? VideoCodec { get; set; }
    public string? AudioCodec { get; set; }
    public int? AudioChannels { get; set; }
    public int? AudioSampleRate { get; set; }
    public string? ContainerFormat { get; set; }
    public string? ContentFingerprint { get; set; }
    public string? VisualFingerprintJson { get; set; }
    public string? MetadataJson { get; set; }
    public string? LegacyDataJson { get; set; }
    public string? ThumbnailPath { get; set; }
    public string? StoryboardPath { get; set; }
    public string? PreviewClipPath { get; set; }
    public DateTimeOffset IndexedAt { get; set; }
}
