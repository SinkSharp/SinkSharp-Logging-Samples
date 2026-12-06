# SinkSharp.KafkaSample

One file, 16 scenarios. `Program.cs` starts with a "pick exactly one scenario" block — uncomment
one line, leave the rest commented, then run. Every scenario is a fully self-contained local
function (builds its own sink, builder, logger, and drains itself), so you can also just copy
the one you need straight into your own project.

## Why SinkSharp.Sinks.Kafka — the options that actually matter for production

- **Typed durability levels** — pick `Strongest`, `LeaderOnly`, or `FireAndForget` by name, instead of memorizing raw acknowledgment values
- **Built-in partition-key strategy** — route by a custom key, or let it fall back automatically to the active correlation ID or trace ID, so related events land on the same partition with zero extra wiring
- **Trace correlation out of the box** — `trace.id`/`span.id` ride along on every message automatically whenever there's an active distributed trace, so your Kafka logs connect straight into the rest of your observability stack
- **Real diagnostic visibility** — `OnError`/`OnLog` hooks surface the producer's actual connection, broker, and delivery lifecycle, not just swallowed exceptions
- **Typed security for every real-world setup** — mTLS, SASL_SSL, and SASL_PLAINTEXT are first-class configuration options, not something you assemble from a generic settings dictionary
- **Two escape hatches, not one** — `AdditionalConfig` for any advanced setting not yet exposed as a typed option, and a fully bring-your-own, externally-owned producer for complete control when you need it
- **Graceful handling of oversized payloads** — an oversized property is dropped individually with the rest of the message intact, instead of failing the whole log event

Every scenario below is a working demonstration of one or more of these options against a real broker.

| # | Scenario | Covers |
|---|---|---|
| 1 | `Minimal` | The smallest working producer — nothing optional |
| 2 | `ConnectivityCheck` | `TestConnectionAsync()` up front |
| 3 | `SaslSslAuth` | SASL/SSL for managed clusters (needs `KAFKA_SASL_USERNAME`/`KAFKA_SASL_PASSWORD` env vars) |
| 4 | `MutualTls` | mTLS client certs (illustrative only — needs real cert paths to actually run) |
| 5–7 | `DurabilityStrongest` / `DurabilityLeaderOnly` / `DurabilityFireAndForget` | The three `Acks`/`EnableIdempotence` combinations |
| 8–9 | `BatchingHighThroughput` / `BatchingFailFast` | Compression, batch size/count, timeouts |
| 10 | `CorrelationScope` | Default `PartitionKey` fallback via a `CorrelationId` scope |
| 11 | `CustomPartitionKey` | Overriding `PartitionKey` entirely |
| 12 | `TraceCorrelation` | `trace.id`/`span.id` from an active `Activity` |
| 13 | `HeadersAndMessageSizeLimits` | Native Kafka headers + `MaxMessageBytes` |
| 14 | `ErrorAndDiagnosticHooks` | `OnError`/`OnLog` |
| 15–16 | `BringYourOwnProducerAdditionalConfig` / `BringYourOwnProducerExternal` | Raw librdkafka config / externally-owned `IProducer` |

## Get a broker running locally

Fastest way, with Docker. The `\` line-continuation below is bash syntax — on Windows, run it from
**Git Bash or WSL**, or use the PowerShell form further down if you're running this from a plain
PowerShell/`cmd.exe` prompt (PowerShell's line-continuation character is backtick `` ` ``, not `\`,
so pasting the bash form directly into PowerShell fails with "`-e` is not recognized").

```bash
docker run -d --name kafka -p 9092:9092 \
  -e KAFKA_NODE_ID=1 \
  -e KAFKA_PROCESS_ROLES=broker,controller \
  -e KAFKA_LISTENERS=PLAINTEXT://:9092,CONTROLLER://:9093 \
  -e KAFKA_ADVERTISED_LISTENERS=PLAINTEXT://localhost:9092 \
  -e KAFKA_CONTROLLER_LISTENER_NAMES=CONTROLLER \
  -e KAFKA_CONTROLLER_QUORUM_VOTERS=1@localhost:9093 \
  -e KAFKA_INTER_BROKER_LISTENER_NAME=PLAINTEXT \
  -e KAFKA_OFFSETS_TOPIC_REPLICATION_FACTOR=1 \
  -e KAFKA_TRANSACTION_STATE_LOG_REPLICATION_FACTOR=1 \
  -e KAFKA_TRANSACTION_STATE_LOG_MIN_ISR=1 \
  -e KAFKA_SHARE_COORDINATOR_STATE_TOPIC_REPLICATION_FACTOR=1 \
  apache/kafka:latest
