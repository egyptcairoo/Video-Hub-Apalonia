using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using VideoHub.Core.Media;

namespace VideoHub.Backend.Library;

public sealed class FfprobeService(LibraryOptions options)
{
    public async Task<VideoRecord> ReadAsync(string path, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(options.FfprobePath) {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var arg in new[] { "-v","error","-show_format","-show_streams","-of","json",path }) psi.ArgumentList.Add(arg);
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Could not start ffprobe. Set VideoHub: FfprobePath if it is not on PATH.");
        var stdout = process.StandardOutput.ReadToEndAsync(ct);
        var stderr = process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        var json = await stdout;
        if (process.ExitCode != 0) throw new InvalidOperationException("ffprobe failed: " + await stderr);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var streams = root.TryGetProperty("streams", out var s) ? s.EnumerateArray().ToArray() : [];
        var video = streams.FirstOrDefault(x => Get(x,"codec_type") == "video");
        var audio = streams.FirstOrDefault(x => Get(x,"codec_type") == "audio");
        var info = root.TryGetProperty("format", out var f) ? f : default;
        var file = new FileInfo(path);
        var fpsText = Get(video,"avg_frame_rate") ?? Get(video,"r_frame_rate");
        return new VideoRecord {
            Id=Guid.NewGuid(), FullPath=Path.GetFullPath(path), FileName=file.Name, DirectoryPath=file.DirectoryName,
            FileSizeBytes=file.Length, CreatedAt=file.CreationTimeUtc, ModifiedAt=file.LastWriteTimeUtc,
            DurationSeconds=Number(Get(info,"duration")), Width=Integer(Get(video,"width")), Height=Integer(Get(video,"height")),
            FrameRate=Ratio(fpsText), BitRate=Long(Get(info,"bit_rate") ?? Get(video,"bit_rate")),
            VideoCodec=Get(video,"codec_name"), AudioCodec=Get(audio,"codec_name"),
            AudioChannels=Integer(Get(audio,"channels")), AudioSampleRate=Integer(Get(audio,"sample_rate")),
            ContainerFormat=Get(info,"format_name"), MetadataJson=json, IndexedAt=DateTimeOffset.UtcNow
        };
    }
    private static string? Get(JsonElement e,string name) => e.ValueKind==JsonValueKind.Object && e.TryGetProperty(name,out var v) ? v.ToString() : null;
    private static double? Number(string? s) => double.TryParse(s,NumberStyles.Any,CultureInfo.InvariantCulture,out var v) ? v : null;
    private static long? Long(string? s) => long.TryParse(s,NumberStyles.Any,CultureInfo.InvariantCulture,out var v) ? v : null;
    private static int? Integer(string? s) => int.TryParse(s,NumberStyles.Any,CultureInfo.InvariantCulture,out var v) ? v : null;
    private static double? Ratio(string? s) { if (string.IsNullOrWhiteSpace(s)) return null; var p=s.Split('/'); if(p.Length==2 && double.TryParse(p[0],NumberStyles.Any,CultureInfo.InvariantCulture,out var a) && double.TryParse(p[1],NumberStyles.Any,CultureInfo.InvariantCulture,out var b) && b!=0) return a/b; return Number(s); }
}
