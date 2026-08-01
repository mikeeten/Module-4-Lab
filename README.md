### Exercise 6: SignalR with Groups, Reconnect, and Backplane Awareness (LO 7.5)

**Context:** When a student’s transcript is ready, their dashboard should update without polling. The naive answer “broadcast to everyone, the client filters” leaks information and burns bandwidth. The interview-correct answer uses groups, a strongly-typed hub, and automatic reconnection on the client. Authorization will land in M12; until then, students join their own group on connect using the student ID they pass on the query string. You will build that, plus understand what you would change to scale to two pods.

> [!NOTE]
> **Step 1: Define the Hub Client Interface**
> 
> Create `TmsApi.Application/Hubs/ITmsHubClient.cs`:
> ```csharp
> namespace TmsApi.Application.Hubs;
> 
> public interface ITmsHubClient
> {
>    Task ReceiveTranscriptReady(string reportId, string downloadUrl);
>    Task ReceiveCourseUpdate(string courseCode, string message);
>    Task ReceiveGradePosted(string courseCode, int studentId, decimal grade);
> }
> ```

> [!NOTE]
> **Step 2: Create the Hub with Student Auto-Join**
> 
> Create `TmsApi.Api/Hubs/TmsHub.cs`. The hub auto-joins the student to their own group on connect (using `studentId` from the connection query string), and exposes explicit join/leave actions for course-level groups:
> 
> ```csharp
> using Microsoft.AspNetCore.SignalR;
> using TmsApi.Application.Hubs;
> 
> namespace TmsApi.Api.Hubs;
> 
> public class TmsHub : Hub<ITmsHubClient>
> {
>    public override async Task OnConnectedAsync()
>    {
>        var studentId = Context.GetHttpContext()?.Request.Query["studentId"].ToString();
>        if (!string.IsNullOrWhiteSpace(studentId))
>        {
>            await Groups.AddToGroupAsync(Context.ConnectionId, GroupNames.Student(studentId));
>        }
>        await base.OnConnectedAsync();
>    }
> 
>    public async Task JoinCourseGroup(string courseCode)
>    {
>        await Groups.AddToGroupAsync(Context.ConnectionId, GroupNames.Course(courseCode));
>    }
> 
>    public async Task LeaveCourseGroup(string courseCode)
>    {
>        await Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupNames.Course(courseCode));
>    }
> 
>    public override async Task OnDisconnectedAsync(Exception? exception)
>    {
>        // SignalR removes the connection from all groups automatically.
>        await base.OnDisconnectedAsync(exception);
>    }
> }
> 
> public static class GroupNames
> {
>    public static string Student(string studentId) => \$"student-{studentId}";
>    public static string Course(string courseCode) => \$"course-{courseCode}";
> }
> ```
> *Design Note: Centralising group names in a static class (`GroupNames`) enforces production discipline. Typos like `studnet-` are caught at code review instead of failing silently at runtime.*

> [!NOTE]
> **Step 3: Register SignalR Services**
> 
> Open `Program.cs`. Register the SignalR engine and map the hub connection route:
> ```csharp
> builder.Services.AddSignalR();
> 
> // After app.Build()
> app.MapHub<TmsHub>("/hubs/tms");
> ```

