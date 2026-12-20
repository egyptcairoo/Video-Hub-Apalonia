using System.Globalization;
using System.Text.Json;
using VideoHub.Core.Media;

namespace VideoHub.Backend.Library;

public sealed record LegacyImportResult(string HubName, int Imported, int MissingOnDisk, int DuplicateLibraryEntries, int RegisteredFolders, int Version);

public sealed class VhaImporter(SqliteLibraryStore store)
{
    public async Task<LegacyImportResult> ImportAsync(Stream input, CancellationToken ct)
    {
        using var document = await JsonDocument.ParseAsync(input,cancellationToken:ct);
        var root = document.RootElement;
        var version = GetInt(root,"version") ?? 2;
        var hubName = GetString(root,"hubName") ?? "Imported Video Hub";
        await store.SaveLegacyImportAsync(hubName,version,root.GetRawText(),ct);
        var roots = new Dictionary<int,string>();
        if (root.TryGetProperty("inputDirs",out var inputDirs) && inputDirs.ValueKind==JsonValueKind.Object)
        {
            foreach (var property in inputDirs.EnumerateObject())
            {
                if (!int.TryParse(property.Name,out var id)) continue;
                var path=GetString(property.Value,"path");
                if (!string.IsNullOrWhiteSpace(path)) roots[id]=path;
            }
        }
        else
        {
            var legacyRoot=GetString(root,"inputDir");
            if (!string.IsNullOrWhiteSpace(legacyRoot)) roots[0]=legacyRoot;
        }

        foreach(var folder in roots.Values.Distinct(StringComparer.OrdinalIgnoreCase))
            if(Directory.Exists(folder)) await store.AddFolderAsync(folder,true,ct);

        var imported=0; var missing=0; var duplicateEntries=0;
        var seenPaths=new HashSet<string>(OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal);
        if(root.TryGetProperty("images",out var images) && images.ValueKind==JsonValueKind.Array)
        {
            foreach(var image in images.EnumerateArray())
            {
                ct.ThrowIfCancellationRequested();
                var source=GetInt(image,"inputSource") ?? 0;
                if(!roots.TryGetValue(source,out var folder)) continue;
                var fileName=GetString(image,"fileName");
                if(string.IsNullOrWhiteSpace(fileName)) continue;
                var partial=GetString(image,"partialPath") ?? "";
                var full=Path.GetFullPath(Path.Combine(folder,partial.TrimStart(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar),fileName));
                if(!seenPaths.Add(full))
                {
                    duplicateEntries++;
                    await store.RecordLibraryEntryDuplicateAsync(full,"vha-import",image.GetRawText(),ct);
                    continue;
                }
                var exists=File.Exists(full);
                if(!exists) missing++;
                var size=GetLong(image,"fileSize") ?? (exists ? new FileInfo(full).Length : 0);
                var record=new VideoRecord {
                    Id=Guid.NewGuid(), FullPath=full, FileName=fileName, DirectoryPath=Path.GetDirectoryName(full),
                    FileSizeBytes=size, CreatedAt=UnixMilliseconds(GetLong(image,"birthtime")),
                    ModifiedAt=UnixMilliseconds(GetLong(image,"mtime")), DurationSeconds=GetDouble(image,"duration"),
                    Width=GetInt(image,"width"), Height=GetInt(image,"height"), FrameRate=GetDouble(image,"fps"),
                    BitRate=GetLong(image,"bitrate"), ContentFingerprint=null,
                    LegacyDataJson=image.GetRawText(), IndexedAt=DateTimeOffset.UtcNow
                };
                await store.UpsertAsync(record,null,ct);
                imported++;
            }
        }
        return new LegacyImportResult(hubName,imported,missing,duplicateEntries,roots.Count,version);
    }

    private static string? GetString(JsonElement e,string name) => e.TryGetProperty(name,out var v) && v.ValueKind==JsonValueKind.String ? v.GetString() : null;
    private static int? GetInt(JsonElement e,string name) => e.TryGetProperty(name,out var v) && v.TryGetInt32(out var n) ? n : null;
    private static long? GetLong(JsonElement e,string name) => e.TryGetProperty(name,out var v) && v.TryGetInt64(out var n) ? n : null;
    private static double? GetDouble(JsonElement e,string name) => e.TryGetProperty(name,out var v) && v.TryGetDouble(out var n) ? n : null;
    private static DateTimeOffset? UnixMilliseconds(long? value) => value is null || value <= 0 ? null : DateTimeOffset.FromUnixTimeMilliseconds(value.Value);
}
