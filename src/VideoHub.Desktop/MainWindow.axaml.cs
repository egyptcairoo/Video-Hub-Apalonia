using System.Collections.ObjectModel;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using VideoHub.Core.Library;
using Avalonia.Platform.Storage;

namespace VideoHub.Desktop;

public sealed partial class MainWindow : Window
{
    private static readonly HttpClient Api = new() { BaseAddress = new Uri("http://127.0.0.1:5080/") };
    private readonly ObservableCollection<VideoRow> _videos = new();
    private double _rowHeight=34;

    public MainWindow()
    {
        InitializeComponent();
        VideoGrid.ItemsSource = _videos;
        _ = CheckBackendAsync();
    }

    private async Task CheckBackendAsync()
    {
        try
        {
            HttpResponseMessage? response = null;
            for (var attempt=0;attempt<20;attempt++)
            {
                try { response = await Api.GetAsync("api/health"); break; }
                catch when (attempt<19) { await Task.Delay(500); }
            }
            if (response is null) throw new HttpRequestException("Backend service did not start.");
            using (response)
            {
                BackendStatus.Text = response.IsSuccessStatusCode ? "Backend: connected" : "Backend: error";
                BackendStatus.Foreground = response.IsSuccessStatusCode
                    ? Avalonia.Media.Brushes.LightGreen : Avalonia.Media.Brushes.OrangeRed;
                if (response.IsSuccessStatusCode) { await LoadColumnsAsync(); await RefreshVideosAsync(); }
            }
        }
        catch
        {
            BackendStatus.Text = "Backend: offline — start VideoHub.Backend on port 5080";
            BackendStatus.Foreground = Avalonia.Media.Brushes.Orange;
        }
    }