```

The last four `-e` lines matter more than they look: `apache/kafka:latest`'s
defaults assume a multi-broker cluster, so `offsets.topic.replication.factor`
(and the transaction/share coordinator state topics) default to **3**. A
single-node dev broker like this one only ever has 1 broker to replicate to,
so `__consumer_offsets` (and the transaction-state topic that idempotent
producers rely on for `InitProducerId`) can't be created at that factor —
consumer groups wait indefinitely for a coordinator, and idempotent
producers retry "Coordinator load in progress" until it resolves. Forcing
these to `1` is required for any single-broker Kafka, not just this sample.

PowerShell:

```powershell
docker run -d --name kafka -p 9092:9092 `
  -e KAFKA_NODE_ID=1 `
  -e KAFKA_PROCESS_ROLES=broker,controller `
  -e KAFKA_LISTENERS=PLAINTEXT://:9092,CONTROLLER://:9093 `
  -e KAFKA_ADVERTISED_LISTENERS=PLAINTEXT://localhost:9092 `
  -e KAFKA_CONTROLLER_LISTENER_NAMES=CONTROLLER `
  -e KAFKA_CONTROLLER_QUORUM_VOTERS=1@localhost:9093 `
  -e KAFKA_INTER_BROKER_LISTENER_NAME=PLAINTEXT `
  -e KAFKA_OFFSETS_TOPIC_REPLICATION_FACTOR=1 `
  -e KAFKA_TRANSACTION_STATE_LOG_REPLICATION_FACTOR=1 `
  -e KAFKA_TRANSACTION_STATE_LOG_MIN_ISR=1 `
  -e KAFKA_SHARE_COORDINATOR_STATE_TOPIC_REPLICATION_FACTOR=1 `
  apache/kafka:latest
```

## Run a scenario

Open `Program.cs`, uncomment exactly one line in the "pick a scenario" block near the top
(leave the rest commented), then:

```bash
dotnet run --project samples/SinkSharp.KafkaSample
```

## Verify the messages landed

```bash
docker exec -it kafka /opt/kafka/bin/kafka-console-consumer.sh \
  --bootstrap-server localhost:9092 --topic sinksharp-sample-logs --from-beginning \
  --formatter-property print.partition=true --formatter-property print.headers=true
```

PowerShell:

```powershell
docker exec -it kafka /opt/kafka/bin/kafka-console-consumer.sh `
  --bootstrap-server localhost:9092 --topic sinksharp-sample-logs --from-beginning `
  --formatter-property print.partition=true --formatter-property print.headers=true
```

