### Exercise 4: Tier-Aware Rate Limiting (LO 7.3)

**Context:** A misconfigured script at one training centre is sending 100 requests per second to the course search endpoint. Yesterday’s outage report blamed it for 5 seconds of latency for every user. The fix is partitioned rate limiting: every API key gets its own bucket, paid integration partners get a higher tier, and the expensive transcript endpoint gets a separate concurrency limit (not just per-second, but “how many transcripts can run at the same time”). You will build this end-to-end.

> [!NOTE]
> **Step 1: Decide What Counts as “The Caller”**
> 
> Real APIs do not partition by IP—corporate NATs put thousands of users behind one IP. Real APIs partition by API key (or, after M12 lands, JWT subject). For this lab, accept an `X-Api-Key` header and a tier inferred from a small lookup table:
> 
> ```csharp
> // TmsApi.Api/RateLimiting/ApiKeyTier.cs
> namespace TmsApi.Api.RateLimiting;
> 
> public enum ApiKeyTier { Anonymous, Free, Paid }
> 
> public static class ApiKeyResolver
> {
>     private static readonly Dictionary<string, ApiKeyTier> Keys =
>         new(StringComparer.Ordinal)
>         {
>             ["tms-free-demo-001"] = ApiKeyTier.Free,
>             ["tms-paid-001"] = ApiKeyTier.Paid
>         };
> 
>     public static (string PartitionKey, ApiKeyTier Tier) Resolve(HttpContext ctx)
>     {
>         var key = ctx.Request.Headers["X-Api-Key"].ToString();
>         if (string.IsNullOrEmpty(key))
>             return (ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous", ApiKeyTier.Anonymous);
> 
>         return Keys.TryGetValue(key, out var tier)
>             ? (key, tier)
>             : (key, ApiKeyTier.Anonymous);
>     }
> }
> ```
> *Design Note: In M12 you will replace this lookup with real authentication. For M7 the goal is to teach partitioning—the mechanism is identical whether the partition key comes from a header, a JWT, or a tenant id pulled from a database.*

> [!NOTE]
> **Step 2: Configure Tier-Aware Token Bucket as the Default Policy**
> 
> Open `TmsApi.Api/Program.cs` and configure your rate limiting rules:
> 
> ```csharp
> using System.Threading.RateLimiting;
> using Microsoft.AspNetCore.Mvc;
> using Microsoft.AspNetCore.RateLimiting;
> using TmsApi.Api.RateLimiting;
> 
> builder.Services.AddRateLimiter(options =>
> {
>     options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
>     {
>         var (partitionKey, tier) = ApiKeyResolver.Resolve(httpContext);
>         return tier switch
>         {
>             ApiKeyTier.Paid => RateLimitPartition.GetTokenBucketLimiter(
>                 partitionKey: $"paid:{partitionKey}",
>                 factory: _ => new TokenBucketRateLimiterOptions
>                 {
>                     TokenLimit = 200,
>                     TokensPerPeriod = 100,
>                     ReplenishmentPeriod = TimeSpan.FromSeconds(10),
>                     QueueLimit = 0,
>                     AutoReplenishment = true
>                 }),
>             ApiKeyTier.Free => RateLimitPartition.GetTokenBucketLimiter(
>                 partitionKey: $"free:{partitionKey}",
>                 factory: _ => new TokenBucketRateLimiterOptions
>                 {
>                     TokenLimit = 30,
>                     TokensPerPeriod = 10,
>                     ReplenishmentPeriod = TimeSpan.FromSeconds(10),
>                     QueueLimit = 0,
>                     AutoReplenishment = true
>                 }),
>             _ => RateLimitPartition.GetTokenBucketLimiter(
>                 partitionKey: $"anon:{partitionKey}",
>                 factory: _ => new TokenBucketRateLimiterOptions
>                 {
>                     TokenLimit = 10,
>                     TokensPerPeriod = 5,
>                     ReplenishmentPeriod = TimeSpan.FromSeconds(10),
>                     QueueLimit = 0,
>                     AutoReplenishment = true
>                 })
>         };
>     });
> 
>     options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
>     options.OnRejected = async (context, ct) =>
>     {
>         var retryAfter = "10";
>         if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var ts))
>             retryAfter = ((int)ts.TotalSeconds).ToString();
>             
>         context.HttpContext.Response.Headers.RetryAfter = retryAfter;
>         context.HttpContext.Response.ContentType = "application/problem+json";
>         
>         await context.HttpContext.Response.WriteAsJsonAsync(new ProblemDetails
>         {
>             Title = "Rate limit exceeded",
>             Detail = $"Too many requests. Retry after {retryAfter} seconds.",
>             Status = StatusCodes.Status429TooManyRequests,
>             Type = "https://tms.local/errors/rate_limit_exceeded"
>         }, ct);
>     };
> });
> ```
> *Production API Habits Implemented:*
> 1. **Per-Caller Partition:** Heavy traffic spikes from one isolated client cannot starve or degrade neighboring tenants.
> 2. **Tier-Aware Policies:** Paid accounts receive elevated token windows automatically without bloating domain logic handlers.
> 3. **Dynamic Lease Metadata:** Injects precise `Retry-After` timestamp periods derived straight from the active bucket state instead of guessing with magic values.
> 
> **Middleware Registration:** Wire the rate limiter component inside `Program.cs` right after your routing layer:
> ```csharp
> app.UseRateLimiter();
> ```

