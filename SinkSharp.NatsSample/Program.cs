// NATS integration sample — every developer-facing NatsLogSink option, as one runnable
// scenario per function, in this one file. No cross-file namespace to get wrong: just
// uncomment exactly ONE line in the "pick a scenario" block below and `dotnet run`.
//
// Each function is fully self-contained (builds its own sink, builder, logger, and drains
// itself) so you can copy any one of them straight into your own project.
//
// Most scenarios need a local NATS server reachable at localhost:4222. The quickest way:
//   docker run -p 4222:4222 nats:latest -js
// (the -js flag turns on JetStream, needed for scenario 3 below).
using System.Diagnostics;
using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Client.JetStream.Models;
using Microsoft.Extensions.Logging;
using SinkSharp.Core;
using SinkSharp.Sinks.NATS;

// ============================================================================
// PICK EXACTLY ONE SCENARIO — uncomment its line, leave every other one commented, then:
//   dotnet run --project samples/SinkSharp.NatsSample
// Running more than one in the same execution still "works" (each opens its own connection),
// but makes the consumer output harder to read while you're checking one thing at a time.
// ============================================================================

//await Minimal();
// await ConnectivityCheck();
 //await JetStreamDelivery();
// await UsernamePasswordAuth();
// await TokenAuth();
// await Tls();
await CustomSubjectSelector();
//await TraceCorrelation();
// await HeadersAndPayloadSizeLimits();
// await ConnectionDiagnosticHooks();
// await BringYourOwnConnectionAdditionalConfig();
// await BringYourOwnConnectionExternal();

return 0;

