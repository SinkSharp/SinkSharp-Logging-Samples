// ═══════════════════════════════════════════════════════════════════════════════
// SinkSharp — Request Logging & Static Properties Sample (Core 1.2.0)
// ═══════════════════════════════════════════════════════════════════════════════
// Demonstrates the two features shipped in Core 1.2.0:
//   ✅ .WithProperty(key, value)        — a fixed property stamped on every event
//   ✅ app.UseSinkSharpRequestLogging() — one structured summary line per request
//        • MessageTemplate              — customize the summary line
//        • GetLevel                     — route 5xx/slow requests to a higher level
//        • EnrichDiagnosticContext      — attach one-off fields to just that request
//        • IncludeQueryInRequestPath    — include the query string in RequestPath
//   ✅ PushProperty(...) — ambient properties for a block of related log calls
//      (shipped earlier; documented and tested alongside the two features above)
//
// Run:  dotnet run
// Try:  GET  /orders/42            — a normal request, logged at Information
//       GET  /orders/42?verbose=1  — same request, with the query string logged too
//       GET  /boom                 — throws; the summary line still logs, at Error
//       GET  /slow                 — takes >1s; GetLevel promotes it to Warning
//       GET  /batch                — PushProperty tags every log in the block
// ═══════════════════════════════════════════════════════════════════════════════

using Microsoft.Extensions.Logging;
using SinkSharp.Core;
using SinkSharp.Core.Abstractions;
using SinkSharp.Core.Middleware;
using SinkSharp.Sinks.Console;
using SinkSharp.Sinks.File;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSinkSharp(options => options
    .MinimumLevel(LogLevel.Information)
    .MinimumLevelFor("Microsoft", LogLevel.Warning)
    .WithEnvironment(builder.Environment.ApplicationName, builder.Environment.EnvironmentName)

    // ── Fixed properties — captured once, stamped on every event (Core 1.2.0) ───
    // Note: "Application" (and "AppName", from .WithEnvironment above) are on
    // ColoredConsoleSink's built-in suppression list, so you won't see them printed
    // to the console below — that's the console sink cutting noise, not a bug. They're
    // still on every LogEvent.Properties; check logs/request-logging-sample-*.log
    // (the file sink) or the Dashboard sample to see them. "Region" isn't suppressed,
    // so it's the one you'll actually see print below.
    .WithProperty("Application", "RequestLoggingSample")
    .WithProperty("Region", "APAC")

    .WriteTo(new ColoredConsoleSink())
    .WriteTo(new RollingFileSink("logs", "request-logging-sample")));

var app = builder.Build();

// ── Request-logging middleware (Core 1.2.0) ─────────────────────────────────────
// One structured summary line per request: method, path, status code, elapsed time.
// Logged in a `finally` block, so it's still emitted when a request throws.
app.UseSinkSharpRequestLogging(opts =>
{
    // Customize the summary-line template (default shown here):
    opts.MessageTemplate =
        "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {ElapsedMs}ms";

    // Promote slow requests to Warning, not just exceptions/5xx (the default):
    opts.GetLevel = (httpContext, elapsedMs, exception) => exception switch
    {
        not null                                 => LogLevel.Error,
        _ when httpContext.Response.StatusCode >= 500 => LogLevel.Error,
        _ when elapsedMs > 1000                  => LogLevel.Warning,
        _                                         => LogLevel.Information
    };

    // Attach one-off fields to just this request's summary line, via the same
    // PushProperty/BeginScope mechanism used below — no dedicated IEnricher needed:
    opts.EnrichDiagnosticContext = (diag, httpContext) =>
    {
        diag.Set("TraceId", httpContext.TraceIdentifier);
        diag.Set("UserAgent", httpContext.Request.Headers.UserAgent.ToString());
    };

    // Off by default — flip to true to see ?verbose=1 show up in RequestPath:
    opts.IncludeQueryInRequestPath = true;
});

app.MapGet("/", () => new
{
    sample = "Request Logging & Static Properties Sample",
    tip    = "Watch the console or logs/request-logging-sample-*.log while you call these:",
    routes = new[]
    {
        "GET /orders/{id}            — normal request, summary logged at Information",
        "GET /orders/{id}?verbose=1  — same request, query string included in RequestPath",
        "GET /boom                   — throws; summary line still logs, at Error",
        "GET /slow                   — takes >1s; GetLevel promotes it to Warning",
        "GET /batch                  — PushProperty tags every log line in the block",
    }
});

app.MapGet("/orders/{id:int}", (int id, ILogger<Program> log) =>
{
    log.LogInformation("Order {OrderId} retrieved", id);
    return Results.Ok(new { OrderId = id, Status = "Confirmed" });
});

app.MapGet("/boom", () =>
{
    throw new InvalidOperationException("Simulated failure — check the summary line below it");
});

app.MapGet("/slow", async () =>
{
    await Task.Delay(1200);
    return Results.Ok(new { message = "That took over a second — see GetLevel above" });
});

// ── PushProperty — ambient properties for a block of related calls ─────────────
// Shipped before 1.2.0, but documented and tested in this release alongside the
// two features above. Every log call inside the `using` block carries BatchId
// automatically — no need to pass it to each call site.
//
// PushProperty lives on ISinkSharpLogger, not on the plain ILogger<T> that DI
// hands you by default (ASP.NET Core's generic Logger<T> wrapper doesn't expose
// it) — so grab it via ILoggerFactory.CreateLogger(...) instead, which is what
// SinkSharp's own ILoggerFactory replacement actually constructs and returns.
app.MapGet("/batch", (ILoggerFactory loggerFactory) =>
{
    var log = (ISinkSharpLogger)loggerFactory.CreateLogger("Batch");
    var batchId = Guid.NewGuid().ToString("N")[..8];

    using (log.PushProperty("BatchId", batchId))
    {
        log.LogInformation("Batch started");
        for (var row = 1; row <= 3; row++)
            log.LogInformation("Row {RowNumber} processed", row);
        log.LogInformation("Batch complete");
    }

    return Results.Ok(new { batchId, rows = 3 });
});

app.Run();