> [!NOTE]
> **Step 2b: Minimal Transcript Route for Session 2 (Stub Before Exercise 5)**
> 
> Exercise 5 replaces this with the real 202 Accepted + status URL + worker. For Session 2 you still need a real HTTP surface so the concurrency limiter has something to measure.
> 
> Add a versioned controller action (match your API versioning setup from Session 1. For example `TranscriptsController` under `api/v{version:apiVersion}` or a fixed `api/v2/transcripts` if that is how you routed it) with:
> ```csharp
> [ApiController]
> [Route("api/v2/transcripts")]
> public class TranscriptsController : ControllerBase
> {
>     [HttpPost]
>     [EnableRateLimiting("transcripts")]
>     public IActionResult RequestTranscript([FromBody] object? _)
>     {
>         // Stub: Exercise 5 swaps this for enqueue + 202 + Location.
>         return Ok();
>     }
> }
> ```
> *Note: Adjust the route template to match your project directory layout. The attribute `[EnableRateLimiting("transcripts")]` must be present before running your Step 6 burst tests.*

> [!NOTE]
> **Step 3: Add a Concurrency Limiter for the Expensive Endpoint**
> 
> The transcript endpoint runs a 5–15 second background job per call. Token Bucket limits how often you can request but not how many can run at once. If 30 requests trigger 30 simultaneous transcript builds, the database connection pool dies. The right tool is a concurrency limiter, separately attached to the transcript route:
> 
> ```csharp
> builder.Services.AddRateLimiter(options =>
> {
>     // ... GlobalLimiter from Step 2 stays as-is ...
>     options.AddConcurrencyLimiter("transcripts", opt =>
>     {
>         opt.PermitLimit = 5; // 5 in-flight transcripts maximum
>         opt.QueueLimit = 20; // queue up to 20 more
>         opt.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
>     });
> });
> ```
> *Note: Attaching the named policy to the transcript controller means both the global tier policy and the named concurrency policy apply simultaneously.*

> [!NOTE]
> **Step 4: Exempt System Health Checks**
> 
> A common mistake: rate limit `/health` and watch your network load balancer mark the microservice completely unhealthy under load spikes. Disable the rate engine for known pipeline infrastructure endpoints:
> ```csharp
> app.MapHealthChecks("/health/live").DisableRateLimiting();
> app.MapHealthChecks("/health/ready").DisableRateLimiting();
> ```
> *(The health check endpoints themselves are added in Exercise 9. For now, just remember the execution order pattern).*

> [!NOTE]
> **Step 5: Apply the Search-Only Token Policy Where Appropriate**
> 
> For routes that need a tighter cap than the global tier (e.g., a fuzzy search that hits an expensive external index), keep a named policy and add it explicitly inside your builder options:
> ```csharp
> options.AddTokenBucketLimiter("search", opt =>
> {
>     opt.TokenLimit = 10;
>     opt.TokensPerPeriod = 5;
>     opt.ReplenishmentPeriod = TimeSpan.FromSeconds(10);
>     opt.QueueLimit = 2;
> });
> ```
> Attach it to your target search handler methods:
> ```csharp
> [HttpGet("search")]
> [EnableRateLimiting("search")]
> public async Task<IActionResult> SearchCourses([FromQuery] string? term, CancellationToken ct)
> {
>     var results = await mediator.Send(new SearchCoursesQuery(term), ct);
>     return Ok(results);
> }
> ```

#### Step 6: Test Multi-Tier Policy Layers

Run the API. Test the anonymous tier first (omitting headers) using a parallel loop:

**Anonymous Tier Evaluation Loop (PowerShell):**
```powershell
1..15 | ForEach-Object {
    \$r = Invoke-WebRequest https://localhost:5001/api/v2/courses -SkipHttpErrorCheck
    "\$_ : \$(\$r.StatusCode) Retry-After=\$(\$r.Headers.'Retry-After')"
}
```

**Paid Tier Evaluation Loop (PowerShell):**
```powershell
1..15 | ForEach-Object {
    \$r = Invoke-WebRequest https://localhost:5001/api/v2/courses `
      -Headers @{ "X-Api-Key" = "tms-paid-001" } -SkipHttpErrorCheck
    "\$_ : \$(\$r.StatusCode)"
}
```

**Concurrency Limiter Evaluation Loop (PowerShell):**
```powershell
1..30 | ForEach-Object -Parallel {
    Invoke-WebRequest https://localhost:5001/api/v2/transcripts `
      -Method POST -Body '{"studentId":1}' -ContentType 'application/json' `
      -SkipHttpErrorCheck | Out-Null
} -ThrottleLimit 30
```