    private async void OnAddFolderClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Add a video folder to the library",
            AllowMultiple = false
        });
        var path = folders.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            using var response = await Api.PostAsJsonAsync("api/folders", new { path, includeSubfolders = true });
            response.EnsureSuccessStatusCode();
            ScanStatusText.Text = $"Registered folder: {path}";
            await RefreshVideosAsync();
        }
        catch (Exception ex) { ScanStatusText.Text = "Could not add folder: " + ex.Message; }
    }

    private async void OnImportVhaClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import an existing Video Hub library",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Video Hub library") { Patterns = ["*.vha2", "*.vha"] }]
        });
        var file = files.FirstOrDefault();
        if (file is null) return;
        try
        {
            await using var stream = await file.OpenReadAsync();
            using var content = new StreamContent(stream);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var response = await Api.PostAsync("api/import/vha",content);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<ImportResult>();
            ScanStatusText.Text = result is null ? "VHA library imported." :
                $"Imported {result.Imported} entries from {result.HubName}; {result.MissingOnDisk} missing/offline, {result.DuplicateLibraryEntries} repeated library listings consolidated.";
            await RefreshVideosAsync();
        }
        catch (Exception ex) { ScanStatusText.Text = "Import failed: " + ex.Message; }
    }

    private async void OnScanClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            ScanStatusText.Text = "Scanning registered folders…";
            using var response = await Api.PostAsJsonAsync("api/scan", new { folderPaths = (string[]?)null });
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<ScanResult>();
            ScanStatusText.Text = result is null ? "Scan finished." :
                $"Scan {result.State}: {result.Indexed} indexed, {result.Skipped} skipped, {result.Failed} failed.";
            await RefreshVideosAsync();
        }
        catch (Exception ex) { ScanStatusText.Text = "Scan failed: " + ex.Message; }
    }

    private async void OnSettingsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var window = new SettingsWindow();
        await window.LoadAsync();
        await window.ShowDialog(this);
    }

    private async void OnRefreshClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => await RefreshVideosAsync();

    private async Task RefreshVideosAsync()
    {
        try
        {
            var rows = await Api.GetFromJsonAsync<List<VideoRow>>("api/videos");
            _videos.Clear();
            foreach (var row in rows ?? []) _videos.Add(row);
            VideoGrid.ItemsSource=_videos;
            await LoadColumnsAsync();
            ViewHeaderText.Text="Your video library";
            ViewSummaryText.Text=$"{_videos.Count} indexed videos";
            ScanStatusText.Text = $"{_videos.Count} videos in the indexed library.";
        }
        catch (Exception ex) { ScanStatusText.Text = "Library unavailable: " + ex.Message; }
    }

    private void OnOpenSecondDisplayClick(object? sender,Avalonia.Interactivity.RoutedEventArgs e)
    {
        var target=Screens.All.FirstOrDefault(screen=>!screen.IsPrimary);
        if(target is null) { ScanStatusText.Text="No second display is currently available."; return; }
        var window=new MainWindow
        {
            WindowStartupLocation=WindowStartupLocation.Manual,
            Position=new PixelPoint(target.WorkingArea.X,target.WorkingArea.Y),
            Width=target.WorkingArea.Width/target.Scaling,
            Height=target.WorkingArea.Height/target.Scaling
        };
        window.Show();
    }

    private async void OnAllVideosClick(object? sender,Avalonia.Interactivity.RoutedEventArgs e) => await RefreshVideosAsync();

    private async void OnFoldersClick(object? sender,Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            var folders=await Api.GetFromJsonAsync<List<FolderRow>>("api/folders") ?? [];
            VideoGrid.ItemsSource=folders;
            SetColumns(("Path","Registered folder",440),("IncludeSubfolders","Include subfolders",150));
            ViewHeaderText.Text="Registered folders"; ViewSummaryText.Text=$"{folders.Count} folder roots — only these are scanned";
        }
        catch(Exception ex) { ScanStatusText.Text="Could not load folders: "+ex.Message; }
    }

    private async void OnRemoveFolderClick(object? sender,Avalonia.Interactivity.RoutedEventArgs e)
    {
        if(VideoGrid.SelectedItem is not FolderRow folder) { ScanStatusText.Text="Select a folder in the Folders view first."; return; }
        try
        {
            using var response=await Api.DeleteAsync("api/folders?path="+Uri.EscapeDataString(folder.Path));
            response.EnsureSuccessStatusCode();
            await OnReloadFoldersAsync();
            ScanStatusText.Text="Folder removed from scan roots. Indexed video entries were retained.";
        }
        catch(Exception ex) { ScanStatusText.Text="Could not remove folder: "+ex.Message; }
    }

    private async Task OnReloadFoldersAsync()
    {
        var folders=await Api.GetFromJsonAsync<List<FolderRow>>("api/folders") ?? [];
        VideoGrid.ItemsSource=folders;
    }

    private async void OnDuplicatesClick(object? sender,Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            var exact=await Api.GetFromJsonAsync<List<ExactDuplicateGroup>>("api/duplicates/exact") ?? [];
            var repeated=await Api.GetFromJsonAsync<List<RepeatedEntryGroup>>("api/duplicates/library-entries") ?? [];
            var candidates=await Api.GetFromJsonAsync<List<CandidateGroup>>("api/duplicates/candidates") ?? [];
            var rows=new List<DuplicateRow>();
            rows.AddRange(exact.Select(g=>new DuplicateRow { Kind="Byte-identical files",Count=g.Count,Details=string.Join(Environment.NewLine,g.Paths) }));
            rows.AddRange(repeated.Select(g=>new DuplicateRow { Kind="Repeated library listing",Count=g.RepeatedListings,Details=g.FullPath+" | sources: "+string.Join(", ",g.Sources) }));
            rows.AddRange(candidates.Select(g=>new DuplicateRow { Kind="Quick-signature candidate (verify)",Count=g.Count,Details=string.Join(Environment.NewLine,g.CandidatePaths) }));
            VideoGrid.ItemsSource=rows;
            SetColumns(("Kind","Duplicate type",220),("Count","Entries",90),("Details","Files / paths",600));
            ViewHeaderText.Text="Duplicate review";
            ViewSummaryText.Text=$"{exact.Count} exact groups, {repeated.Count} repeated-listing groups, {candidates.Count} quick-signature candidate groups. Nothing is deleted automatically.";
        }
        catch(Exception ex) { ScanStatusText.Text="Could not load duplicate report: "+ex.Message; }
    }

    private async void OnHealthClick(object? sender,Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            using var response=await Api.GetAsync("api/health"); response.EnsureSuccessStatusCode();
            using var json=await response.Content.ReadAsStreamAsync();
            using var doc=await System.Text.Json.JsonDocument.ParseAsync(json);
            var library=doc.RootElement.GetProperty("library");
            var rows=new List<HealthRow>();
            foreach(var property in library.EnumerateObject()) rows.Add(new HealthRow { Metric=property.Name,Value=property.Value.ToString() });
            VideoGrid.ItemsSource=rows;
            SetColumns(("Metric","Library health metric",260),("Value","Value",220));
            ViewHeaderText.Text="Library health"; ViewSummaryText.Text="Indexed library counts and database summary";
        }
        catch(Exception ex) { ScanStatusText.Text="Could not load library health: "+ex.Message; }
    }

    private void SetColumns(params (string Key,string Header,double Width)[] columns)
    {
        VideoGrid.Columns.Clear();
        foreach(var column in columns)
            VideoGrid.Columns.Add(new DataGridTextColumn { Header=column.Header,Binding=new Binding(column.Key),Width=new DataGridLength(column.Width) });
    }

    private async void OnColumnsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var window = new ColumnLayoutWindow();
        await window.LoadAsync();
        await window.ShowDialog(this);
        await LoadColumnsAsync();
    }

    private async Task LoadColumnsAsync()
    {
        try
        {
            var layouts = await Api.GetFromJsonAsync<List<ColumnLayout>>("api/columns/layouts") ?? [];
            var layout = layouts.FirstOrDefault(x => x.IsDefault) ?? layouts.FirstOrDefault();
            var columns = layout?.Columns.Where(x => x.Visible).OrderBy(x => x.DisplayIndex).ToList()
                ?? (await Api.GetFromJsonAsync<List<LibraryColumn>>("api/columns/available") ?? []).Take(8).ToList();
            VideoGrid.Columns.Clear();
            foreach (var column in columns)
                VideoGrid.Columns.Add(new DataGridTextColumn { Header=column.Header, Binding=new Binding(column.Key), Width=new DataGridLength(column.Width) });
        }
        catch { }
    }

    private void OnSmallerRowsClick(object? sender,Avalonia.Interactivity.RoutedEventArgs e)
    {
        _rowHeight=Math.Max(22,_rowHeight-4); VideoGrid.RowHeight=_rowHeight;
    }
    private void OnLargerRowsClick(object? sender,Avalonia.Interactivity.RoutedEventArgs e)
    {
        _rowHeight=Math.Min(90,_rowHeight+4); VideoGrid.RowHeight=_rowHeight;
    }
    private void OnShowFileNameClick(object? sender,Avalonia.Interactivity.RoutedEventArgs e)
    {
        if(VideoGrid.SelectedItem is VideoRow row) SelectedFileNameText.Text=row.FileName;
    }
    private void OnShowMetadataClick(object? sender,Avalonia.Interactivity.RoutedEventArgs e)
    {
        if(VideoGrid.SelectedItem is VideoRow row)
            SelectedMetadataText.Text=$"{row.Width}x{row.Height} | {row.FrameRate:F3} fps | {row.BitRate} bps | video: {row.VideoCodec} | audio: {row.AudioCodec} | {row.AudioChannels} ch | {row.AudioSampleRate} Hz | {row.ContainerFormat} | {row.DurationSeconds:F1} sec";
    }

    private void OnVideoSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (VideoGrid.SelectedItem is VideoRow row)
            SelectedPathText.Text = row.FullPath;
    }

    public sealed class FolderRow { public string Path { get; set; }=""; public bool IncludeSubfolders { get; set; } }
    public sealed class DuplicateRow { public string Kind { get; set; }=""; public int Count { get; set; } public string Details { get; set; }=""; }
    public sealed class HealthRow { public string Metric { get; set; }=""; public string Value { get; set; }=""; }
    public sealed class ExactDuplicateGroup { public int Count { get; set; } public string[] Paths { get; set; }=[]; }
    public sealed class RepeatedEntryGroup { public string FullPath { get; set; }=""; public int RepeatedListings { get; set; } public string[] Sources { get; set; }=[]; }
    public sealed class CandidateGroup { public int Count { get; set; } public string[] CandidatePaths { get; set; }=[]; }

    public sealed class ImportResult
    {
        public string HubName { get; set; } = "";
        public int Imported { get; set; }
        public int MissingOnDisk { get; set; }
        public int DuplicateLibraryEntries { get; set; }
    }

    public sealed class ScanResult
    {
        public string State { get; set; } = "";
        public int Indexed { get; set; }
        public int Skipped { get; set; }
        public int Failed { get; set; }
    }

    public sealed class VideoRow
    {
        public string FullPath { get; set; } = "";
        public string FileName { get; set; } = "";
        public string? DirectoryPath { get; set; }
        public long FileSizeBytes { get; set; }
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
        public DateTimeOffset? CreatedAt { get; set; }
        public DateTimeOffset? ModifiedAt { get; set; }
        public double? DurationSeconds { get; set; }
        public int? Width { get; set; }
        public int? Height { get; set; }
        public string Details => $"{Width}×{Height}  •  {(DurationSeconds is null ? "duration unknown" : TimeSpan.FromSeconds(DurationSeconds.Value).ToString(@"hh\:mm\:ss"))}";
        public string SizeText => FileSizeBytes >= 1_000_000_000 ? $"{FileSizeBytes / 1_000_000_000d:F1} GB" : $"{FileSizeBytes / 1_000_000d:F0} MB";
    }
}