(`--property` still works but is deprecated by newer Kafka CLI versions in favor of
`--formatter-property`, which is what's used above.)

Note: scenarios 8–9 (batching) send 50 messages in one run instead of one, by design — a single
message can't demonstrate batching. Everything else sends one.

## Testing mTLS (scenario 4) for real

Unlike every other scenario, `MutualTls` needs a real certificate chain and a broker that
actually requires client certificates — there's no way to fake that with a config flag. This
whole section is bash (Git Bash or WSL on Windows); every step below was actually run and
verified against a real local broker.

### 1. Git Bash path-mangling gotcha (Windows only)

Git Bash's MSYS runtime auto-converts any argument starting with `/` into a Windows path before
handing it to a native `.exe` — so `-subj "/CN=foo"` becomes
`-subj "C:/Program Files/Git/CN=foo"` and `openssl` rejects it. Set this once per shell session
before running anything below:

```bash
export MSYS_NO_PATHCONV=1
```

(Not needed on WSL/Linux/macOS — only Git Bash on Windows does this.)

### 2. Generate a CA and certificates

```bash
mkdir -p ~/kafka-mtls-certs && cd ~/kafka-mtls-certs

# CA
openssl req -new -x509 -keyout ca.key -out ca-cert.pem -days 365 -nodes -subj "/CN=SinkSharpTestCA"

# Broker keystore (Kafka/Java side needs JKS, not PEM)
keytool -genkeypair -alias broker -keyalg RSA -keysize 2048 -dname "CN=localhost" \
  -keystore broker.keystore.jks -storepass changeit -keypass changeit -validity 365
keytool -keystore broker.keystore.jks -alias broker -certreq -file broker.csr -storepass changeit
openssl x509 -req -CA ca-cert.pem -CAkey ca.key -in broker.csr -out broker-cert-signed.pem \
  -days 365 -CAcreateserial
keytool -keystore broker.keystore.jks -alias CARoot -import -file ca-cert.pem -storepass changeit -noprompt
keytool -keystore broker.keystore.jks -alias broker -import -file broker-cert-signed.pem -storepass changeit -noprompt

# Broker truststore — holds the CA so the broker can verify client certs (ssl.client.auth=required)
keytool -keystore broker.truststore.jks -alias CARoot -import -file ca-cert.pem -storepass changeit -noprompt

# Client cert/key as plain PEM — Confluent.Kafka/.NET reads PEM directly, no keystore needed client-side
openssl genrsa -out client-key.pem 2048
openssl req -new -key client-key.pem -out client.csr -subj "/CN=sinksharp-client"
openssl x509 -req -CA ca-cert.pem -CAkey ca.key -in client.csr -out client-cert.pem -days 365 -CAcreateserial

ls -la   # expect: ca-cert.pem, client-cert.pem, client-key.pem, broker.keystore.jks, broker.truststore.jks
```

### 3. Run a broker that requires client certs

`apache/kafka`'s Docker image uses a different SSL convention than Confluent's images: it wants
*filenames* resolved inside a directory mounted at `/etc/kafka/secrets/`, plus small separate
"credentials" files holding the passwords — not direct location/password env vars. The image's
own startup script expects those filename variables and reports
`configure: line 18: !1: unbound variable` if one isn't set.

```bash
# Still in ~/kafka-mtls-certs
mkdir -p secrets
cp broker.keystore.jks secrets/
cp broker.truststore.jks secrets/
printf "changeit" > secrets/keystore_creds
printf "changeit" > secrets/key_creds
printf "changeit" > secrets/truststore_creds

docker run -d --name kafka-mtls -p 9093:9093 \
  -v "$(pwd)/secrets:/etc/kafka/secrets" \
  -e KAFKA_NODE_ID=1 \
  -e KAFKA_PROCESS_ROLES=broker,controller \
  -e KAFKA_LISTENERS=SSL://:9093,CONTROLLER://:9094 \
  -e KAFKA_ADVERTISED_LISTENERS=SSL://localhost:9093 \
  -e KAFKA_CONTROLLER_LISTENER_NAMES=CONTROLLER \
  -e KAFKA_CONTROLLER_QUORUM_VOTERS=1@localhost:9094 \
  -e KAFKA_INTER_BROKER_LISTENER_NAME=SSL \
  -e KAFKA_LISTENER_SECURITY_PROTOCOL_MAP=SSL:SSL,CONTROLLER:PLAINTEXT \
  -e KAFKA_OFFSETS_TOPIC_REPLICATION_FACTOR=1 \
  -e KAFKA_TRANSACTION_STATE_LOG_REPLICATION_FACTOR=1 \
  -e KAFKA_TRANSACTION_STATE_LOG_MIN_ISR=1 \
  -e KAFKA_SHARE_COORDINATOR_STATE_TOPIC_REPLICATION_FACTOR=1 \
  -e KAFKA_SSL_KEYSTORE_FILENAME=broker.keystore.jks \
  -e KAFKA_SSL_KEYSTORE_CREDENTIALS=keystore_creds \
  -e KAFKA_SSL_KEY_CREDENTIALS=key_creds \
  -e KAFKA_SSL_TRUSTSTORE_FILENAME=broker.truststore.jks \
  -e KAFKA_SSL_TRUSTSTORE_CREDENTIALS=truststore_creds \
  -e KAFKA_SSL_CLIENT_AUTH=required \
  apache/kafka:latest

sleep 5
docker logs kafka-mtls --tail 50   # expect "Kafka Server started", no SSL/unbound-variable errors
```

### 4. Point the sample at it

In `Program.cs`, set `MutualTls()`'s three `const` paths to the files from step 2 (full absolute
Windows paths, e.g. `@"C:\Users\<you>\kafka-mtls-certs\ca-cert.pem"`), change its
`BootstrapServers` to `"localhost:9093"`, uncomment `await MutualTls();` in the scenario-picker
block (and comment out whichever one was active), then:

```bash
dotnet run --project samples/SinkSharp.KafkaSample
```

A clean exit with **no console output is expected** — none of these 16 scenarios attach a
console sink, only the Kafka sink, so success looks silent. The only way to confirm delivery is
the consumer in step 5.

You may see `GETPID ... Coordinator load in progress: retrying` warnings on the very first run
right after the broker starts — this is librdkafka's idempotent producer waiting for the
internal transaction coordinator to finish initializing, not a failure. It retries
automatically and resolves within the default 30s `MessageTimeout`; if a consumer check still
comes back empty, just run `dotnet run` again now that the broker's fully warm.

