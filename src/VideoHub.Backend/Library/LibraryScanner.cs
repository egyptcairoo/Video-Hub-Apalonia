using System.Security.Cryptography;
using VideoHub.Core.Media;

namespace VideoHub.Backend.Library;

public sealed class LibraryScanner(SqliteLibraryStore store, FfprobeService probe, FfmpegAssetService assets, FfmpegFingerprintService fingerprints)
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    { ".mp4",".mkv",".mov",".avi",".wmv",".webm",".m4v",".mpg",".mpeg",".ts",".m2ts",".flv",".3gp",".ogv" };
    private volatile ScanStatus _status = new("idle",0,0,0,0,null);
    private CancellationTokenSource? _active;
    public ScanStatus Status => _status;

    public async Task<ScanStatus> ScanAsync(IReadOnlyList<string>? selectedPaths, CancellationToken ct)
    {
        if (_active is not null) throw new InvalidOperationException("A scan is already running.");
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _active = linked;
        var discovered=0; var indexed=0; var skipped=0; var failed=0; string? current=null;
        try
        {
            var seenPaths = new HashSet<string>(OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal);
            var folders = await store.GetFoldersAsync(linked.Token);
            if (selectedPaths is { Count: > 0 }) folders = folders.Where(f => selectedPaths.Any(p => Path.GetFullPath(p).Equals(f.Path,StringComparison.OrdinalIgnoreCase))).ToList();
            foreach (var (root,recursive) in folders)
            {
                if (!Directory.Exists(root)) { skipped++; continue; }
                var profile = await store.GetProfileAsync("folder",root,linked.Token);
                var include = profile.IncludeExtensions.Select(NormalizeExtension).Where(x => x.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var exclude = profile.ExcludeExtensions.Select(NormalizeExtension).Where(x => x.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var skippedDirectories = profile.SkipDirectories.Select(Path.GetFullPath).ToArray();
                var enumeration = new EnumerationOptions { RecurseSubdirectories=recursive, IgnoreInaccessible=true, ReturnSpecialDirectories=false, AttributesToSkip=FileAttributes.ReparsePoint };
                foreach (var path in Directory.EnumerateFiles(root,"*",enumeration))
                {
                    linked.Token.ThrowIfCancellationRequested();
                    var extension = Path.GetExtension(path);
                    if (!Extensions.Contains(extension) || (include.Count > 0 && !include.Contains(extension)) || exclude.Contains(extension)) continue;
                    var fullPath = Path.GetFullPath(path);
                    if (skippedDirectories.Any(dir => fullPath.StartsWith(dir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))) continue;
                    if (!seenPaths.Add(fullPath))
                    {
                        await store.RecordLibraryEntryDuplicateAsync(fullPath,"overlapping-scan-roots",null,linked.Token);
                        skipped++;
                        continue;
                    }
                    var extensionRule=profile.ExtensionRules.FirstOrDefault(rule=>rule.Extensions.Any(value=>NormalizeExtension(value).Equals(extension,StringComparison.OrdinalIgnoreCase)));
                    discovered++; current=path; _status=new("scanning",discovered,indexed,skipped,failed,current);
                    try
                    {
                        var fi=new FileInfo(path);
                        var quick=await QuickFingerprintAsync(path,linked.Token);
                        var existing=await store.FindByPathAsync(path,linked.Token);
                        if(existing is not null && existing.FileSizeBytes==fi.Length && existing.ModifiedAt==fi.LastWriteTimeUtc &&
                           (existing.ContentFingerprint is not null || (!profile.FingerprintsEnabled && !profile.DuplicateDetectionEnabled)))
                        { skipped++; continue; }
                        var needsFingerprint = profile.FingerprintsEnabled || profile.DuplicateDetectionEnabled;
                        var fullFingerprint = needsFingerprint ? await FullFingerprintAsync(path,linked.Token) : null;
                        var moved = needsFingerprint ? await store.FindRelocatedAsync(quick,linked.Token) : null;
                        if(moved is not null && moved.FileSizeBytes==fi.Length &&
                           !File.Exists(moved.FullPath) && Directory.Exists(Path.GetDirectoryName(moved.FullPath)) &&
                           !string.IsNullOrWhiteSpace(moved.ContentFingerprint) &&
                           string.Equals(moved.ContentFingerprint,fullFingerprint,StringComparison.OrdinalIgnoreCase))
                        {
                            var reused=moved with { FullPath=Path.GetFullPath(path), FileName=fi.Name, DirectoryPath=fi.DirectoryName, FileSizeBytes=fi.Length, ModifiedAt=fi.LastWriteTimeUtc, IndexedAt=DateTimeOffset.UtcNow };
                            await store.RelocateAsync(reused,quick,linked.Token); indexed++; continue;
                        }
                        var mustProbe = profile.MetadataEnabled || profile.ThumbnailsEnabled || profile.StoryboardsEnabled || profile.PreviewClipsEnabled || profile.FingerprintsEnabled || profile.MinimumDurationSeconds.HasValue || profile.MaximumDurationSeconds.HasValue || extensionRule is not null;
                        VideoRecord record;
                        if (mustProbe)
                        {
                            var probed=await probe.ReadAsync(path,linked.Token);
                            record=profile.MetadataEnabled ? probed : new VideoRecord { Id=probed.Id,FullPath=probed.FullPath,FileName=probed.FileName,DirectoryPath=probed.DirectoryPath,FileSizeBytes=probed.FileSizeBytes,CreatedAt=probed.CreatedAt,ModifiedAt=probed.ModifiedAt,DurationSeconds=probed.DurationSeconds,FrameRate=extensionRule is null ? null : probed.FrameRate,IndexedAt=DateTimeOffset.UtcNow };
                        }
                        else record = new VideoRecord { Id=Guid.NewGuid(), FullPath=fullPath, FileName=fi.Name, DirectoryPath=fi.DirectoryName, FileSizeBytes=fi.Length, CreatedAt=fi.CreationTimeUtc, ModifiedAt=fi.LastWriteTimeUtc, IndexedAt=DateTimeOffset.UtcNow };
                        if (profile.MinimumDurationSeconds.HasValue && (record.DurationSeconds ?? 0) < profile.MinimumDurationSeconds.Value) { skipped++; continue; }
                        if (profile.MaximumDurationSeconds.HasValue && (record.DurationSeconds ?? double.MaxValue) > profile.MaximumDurationSeconds.Value) { skipped++; continue; }
                        if (extensionRule?.MinimumDurationSeconds is double extMin && (record.DurationSeconds ?? 0)<extMin) { skipped++; continue; }
                        if (extensionRule?.MaximumDurationSeconds is double extMax && (record.DurationSeconds ?? double.MaxValue)>extMax) { skipped++; continue; }
                        if (extensionRule?.MinimumFrameRate is double fpsMin && (record.FrameRate ?? 0)<fpsMin) { skipped++; continue; }
                        if (extensionRule?.MaximumFrameRate is double fpsMax && (record.FrameRate ?? double.MaxValue)>fpsMax) { skipped++; continue; }
                        record=await assets.GenerateAsync(record,profile,linked.Token);
                        record=await fingerprints.GenerateAsync(record,profile,linked.Token);
                        await store.UpsertAsync(record with { ContentFingerprint=fullFingerprint },quick,linked.Token); indexed++;
                    }
                    catch(OperationCanceledException) { throw; }
                    catch { failed++; }
                    _status=new("scanning",discovered,indexed,skipped,failed,current);
                }
            }
            _status=new("completed",discovered,indexed,skipped,failed,null);
            return _status;
        }
        catch(OperationCanceledException) { _status=new("cancelled",discovered,indexed,skipped,failed,current); return _status; }
        finally { _active=null; }
    }

    public void Cancel() => _active?.Cancel();

    private static string NormalizeExtension(string value) => value.StartsWith('.') ? value : "." + value.Trim();

    private static async Task<string> FullFingerprintAsync(string path,CancellationToken ct)
    {
        await using var stream = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,1024*1024,FileOptions.Asynchronous|FileOptions.SequentialScan);
        using var sha = SHA256.Create();
        return Convert.ToHexString(await sha.ComputeHashAsync(stream,ct));
    }

    private static async Task<string> QuickFingerprintAsync(string path,CancellationToken ct)
    {
        const int sample=64*1024;
        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete, sample,FileOptions.Asynchronous|FileOptions.RandomAccess);
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer=new byte[sample];
        var first=await stream.ReadAsync(buffer.AsMemory(0,sample),ct); hash.AppendData(buffer,0,first);
        if(stream.Length>sample)
        {
            stream.Position=Math.Max(sample,stream.Length-sample);
            var last=await stream.ReadAsync(buffer.AsMemory(0,sample),ct); hash.AppendData(buffer,0,last);
        }
        hash.AppendData(BitConverter.GetBytes(stream.Length));
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
