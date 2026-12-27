using System.Runtime;
using System.Runtime.InteropServices;
using Microsoft.AspNetCore.Server.Kestrel.Core;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(options =>
{
    options.SingleLine = true;
    options.TimestampFormat = "HH:mm:ss.fff ";
});
builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenAnyIP(8080);
    // cleartext HTTP/2 only: what an internal gRPC service without TLS looks like
    options.ListenAnyIP(8081, listen => listen.Protocols = HttpProtocols.Http2);
});

WebApplication app = builder.Build();
List<byte[]> held = [];

using PosixSignalRegistration onSigTerm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, LogSignal);
using PosixSignalRegistration onSigQuit = PosixSignalRegistration.Create(PosixSignal.SIGQUIT, LogSignal);
app.Lifetime.ApplicationStopping.Register(() => app.Logger.LogInformation("ApplicationStopping"));
app.Lifetime.ApplicationStopped.Register(() => app.Logger.LogInformation("ApplicationStopped"));

app.MapGet("/health/live", (HttpContext context) => Results.Text($"ok over {context.Request.Protocol}"));

app.MapGet("/api/diag/runtime", () => new
{
    processorCount = Environment.ProcessorCount,
    isServerGC = GCSettings.IsServerGC,
    gcLimitMb = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1024 / 1024,
    cgroupMemoryMax = ReadCgroup("memory.max"),
    cgroupCpuMax = ReadCgroup("cpu.max")
});

app.MapPost("/api/diag/refresh-gc-limit", () =>
{
    GC.RefreshMemoryLimit();
    return GC.GetGCMemoryInfo(GCKind.Any).TotalAvailableMemoryBytes / 1024 / 1024;
});

// keeps N MB of managed memory alive so that the container's working set grows
app.MapPost("/api/diag/hold", (int mb) =>
{
    for (int i = 0; i < mb; i++)
    {
        byte[] block = GC.AllocateUninitializedArray<byte>(1024 * 1024);
        Random.Shared.NextBytes(block);
        held.Add(block);
    }
    return $"holding {held.Count} MB";
});

app.Run();

void LogSignal(PosixSignalContext context) => app.Logger.LogInformation("received {Signal}", context.Signal);

static string ReadCgroup(string file)
{
    string path = Path.Combine("/sys/fs/cgroup", file);
    return File.Exists(path) ? File.ReadAllText(path).Trim() : "n/a";
}
