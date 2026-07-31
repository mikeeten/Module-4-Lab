### Exercise 5: Background Workers, Status Store, and Idempotency (LO 7.4)

**Context:** When an admin requests a student transcript, the generation takes 5–15 seconds. The current code returns `202 Accepted` but `GET /api/v2/transcripts/{id}/status` always says "Processing" even after the worker logged “complete.” That is a teaching bug, not a feature. You will fix it: a real status store with a proper state machine, an idempotency-key check so a double-clicked `POST` does not enqueue twice, and a status endpoint that reflects truth. This is the version that survives an interview.

**Session 2 $\rightarrow$ 5 Bridge:** If you added the Exercise 4 minimal `POST /api/v2/transcripts` stub (`200 OK` + `[EnableRateLimiting("transcripts")]`), replace that action with the full `TranscriptsController` below, keeping `[EnableRateLimiting("transcripts")]` on the `POST` so concurrency limits from Session 2 still apply.

> [!NOTE]
> **Step 1: Define the Contract (Request, State, and Status)**
> 
> Create `TmsApi.Application/Transcripts/TranscriptModels.cs`:
> ```csharp
> namespace TmsApi.Application.Transcripts;
> 
> public enum TranscriptState { Queued, Processing, Ready, Failed }
> 
> public record TranscriptRequest(int StudentId, string? ReportId = null)
> {
>    public TranscriptRequest WithReportId(string id) => this with { ReportId = id };
> }
> 
> public record TranscriptStatus(
>    string ReportId,
>    int StudentId,
>    TranscriptState State,
>    DateTimeOffset RequestedAt,
>    DateTimeOffset? StartedAt = null,
>    DateTimeOffset? CompletedAt = null,
>    string? DownloadUrl = null,
>    string? ErrorMessage = null);
> ```
> *Design Note: The state machine transitions sequentially: Queued $\rightarrow$ Processing $\rightarrow$ (Ready | Failed). There is no operational path from Failed back to Queued; a failed transcript requires a new POST with a fresh report ID. This keeps the status endpoint honest.*

> [!NOTE]
> **Step 2: Build a Status Store with a State Machine**
> 
> In-memory for the lab; the same interface points at Redis/SQL/DynamoDB for production.
> 
> Create `TmsApi.Infrastructure/Transcripts/ITranscriptStatusStore.cs`:
> ```csharp
> using TmsApi.Application.Transcripts;
> 
> namespace TmsApi.Infrastructure.Transcripts;
> 
> public interface ITranscriptStatusStore
> {
>    Task<TranscriptStatus> CreateAsync(string reportId, int studentId, CancellationToken ct);
>    Task MarkProcessingAsync(string reportId, CancellationToken ct);
>    Task MarkReadyAsync(string reportId, string downloadUrl, CancellationToken ct);
>    Task MarkFailedAsync(string reportId, string error, CancellationToken ct);
>    Task<TranscriptStatus?> GetAsync(string reportId, CancellationToken ct);
> 
>    // Idempotency
   Task<string?> GetReportIdForIdempotencyKeyAsync(string idempotencyKey, CancellationToken ct);
>    Task LinkIdempotencyKeyAsync(string idempotencyKey, string reportId, CancellationToken ct);
> }
> ```
> 
> Create the implementation `TmsApi.Infrastructure/Transcripts/InMemoryTranscriptStatusStore.cs`:
> ```csharp
> using System.Collections.Concurrent;
> using TmsApi.Application.Transcripts;
> 
> namespace TmsApi.Infrastructure.Transcripts;
> 
> public class InMemoryTranscriptStatusStore : ITranscriptStatusStore
> {
>    private readonly ConcurrentDictionary<string, TranscriptStatus> _byReportId = new();
>    private readonly ConcurrentDictionary<string, string> _idempotencyToReportId = new();
> 
>    public Task<TranscriptStatus> CreateAsync(string reportId, int studentId, CancellationToken ct)
>    {
>        var status = new TranscriptStatus(
>            reportId, studentId, TranscriptState.Queued,
>            RequestedAt: DateTimeOffset.UtcNow);
>        _byReportId[reportId] = status;
>        return Task.FromResult(status);
>    }
> 
>    public Task MarkProcessingAsync(string reportId, CancellationToken ct) =>
>        Transition(reportId, current => current with
>        {
>            State = TranscriptState.Processing,
>            StartedAt = DateTimeOffset.UtcNow
>        }, allowedFrom: TranscriptState.Queued);
> 
>    public Task MarkReadyAsync(string reportId, string downloadUrl, CancellationToken ct) =>
>        Transition(reportId, current => current with
>        {
>            State = TranscriptState.Ready,
>            CompletedAt = DateTimeOffset.UtcNow,
>            DownloadUrl = downloadUrl
>        }, allowedFrom: TranscriptState.Processing);
> 
>    public Task MarkFailedAsync(string reportId, string error, CancellationToken ct) =>
>        Transition(reportId, current => current with
>        {
>            State = TranscriptState.Failed,
>            CompletedAt = DateTimeOffset.UtcNow,
>            ErrorMessage = error
>        }, allowedFrom: TranscriptState.Processing);
> 
>    public Task<TranscriptStatus?> GetAsync(string reportId, CancellationToken ct) =>
>        Task.FromResult(_byReportId.TryGetValue(reportId, out var s) ? s : null);
> 
>    public Task<string?> GetReportIdForIdempotencyKeyAsync(string key, CancellationToken ct) =>
>        Task.FromResult(_idempotencyToReportId.TryGetValue(key, out var id) ? id : null);
> 
>    public Task LinkIdempotencyKeyAsync(string key, string reportId, CancellationToken ct)
>    {
>        _idempotencyToReportId.TryAdd(key, reportId);
>        return Task.CompletedTask;
>    }
> 
>    private Task Transition(string reportId, Func<TranscriptStatus, TranscriptStatus> change, TranscriptState allowedFrom)
>    {
>        if (!_byReportId.TryGetValue(reportId, out var current))
>            throw new InvalidOperationException(\$"Unknown report id {reportId}.");
> 
>        if (current.State != allowedFrom)
>            throw new InvalidOperationException(
>                \$"Cannot move {reportId} from {current.State} via this transition (expected {allowedFrom}).");
> 
>        _byReportId[reportId] = change(current);
>        return Task.CompletedTask;
>    }
> }
> ```
> *Topology Strategy:* A `ConcurrentDictionary` fits single-process development tasks. Production switches this implementation out for Redis (TTL keys + atomic operations) or a SQL table with an index on `report_id`. The abstraction interface stays unchanged.
> 
> **Service Registration (`Program.cs`):**
> ```csharp
> builder.Services.AddSingleton<ITranscriptStatusStore, InMemoryTranscriptStatusStore>();
> ```

