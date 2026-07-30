### Exercise 3: HybridCache with Observable Stampede Protection (LO 7.2)

**Context:** High-throughput read endpoints (such as "Popular Courses") suffer from resource degradation when hundreds of concurrent requests trigger identical database queries simultaneously. To mitigate cache stampedes and ensure optimal application performance, you will implement the new .NET `HybridCache` architecture. This pattern guarantees atomic refetching (cache locks), tag-based invalidation, and explicit telemetry to verify your caching layer operations transparently in production.

> [!NOTE]
> **Step 1: Register HybridCache Services**
> 
> Open `TmsApi.Api/Program.cs`. Add the unified caching framework and establish default time-to-live (TTL) thresholds for both L1 (local in-memory memory blocks) and L2 (distributed layers):
> 
> ```csharp
> builder.Services.AddHybridCache(options =>
> {
>     options.DefaultEntryOptions = new HybridCacheEntryOptions
>     {
>         Expiration = TimeSpan.FromMinutes(10),
>         LocalCacheExpiration = TimeSpan.FromMinutes(2)
>     };
> });
> ```
> *Production Topology Architecture:* During local laboratory evaluation, the system falls back onto an in-memory L2 simulator. When moving toward multi-node production clusters, configure a Redis-backed token cache directly *before* initializing the handler wrapper:
> ```csharp
> // Production-Only Topology: Leave commented out during development
> // builder.Services.AddStackExchangeRedisCache(options =>
> // {
> //     options.Configuration = builder.Configuration.GetConnectionString("Redis");
> //     options.InstanceName = "tms:";
> // });
> // builder.Services.AddHybridCache();
> ```
> *Note on Keyspace Stuttering:* Always include a trailing separator tag (`"tms:"`) inside your production instance configurations. This separates multiple services sharing a Redis instance (e.g., `tms:course:CSE-101` vs `billing:course:CSE-101`), allowing infrastructure administrators to evaluate cluster health safely via command-line tools.

> [!NOTE]
> **Step 2: Pick an Evolution-Safe Cache Key Strategy**
> 
> Modifying serialization DTO schemas without flushing matching keys causes serialization crashes when server nodes attempt to parse outdated cached payloads. Preempt this failure mode by appending schema versioning tags to your string keys.
> 
> Create `TmsApi.Infrastructure/Caching/CacheKeys.cs`:
> ```csharp
> namespace TmsApi.Infrastructure.Caching;
> 
> public static class CacheKeys
> {
>     private const string SchemaVersion = "v2";
>     
>     public static string Course(string code) => $"{SchemaVersion}:course:{code}";
>     public static string CoursesAll => $"{SchemaVersion}:courses:all";
>     
>     public const string CoursesTag = "courses";
> }
> ```
> *Design Note: When changing entity properties or payload shapes, increment the constant to `"v3"`. Outdated structures instantly become unreachable across all instances, preventing runtime degradation without manual cache flushing scripts.*

> [!NOTE]
> **Step 3: Create a Cached Course Service with Hit/Miss Observability**
> 
> Real-world enterprise operations require explicit telemetry tracking to guarantee system performance. Create an observable caching provider utilizing state tuple tracking to minimize closure allocations.
> 
> Create `TmsApi.Infrastructure/Services/CachedCourseService.cs`:
> ```csharp
> using Microsoft.Extensions.Caching.Hybrid;
> using Microsoft.Extensions.Logging;
> using TmsApi.Application.DTOs;
> using TmsApi.Application.Interfaces;
> using TmsApi.Infrastructure.Caching;
> 
> namespace TmsApi.Infrastructure.Services;
> 
> public class CachedCourseService(
>     HybridCache cache,
>     ICourseRepository repo,
>     ILogger<CachedCourseService> logger)
>     : ICachedCourseService
> {
>     public async Task<CourseDto> GetCourseAsync(string code, CancellationToken ct)
>     {
>         var key = CacheKeys.Course(code);
>         var dbHit = false;
> 
>         var dto = await cache.GetOrCreateAsync(
>             key,
>             (repo, code),
>             async (state, token) =>
>             {
>                 dbHit = true;
>                 logger.LogInformation("Cache MISS for {Key} fetching from DB", key);
>                 
>                 var course = await state.repo.GetByCodeAsync(state.code, token)
>                     ?? throw new NotFoundException(\$"Course {state.code} not found.");
>                     
>                 return new CourseDto(
>                     course.Id, course.Title, course.Code,
>                     course.MaxCapacity, course.Enrollments.Count);
>             },
>             tags: [CacheKeys.CoursesTag],
>             cancellationToken: ct);
> 
>         if (!dbHit)
>             logger.LogInformation("Cache HIT for {Key}", key);
> 
>         return dto;
>     }
> 
>     public async Task<List<CourseDto>> GetAllCoursesAsync(CancellationToken ct)
>     {
>         var key = CacheKeys.CoursesAll;
>         var dbHit = false;
> 
>         var list = await cache.GetOrCreateAsync(
>             key,
>             repo,
>             async (state, token) =>
>             {
>                 dbHit = true;
>                 logger.LogInformation("Cache MISS for {Key} fetching from DB", key);
>                 
>                 var courses = await state.GetAllAsync(token);
>                 return courses.Select(c => new CourseDto(
>                     c.Id, c.Title, c.Code,
>                     c.MaxCapacity, c.Enrollments.Count)).ToList();
>             },
>             tags: [CacheKeys.CoursesTag],
>             cancellationToken: ct);
> 
>         if (!dbHit)
>             logger.LogInformation("Cache HIT for {Key}", key);
> 
>         return list;
>     }
> 
>     public async Task InvalidateCourseCacheAsync(CancellationToken ct)
>     {
>         logger.LogInformation("Invalidating cache tag {Tag}", CacheKeys.CoursesTag);
>         await cache.RemoveByTagAsync(CacheKeys.CoursesTag, ct);
>     }
> }
> ```
> *Core Optimization Mechanics:*
> * **Tuple State Passing:** State wrappers (e.g., `(repo, code)`) are explicitly passed directly into the factory delegate. This avoids allocating a new memory closure allocation per query on hot execution paths.
> * **Observability Flags:** Because `HybridCache` omits public hit/miss status APIs natively, tracking a boolean flag inside the delegate factory function provides clean, zero-overhead diagnostic logs.

