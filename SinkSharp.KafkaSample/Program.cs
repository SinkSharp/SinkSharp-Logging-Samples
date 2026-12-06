// Kafka integration sample — every developer-facing KafkaLogSink option, as one runnable
// scenario per function, in this one file. No cross-file namespace to get wrong: just
// uncomment exactly ONE line in the "pick a scenario" block below and `dotnet run`.
//
// Each function is fully self-contained (builds its own sink, builder, logger, and drains
// itself) so you can copy any one of them straight into your own project.
using System.Diagnostics;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;
using SinkSharp.Core;
using SinkSharp.Sinks.Kafka;

// ============================================================================
// PICK EXACTLY ONE SCENARIO — uncomment its line, leave every other one commented, then:
//   dotnet run --project samples/SinkSharp.KafkaSample
// Running more than one in the same execution still "works" (each opens its own producer),
// but makes the consumer output harder to read while you're checking one thing at a time.
// ============================================================================

await Minimal();
// await ConnectivityCheck();
// await SaslSslAuth();
// await MutualTls();
// await DurabilityStrongest();
// await DurabilityLeaderOnly();
// await DurabilityFireAndForget();
// await BatchingHighThroughput();
// await BatchingFailFast();
// await CorrelationScope();
// await CustomPartitionKey();
// await TraceCorrelation();
// await HeadersAndMessageSizeLimits();
// await ErrorAndDiagnosticHooks();
// await BringYourOwnProducerAdditionalConfig();
// await BringYourOwnProducerExternal();

return 0;

