using System.Diagnostics;
using System.Text.Json;
using VideoHub.Core.Media;
using VideoHub.Core.Scanning;

namespace VideoHub.Backend.Library;

public sealed class FfmpegFingerprintService(LibraryOptions options)
{
    public async Task<VideoRecord> GenerateAsync(VideoRecord record,ExtractionProfile profile,CancellationToken ct)
    {
        if(!profile.FingerprintsEnabled || record.DurationSeconds is not > 0) return record;
        var duration=record.DurationSeconds.Value;
        var rule=profile.DurationFingerprintRules
            .Where(x=>duration>=x.MinimumDurationSeconds && (x.MaximumDurationSeconds is null || duration<=x.MaximumDurationSeconds.Value))
            .OrderByDescending(x=>x.MinimumDurationSeconds).FirstOrDefault();
        var interval=Math.Max(1,profile.FingerprintIntervalSeconds);
        var samples=Math.Clamp(rule?.Samples ?? Math.Min(profile.MaxFingerprintSamples,Math.Max(1,(int)Math.Ceiling(duration/interval))),1,1000);
        try
        {
            var fps=$"{samples}/{duration.ToString("0.###",System.Globalization.CultureInfo.InvariantCulture)}";
            var start=new ProcessStartInfo(options.FfmpegPath) { UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true };
            foreach(var arg in new[] { "-v","error","-i",record.FullPath,"-vf",$"fps={fps},scale=8:8:flags=area,format=gray","-frames:v",samples.ToString(System.Globalization.CultureInfo.InvariantCulture),"-f","rawvideo","pipe:1" })
                start.ArgumentList.Add(arg);
            using var process=Process.Start(start) ?? throw new InvalidOperationException("Could not start FFmpeg for fingerprint extraction.");
            using var buffer=new MemoryStream();
            var stderr=process.StandardError.ReadToEndAsync(ct);
            await process.StandardOutput.BaseStream.CopyToAsync(buffer,ct);
            await process.WaitForExitAsync(ct);
            if(process.ExitCode!=0) throw new InvalidOperationException(await stderr);
            var bytes=buffer.ToArray();
            var hashes=new List<string>();
            for(var offset=0;offset+64<=bytes.Length;offset+=64)
            {
                var sum=0; for(var i=0;i<64;i++) sum+=bytes[offset+i];
                var average=sum/64; ulong hash=0;
                for(var i=0;i<64;i++) if(bytes[offset+i]>=average) hash|=1UL<<i;
                hashes.Add(hash.ToString("X16"));
            }
            if(hashes.Count==0) return record;
            return record with { VisualFingerprintJson=JsonSerializer.Serialize(hashes) };
        }
        catch { return record; }
    }
}
