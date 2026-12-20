using System.Collections.ObjectModel;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace VideoHub.Desktop;

public sealed partial class MainWindow : Window
{
    private static readonly HttpClient Api = new() { BaseAddress = new Uri("http://127.0.0.1:5080/") };
    private readonly ObservableCollection<VideoRow> _videos = new();

    public MainWindow()
    {
        InitializeComponent();
        VideoList.ItemsSource = _videos;
        _ = CheckBackendAsync();
    }

    private async Task CheckBackendAsync()
    {
        try
        {
            using var response = await Api.GetAsync("api/health");
            BackendStatus.Text = response.IsSuccessStatusCode ? "Backend: connected" : "Backend: error";
            BackendStatus.Foreground = response.IsSuccessStatusCode
                ? Avalonia.Media.Brushes.LightGreen : Avalonia.Media.Brushes.OrangeRed;
            if (response.IsSuccessStatusCode) await RefreshVideosAsync();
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
            ScanStatusText.Text = $"{_videos.Count} videos in the indexed library.";
        }
        catch (Exception ex) { ScanStatusText.Text = "Library unavailable: " + ex.Message; }
    }

    private void OnVideoSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (VideoList.SelectedItem is VideoRow row)
            SelectedPathText.Text = row.FullPath;
    }

    private sealed class ImportResult
    {
        public string HubName { get; set; } = "";
        public int Imported { get; set; }
        public int MissingOnDisk { get; set; }
        public int DuplicateLibraryEntries { get; set; }
    }

    private sealed class ScanResult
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
        public long FileSizeBytes { get; set; }
        public double? DurationSeconds { get; set; }
        public int? Width { get; set; }
        public int? Height { get; set; }
        public string Details => $"{Width}×{Height}  •  {(DurationSeconds is null ? "duration unknown" : TimeSpan.FromSeconds(DurationSeconds.Value).ToString(@"hh\:mm\:ss"))}";
        public string SizeText => FileSizeBytes >= 1_000_000_000 ? $"{FileSizeBytes / 1_000_000_000d:F1} GB" : $"{FileSizeBytes / 1_000_000d:F0} MB";
    }
}