// ============================================================================
// 1. MINIMAL — required code only. Everything below this is optional.
// ============================================================================
static async Task Minimal()
{
    var sink = new KafkaLogSink(new KafkaLogSinkOptions
    {
        BootstrapServers = "localhost:9092",
        Topic = "sinksharp-sample-logs",
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("KafkaMinimalSample");

    logger.Log(LogLevel.Information, "Order {OrderId} placed by {Customer}", 42, "alice");

    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 2. CONNECTIVITY CHECK — verify the broker is reachable before building the logger at all,
//    instead of discovering a bad BootstrapServers value on the first failed produce, deep
//    inside a background queue.
// ============================================================================
static async Task ConnectivityCheck()
{
    var sink = new KafkaLogSink(new KafkaLogSinkOptions
    {
        BootstrapServers = "localhost:9092",
        Topic = "sinksharp-sample-logs",
    });

    if (!await sink.TestConnectionAsync(timeout: TimeSpan.FromSeconds(5)))
    {
        Console.Error.WriteLine("Could not reach the Kafka cluster — check BootstrapServers " +
            "and that a broker is actually running.");
        return;
    }

    Console.WriteLine("Kafka connection OK.");

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("ConnectivityCheckSample");
    logger.Log(LogLevel.Information, "Connectivity check passed — this event follows it");
    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 3. SASL/SSL — connecting to a secured, managed cluster (Confluent Cloud, Azure Event Hubs,
//    Amazon MSK) instead of a local plaintext broker. Reads KAFKA_SASL_USERNAME/
//    KAFKA_SASL_PASSWORD so you don't hardcode real credentials here; set them as environment
//    variables before running this scenario.
// ============================================================================
static async Task SaslSslAuth()
{
    var username = Environment.GetEnvironmentVariable("KAFKA_SASL_USERNAME");
    var password = Environment.GetEnvironmentVariable("KAFKA_SASL_PASSWORD");
    if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
    {
        Console.Error.WriteLine("Set KAFKA_SASL_USERNAME and KAFKA_SASL_PASSWORD first — " +
            "this scenario needs real credentials for a secured cluster, there's nothing to fall back to.");
        return;
    }

    // Real managed clusters (Confluent Cloud, MSK, Event Hubs) use SaslSsl. A local test broker
    // is easiest to set up as SASL_PLAINTEXT instead (auth without the TLS cert chain mTLS needs)
    // — set KAFKA_SECURITY_PROTOCOL=SASL_PLAINTEXT to test against one; see README.md's
    // "Testing SASL (scenario 3) locally" section for how to stand one up.
    var securityProtocol = Environment.GetEnvironmentVariable("KAFKA_SECURITY_PROTOCOL") == "SASL_PLAINTEXT"
        ? SecurityProtocol.SaslPlaintext
        : SecurityProtocol.SaslSsl;

    var sink = new KafkaLogSink(new KafkaLogSinkOptions
    {
        BootstrapServers = Environment.GetEnvironmentVariable("KAFKA_BOOTSTRAP_SERVERS")
            ?? "my-cluster.example.com:9093",
        Topic = "sinksharp-sample-logs",
        SecurityProtocol = securityProtocol,
        SaslMechanism = SaslMechanism.Plain,   // most managed clusters; some use ScramSha256/512
        SaslUsername = username,
        SaslPassword = password,
        // Only needed for a cluster with a self-signed or private CA — most managed clusters
        // use a publicly trusted CA and don't need this even with SSL enabled.
        // SslCaLocation = "/path/to/ca-cert.pem",
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("SaslSslSample");
    logger.Log(LogLevel.Information, "Order {OrderId} placed by {Customer}", 42, "alice");
    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 4. mTLS — client-certificate authentication, for a cluster that requires mutual TLS instead
//    of (or alongside) SASL. Needs real certificate files — unlike the SASL scenario, librdkafka
//    validates these file paths EAGERLY, inside ProducerBuilder.Build() (which runs the moment
//    `new KafkaLogSink(...)` is called), not lazily on first connect. So placeholder paths don't
//    just fail to connect — they throw immediately, before any TestConnectionAsync/EmitAsync
//    call ever runs. Fill in real paths below before uncommenting this scenario.
// ============================================================================
static async Task MutualTls()
{
    const string caPath = "/path/to/ca-cert.pem";
    const string certPath = "/path/to/client-cert.pem";
    const string keyPath = "/path/to/client-key.pem";

    if (caPath.StartsWith("/path/to/") || !File.Exists(caPath) || !File.Exists(certPath) || !File.Exists(keyPath))
    {
        Console.Error.WriteLine("MutualTls needs real certificate files — edit caPath/certPath/keyPath " +
            "above to point at files that actually exist first. Constructing KafkaLogSink with a bad " +
            "path here throws immediately (librdkafka validates them during ProducerBuilder.Build(), " +
            "not lazily on connect), so this scenario deliberately stops before that happens.");
        return;
    }

    var sink = new KafkaLogSink(new KafkaLogSinkOptions
    {
        BootstrapServers = "my-cluster.example.com:9093",
        Topic = "sinksharp-sample-logs",
        SecurityProtocol = SecurityProtocol.Ssl,
        SslCaLocation = caPath,
        SslCertificateLocation = certPath,
        SslKeyLocation = keyPath,
        SslKeyPassword = "only-if-the-key-file-is-encrypted",
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("MutualTlsSample");
    logger.Log(LogLevel.Information, "Order {OrderId} placed by {Customer}", 42, "alice");
    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 5-7. DURABILITY VS LATENCY — Acks/EnableIdempotence trade durability for latency. The
//    default (Acks.All + EnableIdempotence=true, scenario 5) is the strongest guarantee and
//    the only combination idempotence supports — an incompatible pairing throws immediately
//    with a clear message instead of failing later inside librdkafka.
// ============================================================================
static async Task DurabilityStrongest()
{
    var sink = new KafkaLogSink(new KafkaLogSinkOptions
    {
        BootstrapServers = "localhost:9092",
        Topic = "sinksharp-sample-logs",
        Acks = Acks.All,
        EnableIdempotence = true,   // default — shown explicitly here
    });
    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("DurabilityStrongestSample");
    logger.Log(LogLevel.Information, "Strongest durability — every in-sync replica confirms this write");
    await builder.GetQueue().DrainAndStopAsync();
}

static async Task DurabilityLeaderOnly()
{
    // Lower latency, still waits for the partition leader to confirm. Idempotence must be off
    // first — it requires Acks.All.
    var sink = new KafkaLogSink(new KafkaLogSinkOptions
    {
        BootstrapServers = "localhost:9092",
        Topic = "sinksharp-sample-logs",
        EnableIdempotence = false,
        Acks = Acks.Leader,
    });
    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("DurabilityLeaderOnlySample");
    logger.Log(LogLevel.Information, "Leader-only ack — lower latency, still durable against leader failure");
    await builder.GetQueue().DrainAndStopAsync();
}

static async Task DurabilityFireAndForget()
{
    // Fastest — but EmitAsync can't detect or throw on a failed write in this mode. Only use
    // this if occasional silent loss under broker failure is acceptable.
    var sink = new KafkaLogSink(new KafkaLogSinkOptions
    {
        BootstrapServers = "localhost:9092",
        Topic = "sinksharp-sample-logs",
        EnableIdempotence = false,
        Acks = Acks.None,
    });
    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("DurabilityFireAndForgetSample");
    logger.Log(LogLevel.Information, "Fire-and-forget — fastest, no delivery confirmation at all");
    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 8-9. BATCHING AND THROUGHPUT — compression, batch size/count, and the various timeouts.
//    librdkafka's own defaults (noted on each) apply when left null. See the package README's
//    "Batching and throughput" section for why Acks.All throughput is bounded by broker
//    round-trip latency (produce calls are awaited to completion, not pipelined).
// ============================================================================
static async Task BatchingHighThroughput()
{
    var sink = new KafkaLogSink(new KafkaLogSinkOptions
    {
        BootstrapServers = "localhost:9092",
        Topic = "sinksharp-sample-logs",

        CompressionType = CompressionType.Lz4,   // None by default; Lz4/Gzip/Snappy/Zstd available
        CompressionLevel = 6,                      // codec-specific range; null = librdkafka's codec default

        LingerMs = TimeSpan.FromMilliseconds(20),   // batch longer before sending (default 5ms)
        BatchSize = 256 * 1024,                     // max bytes per batch (default 1,000,000)
        BatchNumMessages = 1_000,                   // max messages per batch (default 10,000)

        QueueBufferingMaxMessages = 200_000,        // producer-wide queue cap (default 100,000)
        QueueBufferingMaxKbytes = 2 * 1024 * 1024,  // takes priority over the message-count cap when both set

        MessageTimeout = TimeSpan.FromSeconds(15),  // total client-side retry window (default 30s)
        SocketTimeout = TimeSpan.FromSeconds(20),   // per-request network timeout (default 60s)
        RequestTimeout = TimeSpan.FromSeconds(10),  // how long the broker waits for Acks (default 30s)
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("BatchingSample");

    // A burst, so there's actually something for LingerMs/BatchSize to batch together — one
    // lone event won't show any batching behavior either way (and isn't visible in the JSON
    // payload regardless; this is producer-side wire efficiency, not a payload change).
    for (var i = 0; i < 50; i++)
        logger.Log(LogLevel.Information, "Order {OrderId} placed by {Customer}", i, "load-test");

    await builder.GetQueue().DrainAndStopAsync();
    Console.WriteLine("Done — check topic 'sinksharp-sample-logs' for 50 messages.");
}

static async Task BatchingFailFast()
{
    // Fail fast against an unreachable broker instead of retrying silently for the default 30s.
    // Point BootstrapServers at a wrong port to see this: it gives up in ~5s instead of ~30s.
    var sink = new KafkaLogSink(new KafkaLogSinkOptions
    {
        BootstrapServers = "localhost:9092",
        Topic = "sinksharp-sample-logs",
        MessageTimeout = TimeSpan.FromSeconds(5),
    });
    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("BatchingFailFastSample");
    logger.Log(LogLevel.Information, "Fails fast (5s) instead of retrying for the default 30s");
    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 10. CORRELATION SCOPE — the default PartitionKey fallback's strongest step (CorrelationId)
//    in action, via a logging scope. No configuration needed; this is on by default.
// ============================================================================
static async Task CorrelationScope()
{
    var sink = new KafkaLogSink(new KafkaLogSinkOptions
    {
        BootstrapServers = "localhost:9092",
        Topic = "sinksharp-sample-logs",
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("CorrelationScopeSample");

    // Both of these share a CorrelationId via a logging scope, so both land on the same
    // partition (inspect with `kafka-console-consumer --formatter-property print.partition=true`).
    using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = "req-0007" }))
    {
        logger.Log(LogLevel.Information, "Step 1 of request req-0007");
        logger.Log(LogLevel.Information, "Step 2 of request req-0007");
    }

    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 11. CUSTOM PARTITION KEY — override the default fallback (CorrelationId -> trace ID ->
//    EventId) entirely, e.g. to key by tenant ID instead.
// ============================================================================
static async Task CustomPartitionKey()
{
    var sink = new KafkaLogSink(new KafkaLogSinkOptions
    {
        BootstrapServers = "localhost:9092",
        Topic = "sinksharp-sample-logs",
        PartitionKey = e => e.Properties.TryGetValue("TenantId", out var tenantId)
            ? tenantId?.ToString()
            : null,   // null falls through to Kafka's own null-key partitioner
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("CustomPartitionKeySample");
    logger.Log(LogLevel.Information, "Event with {TenantId} driving the partition key", "tenant-42");
    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 12. TRACE CORRELATION — trace.id/span.id captured from an active Activity and stamped onto
//    the Kafka message, the same convention SinkSharp.Sinks.OpenTelemetry uses. No
//    configuration needed — this just happens whenever an Activity is active when you log.
//    The explicit ActivityListener below only exists because this is a standalone sample with
//    nothing else listening; a real app wired up with OpenTelemetry's SDK already has one.
// ============================================================================
static async Task TraceCorrelation()
{
    using var listener = new ActivityListener
    {
        ShouldListenTo = source => source.Name == "SinkSharp.KafkaSample",
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };
    ActivitySource.AddActivityListener(listener);

    var sink = new KafkaLogSink(new KafkaLogSinkOptions
    {
        BootstrapServers = "localhost:9092",
        Topic = "sinksharp-sample-logs",
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("TraceCorrelationSample");

    using var activitySource = new ActivitySource("SinkSharp.KafkaSample");
    using (var activity = activitySource.StartActivity("ProcessOrder"))
    {
        Console.WriteLine($"Expect trace.id={activity?.TraceId} span.id={activity?.SpanId} on the Kafka message.");
        logger.Log(LogLevel.Information, "Processing order {OrderId} inside a traced span", 99);
    }

    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 13. HEADERS AND MESSAGE SIZE LIMITS — IncludeHeaders (on by default) stamps level/category/
//    eventId as native Kafka headers; MaxMessageBytes caps the total on-wire size and
//    truncates/drops fields to fit instead of failing the produce outright.
// ============================================================================
static async Task HeadersAndMessageSizeLimits()
{
    var sink = new KafkaLogSink(new KafkaLogSinkOptions
    {
        BootstrapServers = "localhost:9092",
        Topic = "sinksharp-sample-logs",
        IncludeHeaders = true,   // default — set false to send only the JSON body, no headers
        MaxMessageBytes = 100_000,   // match your cluster's actual message.max.bytes
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("HeadersAndSizeLimitSample");

    // Inspect headers with: kafka-console-consumer --formatter-property print.headers=true
    logger.Log(LogLevel.Information, "Order {OrderId} placed by {Customer}", 42, "alice");

    // Oversized property — exercises MaxMessageBytes instead of throwing ProduceException.
    logger.Log(LogLevel.Information, "Event with an oversized payload: {Blob}", new string('x', 200_000));

    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 14. ERROR AND DIAGNOSTIC HOOKS — OnError/OnLog surface asynchronous producer-level
//    conditions (connection failures, all brokers unreachable) that aren't tied to any single
//    produce call — often the first signal something's wrong, well before any one produce
//    call's own timeout elapses. Both run on a librdkafka-managed thread — keep them fast and
//    non-blocking.
// ============================================================================
static async Task ErrorAndDiagnosticHooks()
{
    // librdkafka only emits OnLog callbacks for events it's configured to log. Setting "debug"
    // here gives OnLog real broker/topic/message lifecycle activity to show, so this scenario
    // demonstrates both hooks clearly. OnError only fires when the producer hits an actual
    // error — a clean successful run naturally won't trigger it.
    var additionalConfig = new ProducerConfig();
    additionalConfig.Set("debug", "broker,topic,msg");

    var sink = new KafkaLogSink(new KafkaLogSinkOptions
    {
        BootstrapServers = "localhost:9092",
        Topic = "sinksharp-sample-logs",
        AdditionalConfig = additionalConfig,
        OnError = error => Console.Error.WriteLine(
            $"[Kafka OnError] {(error.IsFatal ? "FATAL " : "")}{error.Code}: {error.Reason}"),
        OnLog = log => Console.Error.WriteLine($"[Kafka OnLog/{log.Level}] {log.Facility}: {log.Message}"),
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("ErrorAndDiagnosticHooksSample");
    logger.Log(LogLevel.Information, "Watch the console for [Kafka OnLog] lines above (OnError only fires on an actual failure — seeing none here is correct, not a miss)");
    await builder.GetQueue().DrainAndStopAsync();
}

// ============================================================================
// 15-16. BRING YOUR OWN PRODUCER — two escape hatches for anything the typed options don't
//    cover.
// ============================================================================
static async Task BringYourOwnProducerAdditionalConfig()
{
    // ProducerConfig has no settable ["key"] indexer — use .Set(key, value) for any librdkafka
    // setting that isn't already exposed as a typed property on ProducerConfig itself. client.id
    // is a great example: a genuine librdkafka-level setting with no typed property on
    // KafkaLogSinkOptions, and one that's safe to set here since it doesn't change produce
    // semantics at all. (Settings that change the producer's delivery contract — such as
    // transactional.id, which requires its own InitTransactions()/BeginTransaction()/
    // CommitTransaction() lifecycle around every produce call — are better suited to a producer
    // built with BringYourOwnProducerExternal(), where you control that lifecycle directly.)
    var additionalConfig = new ProducerConfig();
    additionalConfig.Set("client.id", "sinksharp-kafka-sink-custom");

    var sink = new KafkaLogSink(new KafkaLogSinkOptions
    {
        BootstrapServers = "localhost:9092",
        Topic = "sinksharp-sample-logs",
        AdditionalConfig = additionalConfig,
        // AdditionalConfig is applied first; BootstrapServers/Acks/CompressionType/
        // EnableIdempotence from KafkaLogSinkOptions are layered on top of it, so those four
        // still win if you also set them here.
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("AdditionalConfigSample");
    logger.Log(LogLevel.Information, "Produced with a custom client.id set via AdditionalConfig");
    await builder.GetQueue().DrainAndStopAsync();
}

static async Task BringYourOwnProducerExternal()
{
    // Supply your own producer when you need full control over its construction (a shared
    // producer reused across multiple sinks, custom interceptors). All the typed connection/
    // tuning properties on KafkaLogSinkOptions are ignored in this mode — configure the
    // producer yourself before passing it in. The sink never flushes or disposes a supplied
    // producer, so you own its lifetime — built and disposed here to keep the demo self-contained.
    using var ownProducer = new ProducerBuilder<string?, byte[]>(new ProducerConfig
    {
        BootstrapServers = "localhost:9092",
    }).Build();

    var sink = new KafkaLogSink(new KafkaLogSinkOptions
    {
        Topic = "sinksharp-sample-logs",
        Producer = ownProducer,
    });

    var builder = SinkSharpBuilder.Create().WriteTo(sink);
    var logger = builder.BuildLogger("ExternalProducerSample");
    logger.Log(LogLevel.Information, "Produced via an externally-owned IProducer");
    await builder.GetQueue().DrainAndStopAsync();

    ownProducer.Flush(TimeSpan.FromSeconds(10));
}
