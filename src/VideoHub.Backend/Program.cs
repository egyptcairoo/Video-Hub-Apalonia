var builder = WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();
var app = builder.Build();
app.UseExceptionHandler();
app.MapGet("/api/health", () => Results.Ok(new
{
    service = "VideoHub.Backend",
    status = "ok",
    version = typeof(Program).Assembly.GetName().Version?.ToString()
}));
app.MapGet("/api", () => Results.Ok(new
{
    name = "Video Hub Backend",
    apiVersion = 1,
    note = "Library, scanning, extraction, fingerprint and duplicate endpoints are planned."
}));
app.Run();
