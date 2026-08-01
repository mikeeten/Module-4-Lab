### Exercise 7: Data Shaping and HATEOAS with Whitelist Security (LO 7.8)

**Context:** Instructors at training centres use tablets on slow 3G connections. The course listing endpoint returns 20 fields per course. For the roster dropdown picker, they only need `id` and `title`. Downloading the rest is wasted bandwidth, slow UX, and most importantly, a chance to leak fields that should never have left the database. You will implement Data Shaping with a field whitelist so that the day someone adds a `Course.InternalNotes` property, no client can ever request it. HATEOAS links go on top, scoped honestly: `self`, `next`, `prev`, plus exactly one action link.

#### The Security Boundary: Read Before Coding
Reflection-based shaping is dangerous if you ever point it at an EF entity. A `Student` entity may legitimately carry `PasswordHash`, `EmailVerificationToken`, or `InternalNotes` fields used internally that must never appear in an API response. The two non-negotiable rules:
1. **Shape DTOs Only:** Never call `ShapeData` on `Course`, `Student`, or any EF entity directly. Shape `CourseDto`, `StudentDto`, etc., types that already exclude internal fields by design.
2. **Whitelist the Field Names:** Even on a DTO, a typo (`?fields=isAdmin`) should return a `400 Bad Request`, not silently include `IsAdmin = false`. Maintain a static `HashSet<string>` per DTO of “what callers may request.”

If you forget either rule, Data Shaping is a CVE waiting to happen. With both rules, it is a clean and useful feature.

> [!NOTE]
> **Step 1: Add the Shaping Utility with a Per-DTO Whitelist**
> 
> Create `TmsApi.Application/Utilities/DataShaper.cs`:
> ```csharp
> using System.Reflection;
> 
> namespace TmsApi.Application.Utilities;
> 
> public static class DataShaper
> {
>    public static IEnumerable<Dictionary<string, object?>> ShapeData<T>(
>        this IEnumerable<T> source,
>        string? fields,
>        ISet<string> allowedFields)
>    {
>        var properties = typeof(T)
>            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
>            .Where(p => allowedFields.Contains(p.Name, StringComparer.OrdinalIgnoreCase))
>            .ToList();
> 
>        if (string.IsNullOrWhiteSpace(fields))
>            return source.Select(e => properties.ToDictionary(
>                p => p.Name, p => p.GetValue(e)));
> 
>        var requested = fields
>            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
>            .ToList();
> 
>        var unknown = requested
>            .Where(f => !allowedFields.Contains(f, StringComparer.OrdinalIgnoreCase))
>            .ToList();
> 
>        if (unknown.Count > 0)
>            throw new BadRequestException(
>                \$"Unknown field(s): {string.Join(", ", unknown)}. " +
>                \$"Allowed fields: {string.Join(", ", allowedFields)}.");
> 
>        var picked = properties
>            .Where(p => requested.Contains(p.Name, StringComparer.OrdinalIgnoreCase))
>            .ToList();
> 
>        return source.Select(e => picked.ToDictionary(
>            p => p.Name, p => p.GetValue(e)));
>    }
> }
> ```
> *Design Note: The `allowedFields` set is an explicit input rather than being dynamically derived from reflection on the fly. This stops future refactors from silently widening the API exposure interface. Returning a `Dictionary<string, object?>` per item allows `System.Text.Json` to produce cleanly named JSON properties without dynamic serialization performance costs.*

> [!NOTE]
> **Step 2: Define the Whitelist Next to the DTO**
> 
> Add to wherever `CourseDto` lives, for example, `TmsApi.Application/DTOs/CourseDto.cs`:
> ```csharp
> namespace TmsApi.Application.DTOs;
> 
> public record CourseDto(
>    int Id,
>    string Code,
>    string Title,
>    int MaxCapacity,
>    int EnrollmentCount);
> 
> public static class CourseDtoFields
> {
>    public static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
>    {
>        nameof(CourseDto.Id),
>        nameof(CourseDto.Code),
>        nameof(CourseDto.Title),
>        nameof(CourseDto.MaxCapacity),
>        nameof(CourseDto.EnrollmentCount)
>    };
> }
> ```
> *Design Note: Using `nameof(...)` makes the whitelist completely refactor-safe. If you rename a property, the compiler prompts an update; if you remove a field, a compilation error ensures it is removed from the whitelist.*

