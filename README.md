### Exercise 1: API Versioning and Deprecation Strategy

**Context:** Without explicit versioning, every database schema or payload contract change introduces a breaking change risk. Implementing URL-segment versioning with `Sunset` and `Deprecation` response headers shifts development into a scheduled lifecyle, drawing a firm boundary between reliable deployments and emergency incident troubleshooting calls.

> [!NOTE]
> **Step 1: Configure Versioning Services**
> 
> Open `TmsApi.Api/Program.cs`. Below your existing service registrations (after `builder.Services.AddControllers()` and before `var app = builder.Build();`), add the versioning services:
> 
> ```csharp
> using Asp.Versioning; // Add to the top of the file with your other usings
> 
> builder.Services.AddApiVersioning(options =>
> {
>     options.DefaultApiVersion = new ApiVersion(1, 0);
>     options.AssumeDefaultVersionWhenUnspecified = true;
>     options.ReportApiVersions = true;
>     options.ApiVersionReader = new UrlSegmentApiVersionReader();
> })
> .AddApiExplorer(options =>
> {
>     options.GroupNameFormat = "'v'VVV";
>     options.SubstituteApiVersionInUrl = true;
> });
> ```
> 
> **Core Versioning Configuration Actions Explained:**
> * `DefaultApiVersion`: Establishes the fallback system version fallback parameter assigned when a consumer client omits versions.
> * `AssumeDefaultVersionWhenUnspecified`: Controls whether unversioned endpoints (like `/api/courses`) are accepted natively. Leave enabled during system migrations.
> * `ReportApiVersions`: Automatically injects an `api-supported-versions: 1.0` tracking metadata key header directly into all HTTP response payloads.
> * `UrlSegmentApiVersionReader`: Forces the routing engine to parse target version routing identifiers directly out of URL patterns (`/api/v1/...`).
> * `GroupNameFormat = "'v'VVV"` & `SubstituteApiVersionInUrl = true`: Instructs the Scalar discovery engine to map and generate `v1` and `v2` instances as completely separate interactive documentation files.

> [!NOTE]
> **Step 2: Create the Frozen V1 Controller**
> 
> The V1 implementation represents your legacy production contract—treat it as a frozen system dependency where fields are never renamed, dropped, or altered.
> 
> Create the file `TmsApi.Api/Controllers/V1/CoursesController.cs`:
> ```csharp
> using Asp.Versioning;
> using Microsoft.AspNetCore.Mvc;
> using Microsoft.EntityFrameworkCore;
> 
> namespace TmsApi.Api.Controllers.V1;
> 
> [ApiController]
> [Route("api/v{version:apiVersion}/courses")]
> [ApiVersion("1.0")]
> public class CoursesController(TmsDbContext context) : ControllerBase
> {
>     [HttpGet]
>     public async Task<IActionResult> GetCourses(
>         [FromQuery] int page = 1,
>         [FromQuery] int pageSize = 20,
>         CancellationToken ct = default)
>     {
>         page = Math.Max(1, page);
>         pageSize = Math.Clamp(pageSize, 1, 50);
> 
>         var baseQuery = context.Courses.AsNoTracking();
>         var totalCount = await baseQuery.CountAsync(ct);
> 
>         var items = await baseQuery
>             .OrderBy(c => c.Title)
>             .Skip((page - 1) * pageSize)
>             .Take(pageSize)
>             .Select(c => new
>             {
>                 c.Id,
>                 c.Code,
>                 c.Title,
>                 c.MaxCapacity,
>                 EnrollmentCount = c.Enrollments.Count
>             })
>             .ToListAsync(ct);
> 
>         var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
> 
>         return Ok(new
>         {
>             items,
>             totalCount,
>             page,
>             pageSize,
>             totalPages,
>             hasNext = page < totalPages,
>             hasPrevious = page > 1
>         });
>     }
> }
> ```
> *Verification Check:* Execute `dotnet build` inside your environment terminal window. The application solution must compile flawlessly with no route generation warnings or namespace collisions.
#### Critical Architecture Nuances
* **Namespace Isolation:** Place V1 and V2 course controllers in different .NET namespaces so they remain two distinct controller types. The routing infrastructure relies on `[ApiVersion("1.0")]` vs `[ApiVersion("2.0")]` combined with the tokenized `v{version:apiVersion}` route parameters to resolve requests to the correct class type.
* **Flexible Route Templates:** The `[Route("api/v{version:apiVersion}/courses")]` template uses the apiVersion route constraint registered by `AddApiVersioning`. Do not hard-code strings like `[Route("api/v1/courses")]` directly onto your classes; otherwise, every new iteration forces you to write redundant duplicate controllers for the same base resource.
* **Catalog Compliance:** The list actions preserve the classic API contract for catalogs: datasets and paging metadata sit at the JSON root, and every row item object carries `id`, `code`, `title`, `maxCapacity`, and `enrollmentCount` to ensure front-end clients remain stable.

