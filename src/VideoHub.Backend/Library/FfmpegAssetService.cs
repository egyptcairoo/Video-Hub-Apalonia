using System.Diagnostics;
using System.Globalization;
using VideoHub.Core.Media;
using VideoHub.Core.Scanning;

namespace VideoHub.Backend.Library;

public sealed class FfmpegAssetService(LibraryOptions options)
{
    public async Task<VideoRecord> GenerateAsync(VideoRecord record,ExtractionProfile profile,CancellationToken ct)
    {
        var root=Path.GetFullPath(options.AssetDirectory);
        Directory.CreateDirectory(root);
        var id=record.Id.ToString("N");
        var thumbnail=record.ThumbnailPath;
        var storyboard=record.StoryboardPath;
        var preview=record.PreviewClipPath;

        if(profile.ThumbnailsEnabled && string.IsNullOrWhiteSpace(thumbnail))
        {
            var output=Path.Combine(root,id+"-thumb.jpg");
            if(!File.Exists(output) && record.DurationSeconds is > 0)
            {
                var seek=(record.DurationSeconds.Value/3).ToString("0.###",CultureInfo.InvariantCulture);
                var filter=$"scale={Math.Max(16,profile.ThumbnailWidth)}:{Math.Max(16,profile.ThumbnailHeight)}:force_original_aspect_ratio=decrease,pad={Math.Max(16,profile.ThumbnailWidth)}:{Math.Max(16,profile.ThumbnailHeight)}:(ow-iw)/2:(oh-ih)/2";
                try { await RunAsync(["-ss",seek,"-i",record.FullPath,"-frames:v","1","-vf",filter,"-q:v","3","-y",output],ct); }
                catch { output=""; }
            }
            thumbnail=File.Exists(output)?output:null;
        }

        if(profile.StoryboardsEnabled && string.IsNullOrWhiteSpace(storyboard) && record.DurationSeconds is > 0)
        {
            var output=Path.Combine(root,id+"-storyboard.jpg");
            if(!File.Exists(output))
            {
                var count=Math.Clamp(profile.StoryboardFrameCount,1,100);
                var cols=(int)Math.Ceiling(Math.Sqrt(count)); var rows=(int)Math.Ceiling((double)count/cols);
                var width=Math.Max(16,profile.StoryboardWidth); var height=Math.Max(16,profile.StoryboardHeight);
                var fps=$"{count}/{record.DurationSeconds.Value.ToString("0.###",CultureInfo.InvariantCulture)}";
                var filter=$"fps={fps},scale={width}:{height}:force_original_aspect_ratio=decrease,pad={width}:{height}:(ow-iw)/2:(oh-ih)/2,tile={cols}x{rows}";
                try { await RunAsync(["-i",record.FullPath,"-vf",filter,"-frames:v","1","-an","-y",output],ct); }
                catch { output=""; }
            }
            storyboard=File.Exists(output)?output:null;
        }

        if(profile.PreviewClipsEnabled && string.IsNullOrWhiteSpace(preview) && record.DurationSeconds is > 0 && profile.PreviewSnippetsPerClip>0)
        {
            var output=Path.Combine(root,id+"-preview.mp4");
            if(!File.Exists(output))
            {
                var n=Math.Clamp(profile.PreviewSnippetsPerClip,1,12);
                var seconds=Math.Max(1,profile.PreviewSecondsPerSnippet);
                var height=Math.Max(64,profile.PreviewClipHeight);
                var filters=new List<string>(); var labels=new List<string>();
                for(var i=0;i<n;i++)
                {
                    var start=record.DurationSeconds.Value*(i+1)/(n+1);
                    filters.Add($"[0:v]trim=start={start.ToString("0.###",CultureInfo.InvariantCulture)}:duration={seconds},setpts=PTS-STARTPTS,scale=-2:{height}[v{i}]");
                    labels.Add($"[v{i}]");
                }
                filters.Add(string.Join("",labels)+$"concat=n={n}:v=1:a=0[outv]");
                try { await RunAsync(["-i",record.FullPath,"-filter_complex",string.Join(";",filters),"-map","[outv]","-an","-c:v","libx264","-preset","veryfast","-movflags","+faststart","-y",output],ct); }
                catch { output=""; }
            }
            preview=File.Exists(output)?output:null;
        }

        return record with { ThumbnailPath=thumbnail,StoryboardPath=storyboard,PreviewClipPath=preview };
    }

    private async Task RunAsync(IEnumerable<string> arguments,CancellationToken ct)
    {
        var start=new ProcessStartInfo(options.FfmpegPath) { UseShellExecute=false,RedirectStandardError=true,RedirectStandardOutput=true,CreateNoWindow=true };
        foreach(var argument in arguments) start.ArgumentList.Add(argument);
        using var process=Process.Start(start) ?? throw new InvalidOperationException("Could not start FFmpeg.");
        var stderr=process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        var error=await stderr;
        if(process.ExitCode!=0) throw new InvalidOperationException("FFmpeg failed: "+error);
    }
}
