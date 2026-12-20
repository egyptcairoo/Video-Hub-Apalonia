using System.Globalization;
using System.Net.Http.Json;
using Avalonia.Controls;
using VideoHub.Core.Scanning;

namespace VideoHub.Desktop;

public sealed partial class SettingsWindow : Window
{
    private readonly HttpClient _api = new() { BaseAddress = new Uri("http://127.0.0.1:5080/") };
    private ExtractionProfile _profile = new();
    public SettingsWindow() => InitializeComponent();

    public async Task LoadAsync()
    {
        try { _profile = await _api.GetFromJsonAsync<ExtractionProfile>("api/settings/global") ?? new(); Display(_profile); }
        catch (Exception ex) { StatusText.Text = "Could not load settings: " + ex.Message; }
    }

    private void Display(ExtractionProfile p)
    {
        MetadataEnabled.IsChecked=p.MetadataEnabled; ThumbnailsEnabled.IsChecked=p.ThumbnailsEnabled;
        StoryboardsEnabled.IsChecked=p.StoryboardsEnabled; PreviewClipsEnabled.IsChecked=p.PreviewClipsEnabled;
        DuplicateDetectionEnabled.IsChecked=p.DuplicateDetectionEnabled; FingerprintsEnabled.IsChecked=p.FingerprintsEnabled;
        ThumbnailWidth.Text=p.ThumbnailWidth.ToString(); ThumbnailHeight.Text=p.ThumbnailHeight.ToString();
        StoryboardWidth.Text=p.StoryboardWidth.ToString(); StoryboardHeight.Text=p.StoryboardHeight.ToString(); StoryboardFrameCount.Text=p.StoryboardFrameCount.ToString();
        PreviewClipHeight.Text=p.PreviewClipHeight.ToString(); PreviewSnippetsPerClip.Text=p.PreviewSnippetsPerClip.ToString(); PreviewSecondsPerSnippet.Text=p.PreviewSecondsPerSnippet.ToString();
        FingerprintIntervalSeconds.Text=p.FingerprintIntervalSeconds.ToString(); MaxFingerprintSamples.Text=p.MaxFingerprintSamples.ToString();
        MaxParallelWorkers.Text=p.MaxParallelWorkers.ToString(); MemoryLimitMegabytes.Text=p.MemoryLimitMegabytes.ToString(); CpuLimitPercent.Text=p.CpuLimitPercent.ToString();
        IncludeExtensions.Text=string.Join(", ",p.IncludeExtensions); ExcludeExtensions.Text=string.Join(", ",p.ExcludeExtensions);
        MinimumDurationSeconds.Text=p.MinimumDurationSeconds?.ToString(CultureInfo.InvariantCulture) ?? "";
        MaximumDurationSeconds.Text=p.MaximumDurationSeconds?.ToString(CultureInfo.InvariantCulture) ?? "";
        SkipDirectories.Text=string.Join(Environment.NewLine,p.SkipDirectories);
    }

    private async void OnSaveClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var p=_profile with {
            MetadataEnabled=MetadataEnabled.IsChecked==true, ThumbnailsEnabled=ThumbnailsEnabled.IsChecked==true,
            StoryboardsEnabled=StoryboardsEnabled.IsChecked==true, PreviewClipsEnabled=PreviewClipsEnabled.IsChecked==true,
            DuplicateDetectionEnabled=DuplicateDetectionEnabled.IsChecked==true, FingerprintsEnabled=FingerprintsEnabled.IsChecked==true,
            ThumbnailWidth=Num(ThumbnailWidth.Text,_profile.ThumbnailWidth), ThumbnailHeight=Num(ThumbnailHeight.Text,_profile.ThumbnailHeight),
            StoryboardWidth=Num(StoryboardWidth.Text,_profile.StoryboardWidth), StoryboardHeight=Num(StoryboardHeight.Text,_profile.StoryboardHeight),
            StoryboardFrameCount=Num(StoryboardFrameCount.Text,_profile.StoryboardFrameCount), PreviewClipHeight=Num(PreviewClipHeight.Text,_profile.PreviewClipHeight),
            PreviewSnippetsPerClip=Num(PreviewSnippetsPerClip.Text,_profile.PreviewSnippetsPerClip), PreviewSecondsPerSnippet=Num(PreviewSecondsPerSnippet.Text,_profile.PreviewSecondsPerSnippet),
            FingerprintIntervalSeconds=Num(FingerprintIntervalSeconds.Text,_profile.FingerprintIntervalSeconds), MaxFingerprintSamples=Num(MaxFingerprintSamples.Text,_profile.MaxFingerprintSamples),
            MaxParallelWorkers=Num(MaxParallelWorkers.Text,_profile.MaxParallelWorkers), MemoryLimitMegabytes=Num(MemoryLimitMegabytes.Text,_profile.MemoryLimitMegabytes),
            CpuLimitPercent=Num(CpuLimitPercent.Text,_profile.CpuLimitPercent),
            IncludeExtensions=Split(IncludeExtensions.Text,','), ExcludeExtensions=Split(ExcludeExtensions.Text,','),
            MinimumDurationSeconds=NullableDouble(MinimumDurationSeconds.Text), MaximumDurationSeconds=NullableDouble(MaximumDurationSeconds.Text),
            SkipDirectories=Split(SkipDirectories.Text,Environment.NewLine)
        };
        try {
            var url=string.IsNullOrWhiteSpace(FolderPath.Text) ? "api/settings/global" : "api/settings/folder?path="+Uri.EscapeDataString(FolderPath.Text);
            using var response=await _api.PutAsJsonAsync(url,p); response.EnsureSuccessStatusCode(); Close();
        } catch(Exception ex) { StatusText.Text="Could not save settings: "+ex.Message; }
    }
    private void OnCancelClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Close();
    private static int Num(string? s,int fallback) => int.TryParse(s,out var n) ? Math.Clamp(n,1,100000) : fallback;
    private static double? NullableDouble(string? s) => double.TryParse(s,NumberStyles.Any,CultureInfo.InvariantCulture,out var n) ? Math.Max(0,n) : null;
    private static string[] Split(string? s,string separator) => (s??"").Split(separator,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
}