> [!NOTE]
> **Step 3: Create the Bounded Channel**
> 
> Open `Program.cs` and declare your thread-safe processing queue boundaries:
> ```csharp
> using System.Threading.Channels;
> 
> builder.Services.AddSingleton(Channel.CreateBounded<TranscriptRequest>(
>    new BoundedChannelOptions(100)
>    {
>        FullMode = BoundedChannelFullMode.Wait
>    }));
> ```

> [!NOTE]
> **Step 4: Create the Background Worker That Updates the Store**
> 
> Create `TmsApi.Infrastructure/Workers/TranscriptWorker.cs`:
> ```csharp
> using System.Threading.Channels;
> using TmsApi.Application.Transcripts;
> using TmsApi.Infrastructure.Transcripts;
> 
> namespace TmsApi.Infrastructure.Workers;
> 
> public class TranscriptWorker(
>    Channel<TranscriptRequest> channel,
>    IServiceScopeFactory scopeFactory,
>    ITranscriptStatusStore statusStore,
>    ILogger<TranscriptWorker> logger)
>    : BackgroundService
> {
>    protected override async Task ExecuteAsync(CancellationToken ct)
>    {
>        logger.LogInformation("Transcript worker started.");
> 
>        await foreach (var request in channel.Reader.ReadAllAsync(ct))
>        {
>            var reportId = request.ReportId
>                ?? throw new InvalidOperationException("ReportId must be set before queueing.");
> 
>            try
>            {
>                await statusStore.MarkProcessingAsync(reportId, ct);
>                logger.LogInformation(
>                    "Generating transcript {ReportId} for student {StudentId}",
>                    reportId, request.StudentId);
> 
>                using var scope = scopeFactory.CreateScope();
>                // Real production: pull the EF context, render PDF, save to blob storage.
>                await Task.Delay(TimeSpan.FromSeconds(5), ct);
> 
>                var downloadUrl = \$"/api/v2/transcripts/{reportId}/download";
>                await statusStore.MarkReadyAsync(reportId, downloadUrl, ct);
> 
>                logger.LogInformation("Transcript ready: {ReportId}", reportId);
>            }
>            catch (OperationCanceledException) when (ct.IsCancellationRequested)
>            {
>                logger.LogWarning("Worker shutdown - transcript {ReportId} did not complete", reportId);
>                throw;
>            }
>            catch (Exception ex)
>            {
>                logger.LogError(ex, "Failed to generate transcript {ReportId}", reportId);
>                await statusStore.MarkFailedAsync(reportId, ex.Message, ct);
>            }
>        }
>    }
> }
> ```
> [!NOTE]
> **Step 5: Controller with Idempotency-Key Handling**
> 
> Create `TmsApi.Api/Controllers/V2/TranscriptsController.cs` to handle background job ingestion along with idempotency checks:
> 
> ```csharp
> using System.Threading.Channels;
> using Asp.Versioning;
> using Microsoft.AspNetCore.Mvc;
> using Microsoft.AspNetCore.RateLimiting;
> using TmsApi.Application.Transcripts;
> using TmsApi.Infrastructure.Transcripts;
> 
> namespace TmsApi.Api.Controllers.V2;
> 
> [ApiController]
> [Route("api/v2/transcripts")]
> [ApiVersion("2.0")]
> public class TranscriptsController(
>    Channel<TranscriptRequest> channel,
>    ITranscriptStatusStore statusStore) : ControllerBase
> {
>    [HttpPost]
>    [EnableRateLimiting("transcripts")]
>    public async Task<IActionResult> RequestTranscript(
>        TranscriptRequest request,
>        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
>        CancellationToken ct)
>    {
>        if (!string.IsNullOrWhiteSpace(idempotencyKey))
>        {
>            var existing = await statusStore.GetReportIdForIdempotencyKeyAsync(idempotencyKey, ct);
>            if (existing is not null)
>            {
>                var existingStatus = await statusStore.GetAsync(existing, ct);
>                return Accepted(
>                    Url.Action(nameof(GetStatus), new { id = existing }),
>                    existingStatus);
>            }
>        }
> 
>        var reportId = Guid.NewGuid().ToString("N")[..12];
>        var status = await statusStore.CreateAsync(reportId, request.StudentId, ct);
> 
>        if (!string.IsNullOrWhiteSpace(idempotencyKey))
>            await statusStore.LinkIdempotencyKeyAsync(idempotencyKey, reportId, ct);
> 
>        await channel.Writer.WriteAsync(request.WithReportId(reportId), ct);
> 
>        Response.Headers.RetryAfter = "5";
>        return Accepted(
>            Url.Action(nameof(GetStatus), new { id = reportId }),
>            status);
>    }
> 
>    [HttpGet("{id}/status")]
>    public async Task<IActionResult> GetStatus(string id, CancellationToken ct)
>    {
>        var status = await statusStore.GetAsync(id, ct);
>        return status is null
>            ? NotFound(new ProblemDetails
>            {
>                Title = "Transcript not found",
>                Detail = \$"No transcript request with id '{id}'.",
>                Status = StatusCodes.Status404NotFound
>            })
>            : Ok(status);
>    }
> }
> ```
> *Design Note: The `Idempotency-Key` header prevents duplicate execution paths from double-clicks or retries. The second call returns the original `202 Accepted` response with the original report ID, skipping the worker queue. The `Retry-After: 5` header gives clients a polite hint about polling cadence.*

