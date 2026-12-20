using System.Diagnostics;
using Avalonia;

namespace VideoHub.Desktop;

internal static class Program
{
    private static Process? _backendProcess;

    [STAThread]
    public static void Main(string[] args)
    {
        StartBackendService();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    private static void StartBackendService()
    {
        var directory = Path.Combine(AppContext.BaseDirectory,"backend");
        var assembly = Path.Combine(directory,"VideoHub.Backend.dll");
        if (!File.Exists(assembly)) return;
        try
        {
            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory=directory,
                UseShellExecute=false,
                CreateNoWindow=true
            };
            start.ArgumentList.Add(assembly);
            start.Environment["ASPNETCORE_URLS"]="http://127.0.0.1:5080";
            _backendProcess=Process.Start(start);
            AppDomain.CurrentDomain.ProcessExit += (_,_) =>
            {
                try { if(_backendProcess is { HasExited:false }) _backendProcess.Kill(entireProcessTree:true); }
                catch { }
            };
        }
        catch { /* MainWindow reports backend availability and can connect to an already-running service. */ }
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
}