> [!NOTE]
> **Step 4: Notify from the Background Worker via the Student Group**
> 
> Update `TranscriptWorker` so it pushes a notification to the student’s targeted group when the transcript flips to `Ready`. Replace your worker class signature and `MarkReadyAsync` block from Exercise 5:
> 
> ```csharp
> using Microsoft.AspNetCore.SignalR;
> using TmsApi.Api.Hubs;
> using TmsApi.Application.Hubs;
> 
> public class TranscriptWorker(
>    Channel<TranscriptRequest> channel,
>    IServiceScopeFactory scopeFactory,
>    ITranscriptStatusStore statusStore,
>    IHubContext<TmsHub, ITmsHubClient> hubContext,
>    ILogger<TranscriptWorker> logger)
>    : BackgroundService
> {
>    protected override async Task ExecuteAsync(CancellationToken ct)
>    {
>        logger.LogInformation("Transcript worker started.");
> 
>        await foreach (var request in channel.Reader.ReadAllAsync(ct))
>        {
>            var reportId = request.ReportId!;
>            try
>            {
>                await statusStore.MarkProcessingAsync(reportId, ct);
>                await Task.Delay(TimeSpan.FromSeconds(5), ct);
> 
>                var downloadUrl = \$"/api/v2/transcripts/{reportId}/download";
>                await statusStore.MarkReadyAsync(reportId, downloadUrl, ct);
> 
>                await hubContext.Clients
>                    .Group(GroupNames.Student(request.StudentId.ToString()))
>                    .ReceiveTranscriptReady(reportId, downloadUrl);
> 
>                logger.LogInformation(
>                    "Transcript ready, notification sent: {ReportId} to {Group}",
>                    reportId, GroupNames.Student(request.StudentId.ToString()));
>            }
>            catch (Exception ex)
>            {
>                logger.LogError(ex, "Transcript generation failed: {ReportId}", reportId);
>                await statusStore.MarkFailedAsync(reportId, ex.Message, CancellationToken.None);
>            }
>        }
>    }
> }
> ```

> [!NOTE]
> **Step 5: Test with Browser DevTools (With Auto-Reconnect)**
> 
> Open the API in your browser (the Scalar documentation page is fine). Open DevTools (`F12`) $\rightarrow$ Console, and execute this testing block:
> 
> ```javascript
> const signalR = await import("https://cdn.jsdelivr.net/npm/@microsoft/signalr@8.0.0/dist/browser/signalr.min.js");
> 
> const connection = new signalR.HubConnectionBuilder()
>  .withUrl("/hubs/tms?studentId=1")
>  .withAutomaticReconnect([0, 2000, 10000, 30000])
>  .configureLogging(signalR.LogLevel.Information)
>  .build();
> 
> connection.onreconnecting((err) => console.warn("Reconnecting…", err?.message ?? ""));
> connection.onreconnected((id) => console.info("Reconnected with connection id", id));
> connection.on("ReceiveTranscriptReady", (reportId, url) => console.log(`Transcript ready: \${reportId} at \${url}`));
> 
> await connection.start();
> console.log("Connected to TmsHub for student 1");
> ```
> *Design Note: `.withAutomaticReconnect([0, 2000, 10000, 30000])` forces the client to re-establish connection drops immediately, or after 2s, 10s, and 30s intervals. This keeps frontends from silently breaking when the backend restarts.*

**Execution Test Trigger:**
Open a separate terminal window and dispatch a transcript payload for student 1:
```bash
curl -X POST https://localhost:5001/api/v2/transcripts \
  -H "Content-Type: application/json" \
  -d '{"studentId": 1}'
```
* **Expected Verification State:** 
  * Within ~5 seconds, the browser console logs: `Transcript ready: <reportId> at /api/v2/transcripts/<reportId>/download`.
  * Open a second browser tab connected with `?studentId=2`. Trigger the transcript for student 1 again. Tab 2 must receive nothing, proving the message isolation layer is routing exclusively to the student-1 group.
  * Restarting the API will briefly cause the client to log `Reconnecting...` then `Reconnected`, picking up notifications automatically without refreshing.

> [!NOTE]
> **Step 6: Production Scaling and Backplane Strategies**
> 
> When you scale out to two API pods behind a network load balancer, an architectural split happens: if a student connects to pod A but the worker on pod B compiles their transcript, the event vanishes because pod B cannot see pod A's localized group registry. To resolve this cluster boundary, implement a backplane message transport so every pod publishes and subscribes to events across instances.
> 
> **Option A: Redis Backplane (Self-Hosted Model)**
> ```csharp
> builder.Services.AddSignalR().AddStackExchangeRedis(
>    builder.Configuration.GetConnectionString("Redis")!,
>    options => options.Configuration.ChannelPrefix = "tms-signalr");
> ```
> 
> **Option B: Azure SignalR Service (Managed Platform Model)**
> ```csharp
> builder.Services.AddSignalR().AddAzureSignalR(
>    builder.Configuration.GetConnectionString("AzureSignalR"));
> ```
> *Note: For learning purposes, a single-pod topology is sufficient. You do not need to activate a backplane until your cloud topology shifts from one replica to multiple concurrent pods.*