> [!NOTE]
> **Step 3: Create the Enriched V2 Controller**
> 
> V2 introduces the enriched hypermedia envelope structure: rows live inside the `data` array, paging properties occupy the `meta` block, and discovery hints populate the `links` object.
> 
> Create `TmsApi.Api/Controllers/V2/CoursesController.cs`:
> ```csharp
> using Asp.Versioning;
> using Microsoft.AspNetCore.Mvc;
> using Microsoft.EntityFrameworkCore;
> 
> namespace TmsApi.Api.Controllers.V2;
> 
> [ApiController]
> [Route("api/v{version:apiVersion}/courses")]
> [ApiVersion("2.0")]
> public class CoursesController(TmsDbContext context) : ControllerBase
> {
>     [HttpGet]
>     public async Task<IActionResult> GetCourses(
>         [FromQuery] int page = 1,
>         [FromQuery] int pageSize = 20,
>         CancellationToken ct = default)
>     {
>         page = Math.Max(1, page);
>         pageSize = Math.Clamp(pageSize, 1, 50);
> 
>         var baseQuery = context.Courses.AsNoTracking();
>         var totalCount = await baseQuery.CountAsync(ct);
> 
>         var rows = await baseQuery
>             .OrderBy(c => c.Title)
>             .Skip((page - 1) * pageSize)
>             .Take(pageSize)
>             .Select(c => new
>             {
>                 c.Id,
>                 c.Title,
>                 c.Code,
>                 c.MaxCapacity,
>                 EnrollmentCount = c.Enrollments.Count
>             })
>             .ToListAsync(ct);
> 
>         var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
>         var hasNext = page < totalPages;
>         var hasPrevious = page > 1;
> 
>         return Ok(new
>         {
>             data = rows,
>             meta = new
>             {
>                 totalCount,
>                 page,
>                 pageSize,
>                 totalPages,
>                 hasNext,
>                 hasPrevious
>             },
>             links = new
>             {
>                 self = $"/api/v2/courses?page={page}&pageSize={pageSize}",
>                 next = hasNext 
>                     ? $"/api/v2/courses?page={page + 1}&pageSize={pageSize}" 
>                     : (string?)null,
>                 prev = hasPrevious 
>                     ? $"/api/v2/courses?page={page - 1}&pageSize={pageSize}" 
>                     : (string?)null,
>                 enroll = "/api/v2/enrollments"
>             }
>         });
>     }
> }
> ```
> 
> **Execution & Verification Loop:**
> 1. Launch the API from your terminal window:
>    ```bash
>    dotnet run --project TmsApi.Api
>    ```
> 2. Open a separate terminal and issue concurrent testing scripts:
>    ```bash
>    curl -i https://localhost:5001/api/v1/courses
>    curl -i https://localhost:5001/api/v2/courses
>    ```
> *Expected Verification State:*
> * `/api/v1/courses` delivers a root object holding an `items` array plus root-level pagination fields.
> * `/api/v2/courses` delivers an envelope grouping objects into distinct `data`, `meta`, and `links` objects.
> * Both HTTP response headers must expose the global key: `api-supported-versions: 1.0, 2.0`.
> 
> *Troubleshooting Note:* An `AmbiguousMatchException` at startup means your endpoints share a namespace path; separate them into distinct V1/V2 folders. If V1 throws a `404 Not Found`, your variable constraints are mistyped or `SubstituteApiVersionInUrl = true` was omitted from your configuration block.