### 5. Verify delivery — the consumer needs its own client keystore too

The Java console consumer tool needs the client cert/key bundled into a keystore (PKCS12), not
raw PEM — build one from the files you already have:

```bash
openssl pkcs12 -export -in client-cert.pem -inkey client-key.pem -certfile ca-cert.pem \
  -out client.keystore.p12 -name client -password pass:changeit
cp client.keystore.p12 secrets/

docker exec -it kafka-mtls /opt/kafka/bin/kafka-console-consumer.sh \
  --bootstrap-server localhost:9093 \
  --consumer-property security.protocol=SSL \
  --consumer-property ssl.truststore.location=/etc/kafka/secrets/broker.truststore.jks \
  --consumer-property ssl.truststore.password=changeit \
  --consumer-property ssl.keystore.location=/etc/kafka/secrets/client.keystore.p12 \
  --consumer-property ssl.keystore.password=changeit \
  --consumer-property ssl.keystore.type=PKCS12 \
  --topic sinksharp-sample-logs --from-beginning
```

If the consumer is pointed at a topic that doesn't exist yet, you'll see one
`UNKNOWN_TOPIC_OR_PARTITION` warning before Kafka auto-creates it — harmless, same as the
`GETPID` warning above; the message still shows up moments later. Seeing the JSON line for
"Order 42 placed by alice" here is the actual proof the full mTLS round trip worked: client
presented its cert, broker verified it against the CA, produced over SSL, and the
client-auth'd consumer read it back.

## Testing SASL (scenario 3) locally

`SaslSslAuth` is written for a real managed cluster (`SecurityProtocol.SaslSsl`) — Confluent
Cloud, MSK, Event Hubs all terminate TLS and authenticate via SASL together. Reproducing that
exact combination locally means standing up the mTLS section's whole certificate chain *and*
SASL credentials at once. Since the two concerns (encryption vs. authentication) are independent,
testing the SASL/auth logic on its own is simpler as **SASL_PLAINTEXT** — auth without TLS — which
the sink supports and the scenario can switch to via an environment variable (see the comment in
`SaslSslAuth()`). Every step below was actually run and verified against a real local broker.

### 1. Git Bash path-mangling gotcha (Windows only)

Same MSYS behavior as the mTLS section above, showing up in a different place here: the broker's
`KAFKA_OPTS="-Djava.security.auth.login.config=/etc/kafka/secrets/kafka_server_jaas.conf"` value
starts with `/`, so Git Bash rewrites it into a Windows path before Docker/Java ever see it. Left
unset, the broker reports
`Error: Could not find or load main class Files.Git.etc.kafka.secrets.kafka_server_jaas.conf` —
Java interpreting the rewritten path as a class name. Set this once per shell session before
running the `docker run` below:

```bash
export MSYS_NO_PATHCONV=1
```

(Not needed on WSL/Linux/macOS — only Git Bash on Windows does this.)

### 2. Create a JAAS config with test credentials

```bash
mkdir -p ~/kafka-sasl-test/secrets && cd ~/kafka-sasl-test

cat > secrets/kafka_server_jaas.conf << 'JAAS'
KafkaServer {
  org.apache.kafka.common.security.plain.PlainLoginModule required
  username="admin"
  password="admin-secret"
  user_admin="admin-secret"
  user_sinksharp="sinksharp-secret";
};
JAAS
```

(`user_sinksharp="sinksharp-secret"` is the account the sample will actually authenticate as;
`username`/`password`/`user_admin` are the broker's own inter-broker credentials, required by the
`PlainLoginModule` format even on a single-node broker with no real peers.)

### 3. Run a broker with SASL_PLAINTEXT enabled

