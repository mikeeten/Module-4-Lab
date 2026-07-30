### Exercise 4: Pagination, Filtering, and the Audit Filter (LO 6.4)

**Context:** Fetching data unconstrained degrades database performance as tables scale up over time. You will make pagination mandatory with capped sizes, a stable sort criteria, and a `PagedResponse<T>` shape that frontend frameworks like Angular can render cleanly. Then, you will register a global `AuditLogFilter` to isolate cross-cutting concerns outside of your controller actions.

This exercise has four interdependent parts. Proceed in order: Part B depends on Part A’s types, Part C depends on Part B’s controller action, and Part D leverages the configured pipelines to yield infrastructure telemetry.

> [!NOTE]
> **Part A: Define the Pagination Data Contracts**
> 
> Create `Dtos/PagedRequest.cs` to safely parse and clamp query string properties:
> ```csharp
> namespace Tms.Api.Dtos;
> 
> public record PagedRequest
> {
>     private const int MaxPageSize = 50;
>     private int _pageSize = 20;
> 
>     public int Page { get; init; } = 1;
> 
>     public int PageSize
>     {
>         get => _pageSize;
>         init => _pageSize = value < 1 ? 20 : value > MaxPageSize ? MaxPageSize : value;
>     }
> 
>     public string? Search { get; init; }
>     public string OrderBy { get; init; } = "Title";
>     public bool Descending { get; init; }
> }
> ```
> 
> Create `Dtos/PagedResponse.cs` to model the unified collection response container:
> ```csharp
> namespace Tms.Api.Dtos;
> 
> public record PagedResponse<T>
> {
>     public required IReadOnlyList<T> Items { get; init; }
>     public required int TotalCount { get; init; }
>     public required int Page { get; init; }
>     public required int PageSize { get; init; }
> 
>     public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
>     public bool HasPrevious => Page > 1;
>     public bool HasNext => Page < TotalPages;
> }
> ```
> *Production API Patterns Implemented:* 
> * **Clamped Size Gates:** Single source of truth constants prevent system resource depletion by mapping oversized requests (like `?pageSize=10000`) straight down to a limit of `50`.
> * **Computed Properties:** Boolean flags (`HasNext`, `HasPrevious`) are calculated dynamically within public get accessors so consumer applications can toggle pagination buttons instantly.

> [!NOTE]
> **Part B: Add the Paginated GET Action**
> 
> Open `Controllers/CoursesController.cs` and insert this query action alongside your single item lookups:
> ```csharp
> [HttpGet]
> public async Task<IActionResult> GetCourses([FromQuery] PagedRequest request, CancellationToken ct)
> {
>     var result = await courseService.GetCoursesAsync(request, ct);
>     return Ok(result);
> }
> ```
> *Design Note: The `[FromQuery]` attribute binds routing parameters directly from query-string strings (e.g., `?page=2&pageSize=10`). Without it, the framework default maps from the body, which violates REST constraints.*