> [!NOTE]
> **Step 4: Mark V1 as Deprecated via HTTP Headers**
> 
> Industry-standard APIs leverage descriptive metadata headers directly in the protocol stream to notify consumers of timeline deprecations:
> * `Deprecation: true`: Signals the version is officially deprecated (IETF draft).
> * `Sunset: <RFC 7231 date>`: Denotes the explicit date the endpoint stops responding (RFC 8594).
> * `Link: <url>; rel="successor-version"`: Points clients toward the migration destination path (RFC 5988).
> 
> Create a global middleware component at `TmsApi.Api/Middleware/V1DeprecationMiddleware.cs`:
> ```csharp
> namespace TmsApi.Api.Middleware;
> 
> public class V1DeprecationMiddleware(RequestDelegate next)
> {
>     private static readonly DateTimeOffset SunsetDate = 
>         new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
> 
>     public async Task InvokeAsync(HttpContext context)
>     {
>         context.Response.OnStarting(() =>
>         {
>             if (context.Request.Path.StartsWithSegments("/api/v1"))
>             {
>                 context.Response.Headers["Deprecation"] = "true";
>                 context.Response.Headers["Sunset"] = SunsetDate.ToString("R");
>                 context.Response.Headers["Link"] = 
>                     $"<{context.Request.Scheme}://{context.Request.Host}/api/v2{context.Request.Path.Value?[7..]}>; rel=\"successor-version\"";
>             }
>             return Task.CompletedTask;
>         });
> 
>         await next(context);
>     }
> }
> ```
> 
> Register it inside `Program.cs` before mapping endpoint behaviors:
> ```csharp
> app.UseMiddleware<V1DeprecationMiddleware>();
> ```
> *Design Note: We choose a global middleware instead of isolated action attributes so that every V1 route inherits the retirement policy automatically. We leverage `Response.OnStarting` because it triggers at the latest possible junction before headers flush, allowing you to intercept payload states safely.*
> 
> **Header Inspection Verification:**
> Execute your cURL verification scripts against both contract versions:
> ```bash
> curl -i https://localhost:5001/api/v1/courses
> ```
> *Expected V1 Response Headers:*
> ```text
> HTTP/1.1 200 OK
> Content-Type: application/json
> Deprecation: true
> Sunset: Thu, 31 Dec 2026 00:00:00 GMT
> Link: <https://localhost:5001/api/v2/courses>; rel="successor-version"
> api-supported-versions: 1.0, 2.0
> ```
> ```bash
> curl -i https://localhost:5001/api/v2/courses
> ```
> *Expected V2 Response Headers:* Confirm that the V2 response stream does **NOT** contain `Deprecation`, `Sunset`, or `Link` headers. If they leak into V2, fix the path routing check inside your `StartsWithSegments("/api/v1")` middleware logic.

> [!NOTE]
> **Step 5: Write a One-Page Versioning Policy**
> 
> Create a document named `docs/api-versioning-policy.md` inside your repository. Write a concise, one-page guide covering these five operational items:
> 
> 1. **Breaking Changes Definitions:** Removing fields, renaming parameters, changing HTTP status codes, tightening model data annotations, or altering default sorting behavior.
> 2. **Additive (Non-Breaking) Changes:** Adding optional payload fields, creating new endpoint routes, or exposing optional query tokens.
> 3. **Sunset Windows:** The minimum timeline version streams stay active after a successor release (e.g., a minimum commitment of 6 months).
> 4. **Communication Pipelines:** Day-one protocol header stamps (`Deprecation`/`Sunset`/`Link`), unified repository CHANGELOG tracking entries, targeted down-stream developer notification emails, and calendar invite placeholders for final version turn-offs.
> 5. **Version Skipping Rules:** Confirming that skipping versions (e.g., migrating directly from V1 to V3) is fully supported without forcing step-by-step intermediate upgrades.
> 
> *Policy Target Check:* A peer teammate must be able to parse this file in under three minutes and instantly categorize whether a proposed schema update is breaking or additive. Keep it short, direct, and completely free of text decoration.