> [!NOTE]
> **Step 3: JsonIgnore Fields That Must Never Escape**
> 
> For any DTO wrapping sensitive concepts, mark fields you never want serialized even if shaping logic is inadvertently bypassed:
> ```csharp
> using System.Text.Json.Serialization;
> 
> public record StudentDto(int Id, string FullName, string Email)
> {
>    [JsonIgnore] public string? InternalNotes { get; init; }
> }
> ```
> *Design Note: This provides belt-and-braces security. If a future controller forgets to trigger `ShapeData` and serializes the DTO directly, `[JsonIgnore]` acts as a final firewall to hide sensitive values.*

> [!NOTE]
> **Step 4: Add HATEOAS Link Generation (Honest Scope)**
> 
> Create `TmsApi.Application/DTOs/LinkDto.cs`:
> ```csharp
> namespace Tms.Api.Dtos; // Aligned with the solution domain contract
> 
> public record LinkDto(string Href, string Rel, string Method);
> ```
> *Design Note: Real REST APIs that adopt HATEOAS keep the link set small: `self`, `next`, and `prev` for collections, plus exactly one transition action link per resource. Decoupling the client from URL structure is the objective; replacing internal routing with hypermedia is not.*

> [!NOTE]
> **Step 5: Update the V2 Courses Controller**
> 
> Integrate the data shaping utilities and hyperlinks directly into your `Controllers/V2/CoursesController.cs`:
> ```csharp
> [HttpGet]
> public async Task<IActionResult> GetCourses(
>    [FromQuery] string? fields,
>    [FromQuery] PagedRequest paging,
>    CancellationToken ct)
> {
>    var courses = await mediator.Send(new GetCoursesQuery(paging), ct);
> 
>    var shaped = courses.Items.ShapeData(fields, CourseDtoFields.Allowed);
> 
>    var links = new List<LinkDto>
>    {
>        new(Url.Action(nameof(GetCourses), new { page = courses.Page, fields })!, "self", "GET")
>    };
>    if (courses.HasNext)
>        links.Add(new(Url.Action(nameof(GetCourses), new { page = courses.Page + 1, fields })!, "next", "GET"));
>    if (courses.HasPrevious)
>        links.Add(new(Url.Action(nameof(GetCourses), new { page = courses.Page - 1, fields })!, "prev", "GET"));
> 
>    return Ok(new
>    {
>        Data = shaped,
>        Meta = new
>        {
>            courses.TotalCount, courses.Page, courses.TotalPages,
>            courses.HasNext, courses.HasPrevious
>        },
>        Links = links
>    });
> }
> 
> [HttpGet("{code}")]
> public async Task<IActionResult> GetCourse(string code, CancellationToken ct)
> {
>    var course = await mediator.Send(new GetCourseQuery(code), ct);
>    if (course is null) return NotFound();
> 
>    return Ok(new
>    {
>        Data = course,
>        Links = new[]
>        {
>            new LinkDto(Url.Action(nameof(GetCourse), new { code })!, "self", "GET"),
>            new LinkDto(Url.Action("Enroll", "Enrollments", new { courseCode = code })!, "enroll", "POST")
>        }
>    });
> }
> ```

#### Step 6: Test and Verify Security Constraints
Launch your environment and verify input parsing constraints across your shell console layouts:

**1. Full Query Response Verification (Default Whitelist):**
```bash
curl https://localhost:5001/api/v2/courses
```

**2. Shaped Query Response Verification (Requesting `id` and `title` Only):**
```bash
curl "https://localhost:5001/api/v2/courses?fields=id,title"
```

**3. Malicious / Invalid Field Manipulation Probing:**
```bash
curl -i "https://localhost:5001/api/v2/courses?fields=id,passwordHash"
curl -i "https://localhost:5001/api/v2/courses?fields=id,internalNotes"
```
*Expected Verification State:* Queries 1 and 2 return clean JSON properties mapped precisely to your inputs. Query 3 must be blocked immediately, returning an HTTP `400 Bad Request` holding your custom `BadRequestException` validation detail payload instead of passing arbitrary property parameters to the compiler.