> [!NOTE]
> **Part C: Implement GetCoursesAsync in the Service**
> 
> Extend the service contract definition inside `Services/ICourseService.cs`:
> ```csharp
> public interface ICourseService
> {
>     Task<CourseResponseDto?> GetByIdAsync(int id, CancellationToken ct);
>     Task<CourseResponseDto> CreateAsync(CreateCourseRequest request, CancellationToken ct);
>     Task<bool> CodeExistsAsync(string code, CancellationToken ct);
>     Task<PagedResponse<CourseResponseDto>> GetCoursesAsync(PagedRequest request, CancellationToken ct);
> }
> ```
> 
> Open `Services/CourseService.cs` and review the tasks required to assemble your translation logic block. Computing your query counts *after* using skip triggers a strict evaluation error:
> ```csharp
> public async Task<PagedResponse<CourseResponseDto>> GetCoursesAsync(PagedRequest request, CancellationToken ct)
> {
>     // TODO 1: Start with a no-tracking IQueryable<Course>:
>     // IQueryable<Course> query = context.Courses.AsNoTracking();
>     
>     // TODO 2: If request.Search has a value, append a Where clause:
>     // query = query.Where(c => EF.Functions.ILike(c.Title, \("\%{request.Search}\%") \vert{}\vert{} EF.Functions.ILike(c.Code, \)"%{request.Search}%"));
>     // Note: ILike performs a case-insensitive search natively on PostgreSQL.
>     
>     // TODO 3: Count BEFORE paging:
>     // var totalCount = await query.CountAsync(ct);
>     // Always execute Count before applying Skip/Take to measure the total dataset size rather than the slice.
>     
>     // TODO 4: Apply OrderBy, then Skip/Take, then Select projection.
>     // Branch on request.OrderBy in { "Title", "Code", "MaxCapacity" } and apply Descending if requested.
>     // Fallback safely to "Title" if unknown sorting keys arrive to prevent un-translatable tree crashes.
>     
>     // TODO 5: Materialise:
>     // var items = await sortedQuery
>     //     .Skip((request.Page - 1) * request.PageSize)
>     //     .Take(request.PageSize)
>     //     .Select(c => new CourseResponseDto(c.Id, c.Code, c.Title, c.MaxCapacity, c.Enrollments.Count))
>     //     .ToListAsync(ct);
>     
>     // TODO 6: Return new PagedResponse<CourseResponseDto> { Items = items, TotalCount = totalCount, Page = request.Page, PageSize = request.PageSize };
>     
>     throw new NotImplementedException();
> }
> ```
> *Note on SQL Telemetry:* A properly mapped pipeline generates exactly two logs: one `SELECT COUNT(*)` block and one structured statement containing `LIMIT` and `OFFSET` clauses. If your console fires 26 updates, your projection logic is leaking data structures out of database RAM into your server memory.

> [!NOTE]
> **Part D: Add the Global Audit Filter**
> 
> Cross-cutting operations belong in isolated infrastructure filters rather than being duplicated inside every manual action method. 
> 
> Create `Filters/AuditLogFilter.cs`:
> ```csharp
> using Microsoft.AspNetCore.Mvc.Filters;
> 
> namespace Tms.Api.Filters;
> 
> public class AuditLogFilter(ILogger<AuditLogFilter> logger) : IActionFilter
> {
>     public void OnActionExecuting(ActionExecutingContext context)
>     {
>         var route = context.HttpContext.Request.Path;
>         var method = context.HttpContext.Request.Method;
>         logger.LogInformation("TMS API call: {Method} {Route}", method, route);
>     }
> 
>     public void OnActionExecuted(ActionExecutedContext context)
>     {
>         var status = context.HttpContext.Response.StatusCode;
>         logger.LogInformation("TMS API response: {StatusCode}", status);
>     }
> }
> ```
> 
> Register the instance globally inside your `Program.cs` composition pipeline block:
> ```csharp
> builder.Services.AddControllers(options =>
> {
>     options.Filters.Add<AuditLogFilter>();
> });
> ```
> *Design Note: Using the generic `Add<T>()` registration pattern ensures the service container successfully maps and injects `ILogger<AuditLogFilter>` arguments for you automatically.*

#### Step 5: Verification and Target Integration Matrix

| Step | Action | Expected Status | Expected Body / Observation |
| :--- | :--- | :--- | :--- |
| **1** | **GET** `/api/courses?page=1&pageSize=10` | `200 OK` | `items.length == 10`, `totalCount == 25`, `totalPages == 3`, `hasNext == true`, `hasPrevious == false` |
| **2** | **GET** `/api/courses?page=3&pageSize=10` | `200 OK` | `items.length == 5`, `totalCount == 25`, `hasNext == false`, `hasPrevious == true` |
| **3** | **GET** `/api/courses?pageSize=9999` | `200 OK` | `pageSize == 50` inside the response body payload (confirms the internal constraints clamped the value). |
| **4** | **GET** `/api/courses?search=fund` | `200 OK` | One specific course array element matches: `CSE-101 Web Development Fundamentals`, `totalCount == 1`. |
| **5** | **GET** `/api/courses?orderBy=Code&descending=true&pageSize=10` | `200 OK` | Items are successfully sorted descending according to code values (`UX-201`, `UX-101`, etc.). |
