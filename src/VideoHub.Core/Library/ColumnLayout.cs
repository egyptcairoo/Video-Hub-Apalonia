namespace VideoHub.Core.Library;

public sealed record LibraryColumn
{
    public required string Key { get; init; }
    public required string Header { get; init; }
    public double Width { get; init; } = 140;
    public int DisplayIndex { get; init; }
    public bool Visible { get; init; } = true;
}

public sealed record ColumnLayout
{
    public required string Name { get; init; }
    public List<LibraryColumn> Columns { get; init; } = [];
    public bool IsDefault { get; init; }
}

public static class LibraryColumnCatalog
{
    public static IReadOnlyList<LibraryColumn> Available { get; } =
    [
        new() { Key="FileName", Header="File name", Width=260, DisplayIndex=0 },
        new() { Key="FullPath", Header="Full path", Width=360, DisplayIndex=1 },
        new() { Key="FileSizeBytes", Header="File size", Width=110, DisplayIndex=2 },
        new() { Key="DurationSeconds", Header="Duration", Width=100, DisplayIndex=3 },
        new() { Key="Width", Header="Width", Width=80, DisplayIndex=4 },
        new() { Key="Height", Header="Height", Width=80, DisplayIndex=5 },
        new() { Key="FrameRate", Header="Frame rate", Width=100, DisplayIndex=6 },
        new() { Key="BitRate", Header="Bitrate", Width=110, DisplayIndex=7 },
        new() { Key="VideoCodec", Header="Video codec", Width=110, DisplayIndex=8 },
        new() { Key="AudioCodec", Header="Audio codec", Width=110, DisplayIndex=9 },
        new() { Key="AudioChannels", Header="Audio channels", Width=110, DisplayIndex=10 },
        new() { Key="AudioSampleRate", Header="Audio sample rate", Width=130, DisplayIndex=11 },
        new() { Key="ContainerFormat", Header="Container", Width=110, DisplayIndex=12 },
        new() { Key="DirectoryPath", Header="Folder", Width=220, DisplayIndex=13 },
        new() { Key="CreatedAt", Header="Created", Width=160, DisplayIndex=14 },
        new() { Key="ModifiedAt", Header="Modified", Width=160, DisplayIndex=15 },
        new() { Key="ContentFingerprint", Header="SHA-256", Width=220, DisplayIndex=16 },
        new() { Key="VisualFingerprintJson", Header="Visual fingerprints", Width=260, DisplayIndex=17 },
        new() { Key="MetadataJson", Header="Raw FFprobe JSON", Width=320, DisplayIndex=18 }
    ];
}