// ============================================================================
// 1. MINIMAL — required code only. Everything below this is optional.
// ============================================================================
static async Task Minimal()
{
    var sink = new NatsLogSink(new NatsLogSinkOptions
    {
        Url = "nats://localhost:4222",
        SubjectName = "sinksharp.sample.logs",
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("NatsMinimalSample");

    logger.Log(LogLevel.Information, "Order {OrderId} placed by {Customer}", 42, "alice");

    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 2. CONNECTIVITY CHECK — verify the server is reachable before building the logger at all,
//    instead of discovering a bad Url value on the first failed publish, deep inside a
//    background queue.
// ============================================================================
static async Task ConnectivityCheck()
{
    var sink = new NatsLogSink(new NatsLogSinkOptions
    {
        Url = "nats://localhost:4222",
        SubjectName = "sinksharp.sample.logs",
    });

    if (!await sink.TestConnectionAsync(timeout: TimeSpan.FromSeconds(5)))
    {
        Console.Error.WriteLine("Could not reach the NATS server — check Url and that a server " +
            "is actually running (docker run -p 4222:4222 nats:latest).");
        return;
    }

    Console.WriteLine("NATS connection OK.");

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("ConnectivityCheckSample");
    logger.Log(LogLevel.Information, "Connectivity check passed — this event follows it");
    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 3. JETSTREAM DELIVERY — persisted, acknowledged, deduplicated delivery instead of
//    fire-and-forget. Needs a stream that already covers the subject; this scenario creates one
//    itself (SINKSHARP_SAMPLE covering sinksharp.sample.>) so it's runnable standalone, but
//    NatsLogSink itself never creates streams — in a real app you'd provision this ahead of time
//    (via nats-cli, infra-as-code, or your own setup code), not inline in the hot path.
// ============================================================================
static async Task JetStreamDelivery()
{
    await using var connection = new NatsConnection(NatsOpts.Default with { Url = "nats://localhost:4222" });
    var jsAdmin = new NatsJSContext(connection);
    await jsAdmin.CreateStreamAsync(new StreamConfig(name: "SINKSHARP_SAMPLE", subjects: ["sinksharp.sample.>"]));

    var sink = new NatsLogSink(new NatsLogSinkOptions
    {
        Url = "nats://localhost:4222",
        SubjectName = "sinksharp.sample.logs",
        DeliveryMode = NatsDeliveryMode.JetStream,
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("JetStreamSample");

    // MessageId defaults to EventId, so logging the same LogEvent twice would dedup server-side
    // within the stream's window — not shown here since each Log call produces a fresh EventId.
    logger.Log(LogLevel.Information, "Persisted and acknowledged — check the SINKSHARP_SAMPLE stream");

    await builder.GetQueue().DrainAndStopAsync();
    Console.WriteLine("Done — inspect with: nats stream view SINKSHARP_SAMPLE");
}

// ============================================================================
// 4. USERNAME/PASSWORD AUTH — connecting to a server requiring basic auth. Reads
//    NATS_USERNAME/NATS_PASSWORD so you don't hardcode real credentials here; set them as
//    environment variables before running this scenario.
// ============================================================================
static async Task UsernamePasswordAuth()
{
    var username = Environment.GetEnvironmentVariable("NATS_USERNAME");
    var password = Environment.GetEnvironmentVariable("NATS_PASSWORD");
    if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
    {
        Console.Error.WriteLine("Set NATS_USERNAME and NATS_PASSWORD first — this scenario needs " +
            "real credentials for an auth-requiring server, there's nothing to fall back to.");
        return;
    }

    var sink = new NatsLogSink(new NatsLogSinkOptions
    {
        Url = Environment.GetEnvironmentVariable("NATS_URL") ?? "nats://localhost:4222",
        SubjectName = "sinksharp.sample.logs",
        Username = username,
        Password = password,
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("UsernamePasswordAuthSample");
    logger.Log(LogLevel.Information, "Order {OrderId} placed by {Customer}", 42, "alice");
    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 5. TOKEN AUTH — connecting with a single shared token instead of username/password.
// ============================================================================
static async Task TokenAuth()
{
    var token = Environment.GetEnvironmentVariable("NATS_TOKEN");
    if (string.IsNullOrWhiteSpace(token))
    {
        Console.Error.WriteLine("Set NATS_TOKEN first — this scenario needs a real token for a " +
            "token-auth server, there's nothing to fall back to.");
        return;
    }

    var sink = new NatsLogSink(new NatsLogSinkOptions
    {
        Url = Environment.GetEnvironmentVariable("NATS_URL") ?? "nats://localhost:4222",
        SubjectName = "sinksharp.sample.logs",
        Token = token,
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("TokenAuthSample");
    logger.Log(LogLevel.Information, "Order {OrderId} placed by {Customer}", 42, "alice");
    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 6. TLS — connecting over TLS, optionally with a private CA and/or client certificate (mTLS).
//    Needs a TLS-enabled server to actually connect; this scenario only demonstrates how the
//    options are wired, same spirit as KafkaSample's MutualTls scenario.
// ============================================================================
static async Task Tls()
{
    var sink = new NatsLogSink(new NatsLogSinkOptions
    {
        Url = "tls://my-nats-cluster.example.com:4222",
        SubjectName = "sinksharp.sample.logs",
        TlsMode = TlsMode.Require,
        // Only needed for a server with a self-signed or private CA:
        // TlsCaFile = "/path/to/ca.pem",
        // Only needed for a server requiring mutual TLS:
        // TlsCertFile = "/path/to/client-cert.pem",
        // TlsKeyFile = "/path/to/client-key.pem",
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("TlsSample");
    logger.Log(LogLevel.Information, "Order {OrderId} placed by {Customer}", 42, "alice");
    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 7. CUSTOM SUBJECT SELECTOR — route different events to different subjects (e.g. by category)
//    instead of the default single fixed SubjectName.
// ============================================================================
static async Task CustomSubjectSelector()
{
    var sink = new NatsLogSink(new NatsLogSinkOptions
    {
        Url = "nats://localhost:4222",
        Subject = e => $"sinksharp.sample.logs.{e.Category}",
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("MyApp.Orders");
    // Published to subject "sinksharp.sample.logs.MyApp.Orders".
    logger.Log(LogLevel.Information, "Routed by category instead of a single fixed subject");
    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 8. TRACE CORRELATION — trace.id/span.id captured from an active Activity and stamped onto the
//    NATS message, the same convention SinkSharp.Sinks.Kafka and SinkSharp.Sinks.OpenTelemetry
//    use. No configuration needed — this just happens whenever an Activity is active when you
//    log. The explicit ActivityListener below only exists because this is a standalone sample
//    with nothing else listening; a real app wired up with OpenTelemetry's SDK already has one.
// ============================================================================
static async Task TraceCorrelation()
{
    using var listener = new ActivityListener
    {
        ShouldListenTo = source => source.Name == "SinkSharp.NatsSample",
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };
    ActivitySource.AddActivityListener(listener);

    var sink = new NatsLogSink(new NatsLogSinkOptions
    {
        Url = "nats://localhost:4222",
        SubjectName = "sinksharp.sample.logs",
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("TraceCorrelationSample");

    using var activitySource = new ActivitySource("SinkSharp.NatsSample");
    using (var activity = activitySource.StartActivity("ProcessOrder"))
    {
        Console.WriteLine($"Expect trace.id={activity?.TraceId} span.id={activity?.SpanId} on the NATS message.");
        logger.Log(LogLevel.Information, "Processing order {OrderId} inside a traced span", 99);
    }

    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 9. HEADERS AND PAYLOAD SIZE LIMITS — IncludeHeaders (on by default) stamps level/category/
//    eventId as native NATS headers; MaxPayloadBytes caps the total on-wire size and
//    truncates/drops fields to fit instead of failing the publish outright.
// ============================================================================
static async Task HeadersAndPayloadSizeLimits()
{
    var sink = new NatsLogSink(new NatsLogSinkOptions
    {
        Url = "nats://localhost:4222",
        SubjectName = "sinksharp.sample.logs",
        IncludeHeaders = true,   // default — set false to send only the JSON body, no headers
        MaxPayloadBytes = 100_000,   // match your server's actual max_payload
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("HeadersAndSizeLimitSample");

    logger.Log(LogLevel.Information, "Order {OrderId} placed by {Customer}", 42, "alice");

    // Oversized property — exercises MaxPayloadBytes instead of failing the publish.
    logger.Log(LogLevel.Information, "Event with an oversized payload: {Blob}", new string('x', 200_000));

    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 10. CONNECTION DIAGNOSTIC HOOKS — OnDisconnected/OnReconnected/OnError surface
//    connection-level events that aren't tied to any single publish call — the first signal
//    something's wrong with the connection itself, separate from a per-publish failure (which
//    always throws from EmitAsync instead). All three run on a client-managed background path —
//    keep them fast and non-blocking.
// ============================================================================
static async Task ConnectionDiagnosticHooks()
{
    var sink = new NatsLogSink(new NatsLogSinkOptions
    {
        Url = "nats://localhost:4222",
        SubjectName = "sinksharp.sample.logs",
        OnDisconnected = () => Console.Error.WriteLine("[NATS] Disconnected"),
        OnReconnected  = () => Console.Error.WriteLine("[NATS] Reconnected"),
        OnError        = ex => Console.Error.WriteLine($"[NATS] Connection error: {ex.Message}"),
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("ConnectionDiagnosticHooksSample");
    logger.Log(LogLevel.Information, "Stop the local NATS server while this runs to see OnDisconnected/OnReconnected fire");
    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 11-12. BRING YOUR OWN CONNECTION — two escape hatches for anything the typed options don't
//    cover.
// ============================================================================
static async Task BringYourOwnConnectionAdditionalConfig()
{
    // AdditionalConfig is used as the starting NatsOpts; Url/ConnectionName/auth/TLS from
    // NatsLogSinkOptions are layered on top of it, so those still win if you also set them there.
    var additionalConfig = NatsOpts.Default with { Name = "sinksharp-nats-sink-custom" };

    var sink = new NatsLogSink(new NatsLogSinkOptions
    {
        Url = "nats://localhost:4222",
        SubjectName = "sinksharp.sample.logs",
        AdditionalConfig = additionalConfig,
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("AdditionalConfigSample");
    logger.Log(LogLevel.Information, "Published with a custom connection name set via AdditionalConfig");
    await builder.GetQueue().DrainAndStopAsync();
}

static async Task BringYourOwnConnectionExternal()
{
    // Supply your own connection when you need full control over its construction (a shared
    // connection reused across multiple sinks, custom reconnect policy). All the typed
    // connection/tuning properties on NatsLogSinkOptions are ignored in this mode — configure the
    // connection yourself before passing it in. The sink never disposes a supplied connection, so
    // you own its lifetime — built and disposed here to keep the demo self-contained.
    await using var ownConnection = new NatsConnection(NatsOpts.Default with { Url = "nats://localhost:4222" });

    var sink = new NatsLogSink(new NatsLogSinkOptions
    {
        SubjectName = "sinksharp.sample.logs",
        Connection = ownConnection,
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("ExternalConnectionSample");
    logger.Log(LogLevel.Information, "Published via an externally-owned NatsConnection");
    await builder.GetQueue().DrainAndStopAsync();
}
