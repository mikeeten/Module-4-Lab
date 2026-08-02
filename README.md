### Exercise 9: Production Polish Health Checks and Observability (LO 7.9)

**Context:** Everything you have built—versioning, CQRS, caching, rate limiting, async workers, SignalR, shaping, and Polly resilience—remains invisible to the operations team tasked with keeping it running during a 3 a.m. incident. Without health checks, the load balancer cannot distinguish a healthy pod from a hung one. Without telemetry metrics, general complaints like “the API feels slow” cannot be translated into clear data analysis, such as “p95 latency on `/api/v2/courses` jumped from 80 ms to 3 s at 09:14.” This exercise wires the core instrumentation baseline a senior reviewer expects on a production-bound API: liveness/readiness probes, structured logs with correlation IDs, and OpenTelemetry traces and metrics.

#### Step 1 Health checks: liveness vs readiness (they are not the same)
The most common production mistake is one `/health` endpoint that does both jobs. Liveness answers “is the process running?” used by the orchestrator to decide whether to restart the pod. It must be cheap and never depend on external services. Readiness answers “is this pod ready to receive traffic?” used by the load balancer to take pods in and out of rotation. It should depend on external services (database, Redis) because a pod that cannot reach its database should be removed from the pool, not restarted.

Configure both. In Program.cs:

```csharp
using Microsoft.Extensions.Diagnostics.HealthChecks;
using HealthChecks.NpgSql;

builder.Services.AddHealthChecks()
   .AddCheck("self", () => HealthCheckResult.Healthy("alive"),
       tags: ["live"])
   .AddNpgSql(
       connectionString: builder.Configuration.GetConnectionString("Tms")!,
       name: "postgres",
       tags: ["ready"])
   // Optional: a Redis check, only if you wired Redis in Ex 3 or Ex 6.
   // .AddRedis(builder.Configuration.GetConnectionString("Redis")!, tags: ["ready"])
   ;
```

After `var app = builder.Build();`, expose the two probes (and exempt them from rate limiting you set this up in Ex 4):

```csharp
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
   Predicate = check => check.Tags.Contains("live")
}).DisableRateLimiting();

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
   Predicate = check => check.Tags.Contains("ready")
}).DisableRateLimiting();
```

**Testing Probes:**
```bash
curl -i https://localhost:5001/health/live
curl -i https://localhost:5001/health/ready
```
*Expected Verification State:* Both should return `200 OK` with body `Healthy`. Stop your PostgreSQL service and re-curl `/health/ready`—it should switch to `503 Service Unavailable` with body `Unhealthy` while `/health/live` keeps returning `200 OK`. That difference is the entire point of separating the two probes.

> [!NOTE]
> **Step 2 Structured logs with the request trace id**
> 
> `IExceptionHandler` (Exercise 2) already uses `httpContext.TraceIdentifier` in error responses. To make the same id appear in every log line, register the trace identifier as a log scope. ASP.NET does this automatically when you enable W3C TraceContext (the default in .NET 10), but you must use a structured log formatter so the trace id is queryable. Configure JSON console output in `Program.cs`:
> 
> ```csharp
> builder.Logging.AddJsonConsole(options =>
> {
>    options.IncludeScopes = true;
>    options.JsonWriterOptions = new() { Indented = false };
> });
> ```
> *Observation Loop:* Now every log line is JSON with `TraceId`, `SpanId`, `RequestId`, and any `BeginScope` properties. The `LoggingBehavior` from Ex 2 already adds `RequestName` and `CorrelationId` to scope those flow through automatically. You can grep one trace through the entire stack:
> ```bash
> dotnet run --project TmsApi.Api 2>&1 | jq 'select(.TraceId == "abc123…")'
> ```

