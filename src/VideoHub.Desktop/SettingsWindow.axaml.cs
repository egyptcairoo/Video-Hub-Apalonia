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

    private async void OnLoadFolderClick(object? sender,Avalonia.Interactivity.RoutedEventArgs e)
    {
        if(string.IsNullOrWhiteSpace(FolderPath.Text)) { StatusText.Text="Enter a folder path first."; return; }
        try
        {
            var url="api/settings/folder?path="+Uri.EscapeDataString(FolderPath.Text);
            _profile=await _api.GetFromJsonAsync<ExtractionProfile>(url) ?? new();
            Display(_profile);
            StatusText.Text="Folder profile loaded.";
        }
        catch(Exception ex) { StatusText.Text="Could not load folder profile: "+ex.Message; }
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
        ExtensionRules.Text=string.Join(Environment.NewLine,p.ExtensionRules.Select(r=>string.Join("|",string.Join(",",r.Extensions),r.MinimumDurationSeconds?.ToString(CultureInfo.InvariantCulture) ?? "",r.MaximumDurationSeconds?.ToString(CultureInfo.InvariantCulture) ?? "",r.MinimumFrameRate?.ToString(CultureInfo.InvariantCulture) ?? "",r.MaximumFrameRate?.ToString(CultureInfo.InvariantCulture) ?? "")));
        DurationRules.Text=string.Join(Environment.NewLine,p.DurationFingerprintRules.Select(r => r.MinimumDurationSeconds.ToString(CultureInfo.InvariantCulture)+","+ (r.MaximumDurationSeconds?.ToString(CultureInfo.InvariantCulture) ?? "") + "," + r.Samples));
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
            IncludeExtensions=Split(IncludeExtensions.Text,","), ExcludeExtensions=Split(ExcludeExtensions.Text,","),
            MinimumDurationSeconds=NullableDouble(MinimumDurationSeconds.Text), MaximumDurationSeconds=NullableDouble(MaximumDurationSeconds.Text),
            SkipDirectories=Split(SkipDirectories.Text,Environment.NewLine),
            ExtensionRules=ParseExtensionRules(ExtensionRules.Text),
            DurationFingerprintRules=ParseRules(DurationRules.Text,_profile.DurationFingerprintRules)
        };
        try {
            var url=string.IsNullOrWhiteSpace(FolderPath.Text) ? "api/settings/global" : "api/settings/folder?path="+Uri.EscapeDataString(FolderPath.Text);
            using var response=await _api.PutAsJsonAsync(url,p); response.EnsureSuccessStatusCode(); Close();
        } catch(Exception ex) { StatusText.Text="Could not save settings: "+ex.Message; }
    }
    private void OnCancelClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Close();
    private static int Num(string? s,int fallback) => int.TryParse(s,out var n) ? Math.Clamp(n,1,100000) : fallback;
    private static double? NullableDouble(string? s) => double.TryParse(s,NumberStyles.Any,CultureInfo.InvariantCulture,out var n) ? Math.Max(0,n) : null;
    private static List<ExtensionScanRule> ParseExtensionRules(string? text)
    {
        var rules=new List<ExtensionScanRule>();
        foreach(var line in (text??"").Split(Environment.NewLine,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
        {
            var parts=line.Split('|');
            if(parts.Length<5) continue;
            double? Parse(string value) => double.TryParse(value,NumberStyles.Any,CultureInfo.InvariantCulture,out var n)?Math.Max(0,n):null;
            rules.Add(new ExtensionScanRule { Extensions=Split(parts[0],","),MinimumDurationSeconds=Parse(parts[1]),MaximumDurationSeconds=Parse(parts[2]),MinimumFrameRate=Parse(parts[3]),MaximumFrameRate=Parse(parts[4]) });
        }
        return rules;
    }
    private static List<DurationFingerprintRule> ParseRules(string? text,List<DurationFingerprintRule> fallback)
    {
        var result=new List<DurationFingerprintRule>();
        foreach(var line in (text??"").Split(Environment.NewLine,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
        {
            var parts=line.Split(',');
            if(parts.Length<3 || !double.TryParse(parts[0],NumberStyles.Any,CultureInfo.InvariantCulture,out var min) ||
               !int.TryParse(parts[2],out var samples)) continue;
            double? max=null;
            if(!string.IsNullOrWhiteSpace(parts[1]) && double.TryParse(parts[1],NumberStyles.Any,CultureInfo.InvariantCulture,out var parsedMax)) max=parsedMax;
            result.Add(new DurationFingerprintRule { MinimumDurationSeconds=Math.Max(0,min),MaximumDurationSeconds=max,Samples=Math.Clamp(samples,1,1000) });
        }
        return result.Count==0?fallback:result;
    }
    private static string[] Split(string? s,string separator) => (s??"").Split(separator,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
}