> [!NOTE]
> **Step 4: Register Caching Dependencies**
> 
> Register your cached proxy implementation as a scoped unit-of-work instance within `Program.cs`:
> ```csharp
> builder.Services.AddScoped<ICachedCourseService, CachedCourseService>();
> ```

> [!NOTE]
> **Step 5: Integrate Proxies into Queries**
> 
> Update your internal MediatR query handlers or reporting services to query `ICachedCourseService` directly instead of targeting your raw database repositories.

> [!NOTE]
> **Step 6: Enforce Invalidation on Writes**
> 
> To prevent read paths from serving stale states, every command handler executing an insertion, update, or deletion must immediately fire cache tag invalidation tasks:
> 
> ```csharp
> public class UpdateCourseHandler(
>     ICourseRepository repo,
>     ICachedCourseService cachedService)
>     : IRequestHandler<UpdateCourseCommand, bool>
> {
>     public async Task<bool> Handle(UpdateCourseCommand command, CancellationToken ct)
>     {
>         await repo.UpdateAsync(command, ct);
>         await cachedService.InvalidateCourseCacheAsync(ct);
>         return true;
>     }
> }
> ```

#### Step 7: Stampede Protection Logging Verification
Initialize your application and simulate a sudden, multi-threaded traffic spike using parallel terminal loops.

**Execution via PowerShell Terminal Loop:**
```powershell
1..50 | ForEach-Object -Parallel {
    Invoke-RestMethod https://localhost:5001/api/v2/courses | Out-Null
} -ThrottleLimit 50
```

**Diagnostic Telemetry Analysis:**
Filter your application log streams to confirm that the `HybridCache` locks successfully blocked parallel execution traps:
```text
# Log Analysis Output Checklist:
Cache MISS for v2:courses:all fetching from DB  --> (Exactly 1 statement)
Cache HIT for v2:courses:all                     --> (Exactly 49 statements)
```
*Verification Check:* If multiple cache miss messages print simultaneously, stampede locking failed (likely due to using an unsafe `GetAsync` manually followed by a distinct `SetAsync` block instead of calling `GetOrCreateAsync`). Your EF Core database log must reflect exactly one SQL `SELECT` transaction across all 50 parallel requests.

#### Step 8: Verify Tag Invalidation Cycles
Fire a data modification command to check real-time pipeline invalidation behavior:
```bash
curl -X PUT https://localhost:5001/api/v2/courses/1 \
  -H "Content-Type: application/json" \
  -d '{"title": "Updated title"}'
```
Your logging provider must immediately print out the invalidation event:
```text
Invalidating cache tag courses
```
*Expected Lifecycle Result Summary:*
* **Cold Caching Baseline:** 50 multi-threaded calls $\rightarrow$ Exactly 1 DB call, 1 `MISS` telemetry log, 49 `HIT` telemetry logs.
* **Warm Caching Baseline:** 50 multi-threaded calls $\rightarrow$ 0 DB queries, 50 `HIT` telemetry logs.
* **Post-Invalidation Execution:** The subsequent request produces exactly 1 new `MISS`, immediately followed by matching `HIT` parameters.