```bash
docker run -d --name kafka-sasl -p 9094:9094 \
  -v "$(pwd)/secrets:/etc/kafka/secrets" \
  -e KAFKA_NODE_ID=1 \
  -e KAFKA_PROCESS_ROLES=broker,controller \
  -e KAFKA_LISTENERS=SASL_PLAINTEXT://:9094,CONTROLLER://:9095 \
  -e KAFKA_ADVERTISED_LISTENERS=SASL_PLAINTEXT://localhost:9094 \
  -e KAFKA_CONTROLLER_LISTENER_NAMES=CONTROLLER \
  -e KAFKA_CONTROLLER_QUORUM_VOTERS=1@localhost:9095 \
  -e KAFKA_INTER_BROKER_LISTENER_NAME=SASL_PLAINTEXT \
  -e KAFKA_LISTENER_SECURITY_PROTOCOL_MAP=SASL_PLAINTEXT:SASL_PLAINTEXT,CONTROLLER:PLAINTEXT \
  -e KAFKA_SASL_ENABLED_MECHANISMS=PLAIN \
  -e KAFKA_SASL_MECHANISM_INTER_BROKER_PROTOCOL=PLAIN \
  -e KAFKA_OFFSETS_TOPIC_REPLICATION_FACTOR=1 \
  -e KAFKA_TRANSACTION_STATE_LOG_REPLICATION_FACTOR=1 \
  -e KAFKA_TRANSACTION_STATE_LOG_MIN_ISR=1 \
  -e KAFKA_SHARE_COORDINATOR_STATE_TOPIC_REPLICATION_FACTOR=1 \
  -e KAFKA_OPTS="-Djava.security.auth.login.config=/etc/kafka/secrets/kafka_server_jaas.conf" \
  apache/kafka:latest

sleep 5
docker logs kafka-sasl --tail 50   # expect "Kafka Server started", no JAAS/auth errors
```

### 4. Point the sample at it

```bash
export KAFKA_BOOTSTRAP_SERVERS=localhost:9094
export KAFKA_SASL_USERNAME=sinksharp
export KAFKA_SASL_PASSWORD=sinksharp-secret
export KAFKA_SECURITY_PROTOCOL=SASL_PLAINTEXT
```

(PowerShell: `$env:KAFKA_BOOTSTRAP_SERVERS = "localhost:9094"`, etc. — see the main SASL/SSL
section further up for the full PowerShell pattern.)

Uncomment `await SaslSslAuth();` in the scenario-picker block, comment out whichever scenario
was active, then `dotnet run --project samples/SinkSharp.KafkaSample`. Same as every other
scenario: a clean exit with no console output is expected — nothing attaches a console sink.

### 5. Verify delivery

```bash
docker exec -it kafka-sasl /opt/kafka/bin/kafka-console-consumer.sh \
  --bootstrap-server localhost:9094 \
  --consumer-property security.protocol=SASL_PLAINTEXT \
  --consumer-property sasl.mechanism=PLAIN \
  --consumer-property sasl.jaas.config='org.apache.kafka.common.security.plain.PlainLoginModule required username="sinksharp" password="sinksharp-secret";' \
  --topic sinksharp-sample-logs --from-beginning
```

(`--consumer-property` works but newer Kafka CLI versions flag it deprecated in favor of
`--command-property` — same as the `--property`/`--formatter-property` note above.)

Confirmed output:

```json
{"@t":"2026-12-06T05:56:25.0315822+00:00","@l":"Information","@mt":"Order {OrderId} placed by {Customer}","@m":"Order 42 placed by alice","@i":"1","@cat":"SaslSslSample","OrderId":42,"Customer":"alice"}
```

Seeing this JSON line proves the SASL/PLAIN credential path works — swapping
`SaslPlaintext`/`SASL_PLAINTEXT` for `SaslSsl`/`SASL_SSL` plus a real managed cluster's bootstrap
address and credentials is then the only change needed for production; nothing else in the
scenario's logic differs between the two.

Note: this message has no `trace.id`/`span.id`, and that's expected — `SaslSslAuth` doesn't wrap
its log call in an active `Activity`, so there's nothing for the sink to attach. Scenario 12
(`TraceCorrelation`, below) is the one that demonstrates that feature; the two are independent and
deliberately not combined so each scenario shows exactly one thing.

## Testing trace correlation (scenario 12) for real

`TraceCorrelation` wraps its log call in `ActivitySource.StartActivity(...)`, so the resulting
Kafka message carries `trace.id`/`span.id` from that active span. Verified against the plain
broker from the top of this file (`localhost:9092`):

```bash
docker exec -it kafka /opt/kafka/bin/kafka-console-consumer.sh \
  --bootstrap-server localhost:9092 --topic sinksharp-sample-logs --from-beginning
```

Confirmed output — the scenario prints the IDs it expects before producing, so you can compare
them directly against what the consumer shows:

```json
{"@t":"2026-12-06T05:42:11.6087339+00:00","@l":"Information","@mt":"Processing order {OrderId} inside a traced span","@m":"Processing order 99 inside a traced span","@i":"1","@cat":"TraceCorrelationSample","OrderId":99,"trace.id":"4c47a52f6742ee55947067c25b2d17a7","span.id":"d624ec6ceaf89a29"}
```
