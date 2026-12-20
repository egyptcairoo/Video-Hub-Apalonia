using Microsoft.Data.Sqlite;
using VideoHub.Core.Media;

namespace VideoHub.Backend.Library;

public sealed class SqliteLibraryStore
{
    private readonly string _connectionString;

    public SqliteLibraryStore(LibraryOptions options)
    {
        var fullPath = Path.GetFullPath(options.DatabasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = fullPath, Mode = SqliteOpenMode.ReadWriteCreate }.ToString();
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken ct)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(ct);
        return connection;
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        var cmd = db.CreateCommand();
        cmd.CommandText = """
        PRAGMA journal_mode=WAL;
        PRAGMA foreign_keys=ON;
        CREATE TABLE IF NOT EXISTS folders(
          id INTEGER PRIMARY KEY, path TEXT NOT NULL UNIQUE COLLATE NOCASE,
          include_subfolders INTEGER NOT NULL DEFAULT 1, enabled INTEGER NOT NULL DEFAULT 1,
          added_utc TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS videos(
          id TEXT PRIMARY KEY, full_path TEXT NOT NULL UNIQUE COLLATE NOCASE,
          file_name TEXT NOT NULL, directory_path TEXT, file_size_bytes INTEGER NOT NULL,
          created_utc TEXT, modified_utc TEXT, duration_seconds REAL, width INTEGER, height INTEGER,
          frame_rate REAL, bit_rate INTEGER, video_codec TEXT, audio_codec TEXT,
          audio_channels INTEGER, audio_sample_rate INTEGER, container_format TEXT,
          content_fingerprint TEXT, quick_fingerprint TEXT, visual_fingerprint_json TEXT, metadata_json TEXT, legacy_data_json TEXT,
          thumbnail_path TEXT, storyboard_path TEXT, preview_clip_path TEXT, indexed_utc TEXT NOT NULL);
        CREATE INDEX IF NOT EXISTS ix_videos_quick_fingerprint ON videos(quick_fingerprint);
        CREATE INDEX IF NOT EXISTS ix_videos_content_fingerprint ON videos(content_fingerprint);
        CREATE INDEX IF NOT EXISTS ix_videos_directory ON videos(directory_path);
        CREATE TABLE IF NOT EXISTS extraction_profiles(
          scope TEXT NOT NULL, scope_path TEXT NOT NULL DEFAULT '', settings_json TEXT NOT NULL,
          updated_utc TEXT NOT NULL, PRIMARY KEY(scope,scope_path));
        CREATE TABLE IF NOT EXISTS column_layouts(
          id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE, columns_json TEXT NOT NULL,
          is_default INTEGER NOT NULL DEFAULT 0, updated_utc TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS legacy_imports(
          id INTEGER PRIMARY KEY, hub_name TEXT NOT NULL, source_version INTEGER NOT NULL,
          source_json TEXT NOT NULL, imported_utc TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS library_entry_duplicates(
          id INTEGER PRIMARY KEY, full_path TEXT NOT NULL, source TEXT NOT NULL,
          detail_json TEXT, recorded_utc TEXT NOT NULL);
        """;
        await cmd.ExecuteNonQueryAsync(ct);
        await EnsureColumnAsync(db, "videos", "legacy_data_json", "TEXT", ct);
        await EnsureColumnAsync(db, "videos", "visual_fingerprint_json", "TEXT", ct);
    }

    private static async Task EnsureColumnAsync(SqliteConnection db, string table, string column, string type, CancellationToken ct)
    {
        var check = db.CreateCommand(); check.CommandText = $"PRAGMA table_info({table})";
        await using var reader = await check.ExecuteReaderAsync(ct);
        var exists = false;
        while (await reader.ReadAsync(ct)) if (reader.GetString(1).Equals(column,StringComparison.OrdinalIgnoreCase)) exists = true;
        await reader.CloseAsync();
        if (!exists) { var alter = db.CreateCommand(); alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {type}"; await alter.ExecuteNonQueryAsync(ct); }
    }

    public async Task AddFolderAsync(string path, bool includeSubfolders, CancellationToken ct)
    {
        var full = Path.GetFullPath(path);
        await using var db = await OpenAsync(ct);
        var cmd = db.CreateCommand();
        cmd.CommandText = """
        INSERT INTO folders(path, include_subfolders, enabled, added_utc)
        VALUES($path,$recursive,1,$now)
        ON CONFLICT(path) DO UPDATE SET include_subfolders=excluded.include_subfolders, enabled=1;
        """;
        cmd.Parameters.AddWithValue("$path", full);
        cmd.Parameters.AddWithValue("$recursive", includeSubfolders ? 1 : 0);
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<List<(string Path, bool Recursive)>> GetFoldersAsync(CancellationToken ct)
    {
        var result = new List<(string, bool)>();
        await using var db = await OpenAsync(ct);
        var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT path, include_subfolders FROM folders WHERE enabled=1 ORDER BY path";
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) result.Add((reader.GetString(0), reader.GetInt32(1) != 0));
        return result;
    }

    public async Task<VideoRecord?> FindByPathAsync(string path, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT id, full_path, file_name, directory_path, file_size_bytes, modified_utc, content_fingerprint, metadata_json, thumbnail_path, storyboard_path, preview_clip_path FROM videos WHERE full_path=$path COLLATE NOCASE";
        cmd.Parameters.AddWithValue("$path", Path.GetFullPath(path));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new VideoRecord { Id = Guid.Parse(r.GetString(0)), FullPath = r.GetString(1), FileName = r.GetString(2),
            DirectoryPath = r.IsDBNull(3) ? null : r.GetString(3), FileSizeBytes = r.GetInt64(4),
            ModifiedAt = r.IsDBNull(5) ? null : DateTimeOffset.Parse(r.GetString(5)),
            ContentFingerprint = r.IsDBNull(6) ? null : r.GetString(6), MetadataJson = r.IsDBNull(7) ? null : r.GetString(7),
            ThumbnailPath = r.IsDBNull(8) ? null : r.GetString(8), StoryboardPath = r.IsDBNull(9) ? null : r.GetString(9),
            PreviewClipPath = r.IsDBNull(10) ? null : r.GetString(10), IndexedAt = DateTimeOffset.UtcNow };
    }

    public async Task<VideoRecord?> FindRelocatedAsync(string quickFingerprint, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT id,full_path,file_name,directory_path,file_size_bytes,modified_utc,content_fingerprint,metadata_json,thumbnail_path,storyboard_path,preview_clip_path FROM videos WHERE quick_fingerprint=$fp LIMIT 1";
        cmd.Parameters.AddWithValue("$fp", quickFingerprint);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new VideoRecord { Id = Guid.Parse(r.GetString(0)), FullPath = r.GetString(1), FileName = r.GetString(2),
            DirectoryPath = r.IsDBNull(3) ? null : r.GetString(3), FileSizeBytes = r.GetInt64(4),
            ModifiedAt = r.IsDBNull(5) ? null : DateTimeOffset.Parse(r.GetString(5)),
            ContentFingerprint = r.IsDBNull(6) ? null : r.GetString(6), MetadataJson = r.IsDBNull(7) ? null : r.GetString(7),
            ThumbnailPath = r.IsDBNull(8) ? null : r.GetString(8), StoryboardPath = r.IsDBNull(9) ? null : r.GetString(9),
            PreviewClipPath = r.IsDBNull(10) ? null : r.GetString(10),
            IndexedAt = DateTimeOffset.UtcNow };
    }


    public async Task RelocateAsync(VideoRecord v, string quickFingerprint, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var cmd = db.CreateCommand();
        cmd.CommandText = "UPDATE videos SET full_path=$path,file_name=$name,directory_path=$dir,file_size_bytes=$size,modified_utc=$modified,quick_fingerprint=$quick,indexed_utc=$indexed WHERE id=$id";
        cmd.Parameters.AddWithValue("$path",v.FullPath); cmd.Parameters.AddWithValue("$name",v.FileName);
        cmd.Parameters.AddWithValue("$dir",v.DirectoryPath ?? (object)DBNull.Value); cmd.Parameters.AddWithValue("$size",v.FileSizeBytes);
        cmd.Parameters.AddWithValue("$modified",v.ModifiedAt?.ToString("O") ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$quick",quickFingerprint); cmd.Parameters.AddWithValue("$indexed",DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$id",v.Id.ToString());
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<object> GetExactDuplicatesAsync(CancellationToken ct)
    {
        var groups = new List<object>();
        await using var db = await OpenAsync(ct);
        var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT content_fingerprint,COUNT(*),GROUP_CONCAT(full_path,char(10)) FROM videos WHERE content_fingerprint IS NOT NULL GROUP BY content_fingerprint HAVING COUNT(*)>1 ORDER BY COUNT(*) DESC";
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while(await r.ReadAsync(ct))
            groups.Add(new { sha256=r.GetString(0), count=r.GetInt32(1), paths=r.GetString(2).Split((char)10), relation="byte-identical" });
        return groups;
    }

    public async Task<object> GetDuplicateCandidatesAsync(CancellationToken ct)
    {
        var groups = new List<object>();
        await using var db = await OpenAsync(ct);
        var cmd = db.CreateCommand();
        cmd.CommandText = """
        SELECT quick_fingerprint, COUNT(*), GROUP_CONCAT(full_path, char(10))
        FROM videos WHERE quick_fingerprint IS NOT NULL
        GROUP BY quick_fingerprint HAVING COUNT(*) > 1 ORDER BY COUNT(*) DESC
        """;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while(await r.ReadAsync(ct))
            groups.Add(new { signature=r.GetString(0), count=r.GetInt32(1), candidatePaths=r.GetString(2).Split('\n'), confidence="candidate-only", note="Confirm with a full content hash or media fingerprint before deleting anything." });
        return groups;
    }

    public async Task UpsertAsync(VideoRecord v, string? quickFingerprint, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var cmd = db.CreateCommand();
        cmd.CommandText = """
        INSERT INTO videos(id,full_path,file_name,directory_path,file_size_bytes,created_utc,modified_utc,duration_seconds,width,height,frame_rate,bit_rate,video_codec,audio_codec,audio_channels,audio_sample_rate,container_format,content_fingerprint,quick_fingerprint,visual_fingerprint_json,metadata_json,legacy_data_json,thumbnail_path,storyboard_path,preview_clip_path,indexed_utc)
        VALUES($id,$path,$name,$dir,$size,$created,$modified,$duration,$width,$height,$fps,$bitrate,$vcodec,$acodec,$channels,$sample,$format,$fingerprint,$quick,$visual,$json,$legacy,$thumb,$story,$clip,$indexed)
        ON CONFLICT(full_path) DO UPDATE SET file_name=excluded.file_name,directory_path=excluded.directory_path,file_size_bytes=excluded.file_size_bytes,created_utc=excluded.created_utc,modified_utc=excluded.modified_utc,duration_seconds=excluded.duration_seconds,width=excluded.width,height=excluded.height,frame_rate=excluded.frame_rate,bit_rate=excluded.bit_rate,video_codec=excluded.video_codec,audio_codec=excluded.audio_codec,audio_channels=excluded.audio_channels,audio_sample_rate=excluded.audio_sample_rate,container_format=excluded.container_format,content_fingerprint=excluded.content_fingerprint,quick_fingerprint=excluded.quick_fingerprint,visual_fingerprint_json=COALESCE(excluded.visual_fingerprint_json,videos.visual_fingerprint_json),metadata_json=excluded.metadata_json,legacy_data_json=COALESCE(excluded.legacy_data_json,videos.legacy_data_json),thumbnail_path=COALESCE(excluded.thumbnail_path,videos.thumbnail_path),storyboard_path=COALESCE(excluded.storyboard_path,videos.storyboard_path),preview_clip_path=COALESCE(excluded.preview_clip_path,videos.preview_clip_path),indexed_utc=excluded.indexed_utc;
        """;
        void P(string key, object? value) => cmd.Parameters.AddWithValue(key, value ?? DBNull.Value);
        P("$id",v.Id.ToString()); P("$path",v.FullPath); P("$name",v.FileName); P("$dir",v.DirectoryPath); P("$size",v.FileSizeBytes);
        P("$created",v.CreatedAt?.ToString("O")); P("$modified",v.ModifiedAt?.ToString("O")); P("$duration",v.DurationSeconds);
        P("$width",v.Width); P("$height",v.Height); P("$fps",v.FrameRate); P("$bitrate",v.BitRate); P("$vcodec",v.VideoCodec);
        P("$acodec",v.AudioCodec); P("$channels",v.AudioChannels); P("$sample",v.AudioSampleRate); P("$format",v.ContainerFormat);
        P("$fingerprint",v.ContentFingerprint); P("$quick",quickFingerprint); P("$visual",v.VisualFingerprintJson); P("$json",v.MetadataJson); P("$legacy",v.LegacyDataJson); P("$thumb",v.ThumbnailPath);
        P("$story",v.StoryboardPath); P("$clip",v.PreviewClipPath); P("$indexed",DateTimeOffset.UtcNow.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task RecordLibraryEntryDuplicateAsync(string fullPath, string source, string? detailJson, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var cmd = db.CreateCommand();
        cmd.CommandText = "INSERT INTO library_entry_duplicates(full_path,source,detail_json,recorded_utc) VALUES($path,$source,$detail,$now)";
        cmd.Parameters.AddWithValue("$path",fullPath); cmd.Parameters.AddWithValue("$source",source);
        cmd.Parameters.AddWithValue("$detail",detailJson ?? (object)DBNull.Value); cmd.Parameters.AddWithValue("$now",DateTimeOffset.UtcNow.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<object> GetLibraryEntryDuplicatesAsync(CancellationToken ct)
    {
        var groups=new List<object>();
        await using var db=await OpenAsync(ct);
        var cmd=db.CreateCommand(); cmd.CommandText="SELECT full_path,COUNT(*),GROUP_CONCAT(source,',') FROM library_entry_duplicates GROUP BY full_path ORDER BY COUNT(*) DESC";
        await using var r=await cmd.ExecuteReaderAsync(ct);
        while(await r.ReadAsync(ct)) groups.Add(new { fullPath=r.GetString(0), repeatedListings=r.GetInt32(1)+1, sources=r.GetString(2).Split(',') });
        return groups;
    }

    public async Task<List<VideoHub.Core.Library.ColumnLayout>> GetColumnLayoutsAsync(CancellationToken ct)
    {
        var layouts=new List<VideoHub.Core.Library.ColumnLayout>();
        await using var db=await OpenAsync(ct);
        var cmd=db.CreateCommand(); cmd.CommandText="SELECT name,columns_json,is_default FROM column_layouts ORDER BY name COLLATE NOCASE";
        await using var r=await cmd.ExecuteReaderAsync(ct);
        while(await r.ReadAsync(ct))
        {
            var columns=System.Text.Json.JsonSerializer.Deserialize<List<VideoHub.Core.Library.LibraryColumn>>(r.GetString(1)) ?? [];
            layouts.Add(new VideoHub.Core.Library.ColumnLayout { Name=r.GetString(0), Columns=columns, IsDefault=r.GetInt32(2)!=0 });
        }
        return layouts;
    }

    public async Task SaveColumnLayoutAsync(VideoHub.Core.Library.ColumnLayout layout,CancellationToken ct)
    {
        var json=System.Text.Json.JsonSerializer.Serialize(layout.Columns);
        await using var db=await OpenAsync(ct);
        await using var transaction=db.BeginTransaction();
        if(layout.IsDefault)
        {
            var clear=db.CreateCommand(); clear.Transaction=transaction;
            clear.CommandText="UPDATE column_layouts SET is_default=0";
            await clear.ExecuteNonQueryAsync(ct);
        }
        var cmd=db.CreateCommand(); cmd.Transaction=transaction;
        cmd.CommandText="INSERT INTO column_layouts(name,columns_json,is_default,updated_utc) VALUES($name,$columns,$default,$now) ON CONFLICT(name) DO UPDATE SET columns_json=excluded.columns_json,is_default=excluded.is_default,updated_utc=excluded.updated_utc";
        cmd.Parameters.AddWithValue("$name",layout.Name); cmd.Parameters.AddWithValue("$columns",json);
        cmd.Parameters.AddWithValue("$default",layout.IsDefault?1:0); cmd.Parameters.AddWithValue("$now",DateTimeOffset.UtcNow.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task DeleteColumnLayoutAsync(string name,CancellationToken ct)
    {
        await using var db=await OpenAsync(ct); var cmd=db.CreateCommand();
        cmd.CommandText="DELETE FROM column_layouts WHERE name=$name"; cmd.Parameters.AddWithValue("$name",name);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task SaveLegacyImportAsync(string hubName, int version, string sourceJson, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var cmd = db.CreateCommand();
        cmd.CommandText = "INSERT INTO legacy_imports(hub_name,source_version,source_json,imported_utc) VALUES($name,$version,$json,$now)";
        cmd.Parameters.AddWithValue("$name",hubName); cmd.Parameters.AddWithValue("$version",version);
        cmd.Parameters.AddWithValue("$json",sourceJson); cmd.Parameters.AddWithValue("$now",DateTimeOffset.UtcNow.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<VideoHub.Core.Scanning.ExtractionProfile> GetProfileAsync(string scope, string scopePath, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT settings_json FROM extraction_profiles WHERE scope=$scope AND scope_path=$path";
        cmd.Parameters.AddWithValue("$scope",scope); cmd.Parameters.AddWithValue("$path",scopePath);
        var json = await cmd.ExecuteScalarAsync(ct) as string;
        if (json is not null)
            return System.Text.Json.JsonSerializer.Deserialize<VideoHub.Core.Scanning.ExtractionProfile>(json) ?? new();
        if (scope == "folder")
            return await GetProfileAsync("global","",ct);
        return new VideoHub.Core.Scanning.ExtractionProfile();
    }

    public async Task SaveProfileAsync(string scope, string scopePath, VideoHub.Core.Scanning.ExtractionProfile profile, CancellationToken ct)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(profile);
        await using var db = await OpenAsync(ct);
        var cmd = db.CreateCommand();
        cmd.CommandText = """
        INSERT INTO extraction_profiles(scope,scope_path,settings_json,updated_utc) VALUES($scope,$path,$json,$now)
        ON CONFLICT(scope,scope_path) DO UPDATE SET settings_json=excluded.settings_json,updated_utc=excluded.updated_utc
        """;
        cmd.Parameters.AddWithValue("$scope",scope); cmd.Parameters.AddWithValue("$path",scopePath);
        cmd.Parameters.AddWithValue("$json",json); cmd.Parameters.AddWithValue("$now",DateTimeOffset.UtcNow.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task DisableFolderAsync(string path,CancellationToken ct)
    {
        await using var db=await OpenAsync(ct); var cmd=db.CreateCommand();
        cmd.CommandText="UPDATE folders SET enabled=0 WHERE path=$path COLLATE NOCASE";
        cmd.Parameters.AddWithValue("$path",Path.GetFullPath(path));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<object> GetHealthAsync(CancellationToken ct)
    {
        long indexed,registered,signatures,exactGroups,entryRepeats;
        await using (var db = await OpenAsync(ct))
        {
            var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT (SELECT COUNT(*) FROM videos),(SELECT COUNT(*) FROM folders WHERE enabled=1),(SELECT COUNT(DISTINCT quick_fingerprint) FROM videos WHERE quick_fingerprint IS NOT NULL),(SELECT COUNT(*) FROM (SELECT content_fingerprint FROM videos WHERE content_fingerprint IS NOT NULL GROUP BY content_fingerprint HAVING COUNT(*)>1)),(SELECT COUNT(DISTINCT full_path) FROM library_entry_duplicates)";
            await using var r = await cmd.ExecuteReaderAsync(ct); await r.ReadAsync(ct);
            indexed=r.GetInt64(0); registered=r.GetInt64(1); signatures=r.GetInt64(2); exactGroups=r.GetInt64(3); entryRepeats=r.GetInt64(4);
        }
        var roots=await GetFoldersAsync(ct);
        var offlineRoots=roots.Where(x=>!Directory.Exists(x.Path)).Select(x=>Path.GetFullPath(x.Path)).ToArray();
        var missing=0; var offlineCount=0;
        await using (var db=await OpenAsync(ct))
        {
            var cmd=db.CreateCommand(); cmd.CommandText="SELECT full_path FROM videos";
            await using var r=await cmd.ExecuteReaderAsync(ct);
            while(await r.ReadAsync(ct))
            {
                var path=r.GetString(0);
                if(offlineRoots.Any(root=>path.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))) { offlineCount++; continue; }
                if(!File.Exists(path)) missing++;
            }
        }
        return new { indexedVideos=indexed, registeredFolders=registered, offlineFolders=offlineRoots.Length,
            missingFiles=missing, videosOnOfflineFolders=offlineCount, distinctQuickFingerprints=signatures,
            exactDuplicateGroups=exactGroups, repeatedLibraryEntryPaths=entryRepeats };
    }

    public async Task<List<VideoRecord>> ListVideosAsync(CancellationToken ct)
    {
        var list = new List<VideoRecord>();
        await using var db = await OpenAsync(ct);
        var cmd = db.CreateCommand(); cmd.CommandText = "SELECT id,full_path,file_name,directory_path,file_size_bytes,duration_seconds,width,height,frame_rate,bit_rate,video_codec,audio_codec,audio_channels,audio_sample_rate,container_format,metadata_json,thumbnail_path,storyboard_path,preview_clip_path,indexed_utc,content_fingerprint,visual_fingerprint_json FROM videos ORDER BY file_name COLLATE NOCASE";
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            string? S(int i) => r.IsDBNull(i) ? null : r.GetString(i);
            long? L(int i) => r.IsDBNull(i) ? null : r.GetInt64(i);
            int? I(int i) => r.IsDBNull(i) ? null : r.GetInt32(i);
            double? D(int i) => r.IsDBNull(i) ? null : r.GetDouble(i);
            list.Add(new VideoRecord { Id=Guid.Parse(r.GetString(0)), FullPath=r.GetString(1), FileName=r.GetString(2), DirectoryPath=S(3), FileSizeBytes=r.GetInt64(4), DurationSeconds=D(5), Width=I(6), Height=I(7), FrameRate=D(8), BitRate=L(9), VideoCodec=S(10), AudioCodec=S(11), AudioChannels=I(12), AudioSampleRate=I(13), ContainerFormat=S(14), MetadataJson=S(15), ThumbnailPath=S(16), StoryboardPath=S(17), PreviewClipPath=S(18), IndexedAt=DateTimeOffset.Parse(r.GetString(19)), ContentFingerprint=S(20), VisualFingerprintJson=S(21) });
        }
        return list;
    }
}