> [!NOTE]
> **Step 3 OpenTelemetry traces, metrics, and logs (one configuration block)**
> 
> Add the OpenTelemetry registration in `Program.cs`:
> 
> ```csharp
> using OpenTelemetry.Metrics;
> using OpenTelemetry.Resources;
> using OpenTelemetry.Trace;
> 
> const string ServiceName = "tms-api";
> 
> builder.Services.AddOpenTelemetry()
>    .ConfigureResource(r => r.AddService(serviceName: ServiceName, serviceVersion: "1.0.0"))
>    .WithTracing(t => t
>        .AddSource(ServiceName)
>        .AddAspNetCoreInstrumentation()
>        .AddHttpClientInstrumentation()
>        .AddOtlpExporter())
>    .WithMetrics(m => m
>        .AddMeter(ServiceName)
>        .AddAspNetCoreInstrumentation()
>        .AddHttpClientInstrumentation()
>        .AddRuntimeInstrumentation()
>        .AddOtlpExporter());
> ```
> *Collector Deployment Pattern:* The OTLP exporter sends to `http://localhost:4317` by default. For the lab, that means: install Aspire Dashboard (`dotnet tool install -g Aspire.Dashboard`) or run a local Jaeger container (`docker run --rm -p 16686:16686 -p 4317:4317 jaegertracing/all-in-one`). Hit any TMS endpoint a few times and you should see a service named `tms-api` with traces in the dashboard within seconds.
> 
> If your environment cannot run a collector, the OTLP exporter silently drops spans rather than crashing the API. The instrumentation still records—the day someone wires up a collector, traces appear without a single code change. That is the point of OpenTelemetry as a standard.

> [!NOTE]
> **Step 4 One custom meter that proves your value**
> 
> The standard ASP.NET instrumentation gives you request counts, latency histograms, and exception counts for free. The signal that says “your code is running” is a custom meter tied to a thing only you know about. Add one for cache hit ratio:
> 
> Create `TmsApi.Infrastructure/Caching/TmsMeters.cs`:
> ```csharp
> using System.Diagnostics.Metrics;
> 
> namespace TmsApi.Infrastructure.Caching;
> 
> public static class TmsMeters
> {
>    public static readonly Meter Meter = new("tms-api");
> 
>    public static readonly Counter<long> CacheHits =
>        Meter.CreateCounter<long>("tms.cache.hits", description: "Course cache hits");
> 
>    public static readonly Counter<long> CacheMisses =
>        Meter.CreateCounter<long>("tms.cache.misses", description: "Course cache misses");
> }
> ```
> 
> Update the `CachedCourseService` from Ex 3 to record:
> ```csharp
> if (dbHit)
>    TmsMeters.CacheMisses.Add(1, new KeyValuePair<string, object?>("key.kind", "course"));
> else
>    TmsMeters.CacheHits.Add(1, new KeyValuePair<string, object?>("key.kind", "course"));
> ```
> *Observation Loop:* Run the load test from Ex 3 again. The Aspire/Jaeger dashboard now shows a metric `tms.cache.hits{key.kind="course"}` jumping while `tms.cache.misses{key.kind="course"}` stays near zero—the signal that the cache is doing its job, in production, in real time.
> 
> *The interview-correct mental model:* Instrument your business decisions (cache hit/miss, breaker open/close, transcript queue depth, enrollment failure reasons), not just your HTTP traffic. Anyone can read p95 latency. Only your team can read “courses cache hit ratio dropped to 60 % in the last 10 minutes” and instantly know which deploy broke the invalidation logic.

#### Step 5 Verify
Run a small end-to-end script:

```bash
# Liveness and readiness
curl -s -o /dev/null -w "%{http_code}\n" https://localhost:5001/health/live
curl -s -o /dev/null -w "%{http_code}\n" https://localhost:5001/health/ready

# Drive some traffic so traces and metrics flow
for i in \$(seq 1 20); do
 curl -s https://localhost:5001/api/v2/courses > /dev/null
done
```
*(Look in your `dotnet run` console; you should see JSON with `"TraceId"` populated).*

Open your local OTel collector (Aspire Dashboard, Jaeger, or whatever you ran in Step 3) and confirm:
* A service `tms-api` is visible.
* Traces show spans for `GET /api/v2/courses` with HTTP attributes, plus a child span for the EF Core query.
* Metrics include `tms.cache.hits` and `tms.cache.misses` with rising counters.