> [!NOTE]
> **Step 6: Run and Verify the Full Flow**
> 
> Initialize the application runtime:
> ```bash
> dotnet run --project TmsApi.Api
> ```
> 
> Issue the first request with an active idempotency key:
> ```bash
> curl -i -X POST https://localhost:5001/api/v2/transcripts \
>   -H "Content-Type: application/json" \
>   -H "Idempotency-Key: 11111111-2222-3333-4444-555555555555" \
>   -d '{"studentId": 1}'
> ```
> 
> *Verification Check:* Repeat the exact same command within a couple of seconds. You must receive an identical `202 Accepted` status showing the same `reportId` and a state of `Queued` or `Processing` without spawning a new worker thread block. 
> 
> Track the status transition using the reported identifier token:
> ```bash
> curl https://localhost:5001/api/v2/transcripts/<reportId>/status
> ```

#### Expected State Transitions Over Time

| Time After POST | State | `startedAt` | `completedAt` | `downloadUrl` |
| :--- | :--- | :--- | :--- | :--- |
| **0 s** | `Queued` | `null` | `null` | `null` |
| **~0.1 s** | `Processing` | Timestamp Set | `null` | `null` |
| **~5 s** | `Ready` | Timestamp Set | Timestamp Set | `/api/v2/.../download` |

* **Idempotency Proof Check:** Duplicate requests with matching keys return a `202` response carrying the same `reportId` and do not trigger a second job (logs show exactly one `"Generating transcript..."` line).
* **Missing Key Check:** Requesting a non-existent identifier returns a standard `404 Not Found` wrapped in a `ProblemDetails` schema payload.

#### Step 7: Architectural Note on Durability and Scale
The `InMemoryTranscriptStatusStore` is single-process. If the application restarts, all in-flight keys and statuses vanish. To move toward high-availability production architectures, select from these target paradigms:
1. **Redis Cache Store:** Implement an L2 distributed cache layer with explicit TTL values (e.g., a 24-hour expiration rule) matching standard API routing practices.
2. **Relational Database Storage:** Record states inside a tracking table. Workers scan this data at startup to recover from system interruptions and use leader-election locks across multiple worker nodes.
3. **Enterprise Message Brokers:** Scale background workers out into decoupled external systems via Azure Service Bus, RabbitMQ, or AWS SQS. The controller's `WriteAsync` simply changes to `SendMessageAsync`, keeping the architecture clean.
