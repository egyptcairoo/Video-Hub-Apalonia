using VideoHub.Backend.Library;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();
builder.Services.Configure<LibraryOptions>(builder.Configuration.GetSection("VideoHub"));
var options = builder.Configuration.GetSection("VideoHub").Get<LibraryOptions>() ?? new LibraryOptions();
builder.Services.AddSingleton(options);
builder.Services.AddSingleton<SqliteLibraryStore>();
builder.Services.AddSingleton<FfprobeService>();
builder.Services.AddSingleton<FfmpegAssetService>();
builder.Services.AddSingleton<FfmpegFingerprintService>();
builder.Services.AddSingleton<LibraryScanner>();
builder.Services.AddSingleton<VhaImporter>();

var app = builder.Build();
app.UseExceptionHandler();
var store = app.Services.GetRequiredService<SqliteLibraryStore>();
await store.InitializeAsync();

app.MapGet("/api/health", async (SqliteLibraryStore library, CancellationToken ct) =>
    Results.Ok(new { service="VideoHub.Backend", status="ok", library=await library.GetHealthAsync(ct) }));
app.MapGet("/api/folders", async (SqliteLibraryStore library, CancellationToken ct) =>
    Results.Ok((await library.GetFoldersAsync(ct)).Select(f => new { path=f.Path, includeSubfolders=f.Recursive })));
app.MapDelete("/api/folders", async (string path, SqliteLibraryStore library, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(path)) return Results.BadRequest(new { error="Folder path is required." });
    await library.DisableFolderAsync(path,ct);
    return Results.NoContent();
});
app.MapPost("/api/folders", async (AddFolderRequest request, SqliteLibraryStore library, CancellationToken ct) =>
{
    if (!Directory.Exists(request.Path)) return Results.BadRequest(new { error="Folder does not exist." });
    await library.AddFolderAsync(request.Path,request.IncludeSubfolders,ct);
    return Results.Ok(new { path=Path.GetFullPath(request.Path), added=true });
});
app.MapGet("/api/duplicates/candidates", async (SqliteLibraryStore library, CancellationToken ct) => Results.Ok(await library.GetDuplicateCandidatesAsync(ct)));
app.MapGet("/api/duplicates/exact", async (SqliteLibraryStore library, CancellationToken ct) => Results.Ok(await library.GetExactDuplicatesAsync(ct)));
app.MapGet("/api/duplicates/library-entries", async (SqliteLibraryStore library, CancellationToken ct) => Results.Ok(await library.GetLibraryEntryDuplicatesAsync(ct)));
app.MapPost("/api/import/vha", async (HttpRequest request, VhaImporter importer, CancellationToken ct) =>
{
    if (request.ContentLength == 0) return Results.BadRequest(new { error="The selected VHA file is empty." });
    return Results.Ok(await importer.ImportAsync(request.Body,ct));
});
app.MapGet("/api/columns/available", () => Results.Ok(VideoHub.Core.Library.LibraryColumnCatalog.Available));
app.MapGet("/api/columns/layouts", async (SqliteLibraryStore library, CancellationToken ct) => Results.Ok(await library.GetColumnLayoutsAsync(ct)));
app.MapPut("/api/columns/layouts", async (VideoHub.Core.Library.ColumnLayout layout, SqliteLibraryStore library, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(layout.Name)) return Results.BadRequest(new { error="Layout name is required." });
    await library.SaveColumnLayoutAsync(layout,ct);
    return Results.Ok(layout);
});
app.MapDelete("/api/columns/layouts/{name}", async (string name, SqliteLibraryStore library, CancellationToken ct) =>
{
    await library.DeleteColumnLayoutAsync(name,ct);
    return Results.NoContent();
});
app.MapGet("/api/settings/global", async (SqliteLibraryStore library, CancellationToken ct) => Results.Ok(await library.GetProfileAsync("global","",ct)));
app.MapPut("/api/settings/global", async (VideoHub.Core.Scanning.ExtractionProfile profile, SqliteLibraryStore library, CancellationToken ct) =>
{
    await library.SaveProfileAsync("global","",profile,ct);
    return Results.Ok(profile);
});
app.MapGet("/api/settings/folder", async (string path, SqliteLibraryStore library, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(path)) return Results.BadRequest(new { error="Folder path is required." });
    return Results.Ok(await library.GetProfileAsync("folder",Path.GetFullPath(path),ct));
});
app.MapPut("/api/settings/folder", async (string path, VideoHub.Core.Scanning.ExtractionProfile profile, SqliteLibraryStore library, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(path)) return Results.BadRequest(new { error="Folder path is required." });
    await library.SaveProfileAsync("folder",Path.GetFullPath(path),profile,ct);
    return Results.Ok(profile);
});
app.MapGet("/api/videos", async (SqliteLibraryStore library, CancellationToken ct) =>
    Results.Ok(await library.ListVideosAsync(ct)));
app.MapPost("/api/scan", async (ScanRequest request, LibraryScanner scanner, CancellationToken ct) =>
    Results.Ok(await scanner.ScanAsync(request.FolderPaths,ct)));
app.MapGet("/api/scan/status", (LibraryScanner scanner) => Results.Ok(scanner.Status));
app.MapPost("/api/scan/cancel", (LibraryScanner scanner) => { scanner.Cancel(); return Results.Accepted(); });
app.MapGet("/api", () => Results.Ok(new { name="Video Hub Backend", apiVersion=1, features=new[] { "sqlite-library","explicit-folder-scan","ffprobe-metadata","relocation-reuse" } }));
app.Run();
