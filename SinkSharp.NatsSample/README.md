# SinkSharp.NatsSample

One file, 12 scenarios. `Program.cs` starts with a "pick exactly one scenario" block — uncomment
one line, leave the rest commented, then run. Every scenario is a fully self-contained local
function (builds its own sink, builder, logger, and drains itself), so you can also just copy
the one you need straight into your own project.

## Why SinkSharp.Sinks.NATS — the options that actually matter for production

- **Typed delivery modes** — pick `Core` (fire-and-forget, fastest) or `JetStream` (persisted, acknowledged, deduplicated) by name, instead of assembling the distinction yourself
- **Fixed subject by default, per-event selector when you need it** — `SubjectName` covers the common single-subject setup; supply `Subject` instead for per-category, per-tenant, or otherwise dynamic routing
- **Trace correlation out of the box** — `trace.id`/`span.id` ride along on every message automatically whenever there's an active distributed trace
- **JetStream deduplication** — a configurable message-ID selector (defaults to the event ID) sent as the standard `Nats-Msg-Id` header
- **Typed security for every real-world setup** — token, username/password, and TLS (including mutual TLS) are first-class configuration options
- **Two escape hatches, not one** — `AdditionalConfig` for any advanced client setting not yet exposed as a typed option, and a fully bring-your-own, externally-owned connection
- **Graceful handling of oversized payloads** — an oversized property is dropped individually with the rest of the message intact, instead of failing the whole log event

| # | Scenario | Covers |
|---|---|---|
| 1 | `Minimal` | The smallest working publisher — nothing optional |
| 2 | `ConnectivityCheck` | `TestConnectionAsync()` up front |
| 3 | `JetStreamDelivery` | Persisted/acknowledged delivery, creates its own stream |
| 4 | `UsernamePasswordAuth` | Basic auth (needs `NATS_USERNAME`/`NATS_PASSWORD` env vars) |
| 5 | `TokenAuth` | Token auth (needs `NATS_TOKEN` env var) |
| 6 | `Tls` | TLS / mTLS wiring (illustrative only — needs a TLS-enabled server to actually connect) |
| 7 | `CustomSubjectSelector` | Routing by category instead of a single fixed subject |
| 8 | `TraceCorrelation` | `trace.id`/`span.id` from an active `Activity` |
| 9 | `HeadersAndPayloadSizeLimits` | Native NATS headers + `MaxPayloadBytes` |
| 10 | `ConnectionDiagnosticHooks` | `OnDisconnected`/`OnReconnected`/`OnError` |
| 11–12 | `BringYourOwnConnectionAdditionalConfig` / `BringYourOwnConnectionExternal` | Raw `NatsOpts` config / externally-owned `NatsConnection` |

## Get a server running locally

```bash
docker run -d --name nats -p 4222:4222 nats:latest -js
```

`-js` turns on JetStream — needed for scenario 3 (`JetStreamDelivery`); every other scenario works
without it.

## Run a scenario

Open `Program.cs`, uncomment exactly one line in the "pick a scenario" block near the top (leave
the rest commented), then:

```bash
dotnet run --project samples/SinkSharp.NatsSample
```

A clean exit with no console output is expected for most scenarios — none of them attach a
console sink, only the NATS sink, so success looks silent. Scenarios 2, 3, 8, and 10 print a line
or two of their own diagnostic output (connectivity result, stream-view hint, expected trace IDs,
connection events) since those are specifically about something to observe.

## Verify the messages landed

Using the [NATS CLI](https://github.com/nats-io/natscli):

```bash
nats sub "sinksharp.sample.>"
```

Run this **before** `dotnet run` for the Core-delivery scenarios (1, 2, 4–10) — a `Core`-mode
publish with no subscriber listening isn't received by anyone and isn't persisted anywhere, so
there's nothing to inspect after the fact; that's the whole fire-and-forget trade-off `Core` mode
documents in the package README. JetStream scenario 3 is the exception: the stream it creates
persists messages, so you can inspect them afterward with `nats stream view SINKSHARP_SAMPLE`
(as scenario 3's own closing console line suggests) instead of needing a subscriber already
running.

## A note on scenarios 4–6 (auth/TLS)

Unlike the Kafka sample's SASL/mTLS sections, these three aren't paired with a verified local
Docker setup in this README — getting a NATS server to actually require auth or TLS needs its own
server-side configuration file (`nats-server.conf` with an `authorization {}` or `tls {}` block),
which is out of scope for this sample to script. The scenarios show the client-side option wiring
correctly; pointing them at a real auth/TLS-enabled server (your own, or a managed one) is the way
to exercise them end-to-end.
