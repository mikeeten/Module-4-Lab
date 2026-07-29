### Exercise 2: DTOs and Input Validation (LO 6.2)

**Context:** Two issues hit during a peer review of Exercise 1. First, the `Course` entity has an `Enrollments` navigation property; returning that to the wire produces a circular reference crash the moment a course has even one enrollment. Second, an admin clicked through Scalar and successfully created a course with an empty title—the API accepted whatever JSON arrived. Fix both with a DTO firewall and Data Annotations.

> [!NOTE]
> **Step 1: Define the Response DTO**
> 
> Create `Dtos/CourseResponseDto.cs`:
> ```csharp
> namespace Tms.Api.Dtos;
> 
> public record CourseResponseDto(
>     int Id,
>     string Code,
>     string Title,
>     int MaxCapacity,
>     int EnrollmentCount);
> ```
> *Design Note: A record is the right shape here. DTOs are immutable value containers, and the positional syntax keeps the type to a single line. EnrollmentCount is computed at the query boundary, so the wire format never includes a navigation property.*

> [!NOTE]
> **Step 2: Define the Request DTO with Validation**
> 
> Create `Dtos/CreateCourseRequest.cs`:
> ```csharp
> using System.ComponentModel.DataAnnotations;
> 
> namespace Tms.Api.Dtos;
> 
> public record CreateCourseRequest
> {
>     [Required, RegularExpression(@"^[A-Z]{3}-\d{3}\$",
>         ErrorMessage = "Code must follow the pattern XXX-000 (e.g., CSE-101).")]
>     public required string Code { get; init; }
> 
>     [Required, MaxLength(200)]
>     public required string Title { get; init; }
> 
>     [Range(1, 200)]
>     public int MaxCapacity { get; init; }
> }
> ```
> *Design Note: The required modifier and init accessors are the modern C# pattern: the compiler refuses to construct a CreateCourseRequest without Code and Title, but neither field can be reassigned after binding. The `[ApiController]` attribute wires up automatic validation.*

> [!NOTE]
> **Step 3: Update the Service Contract and Projection**
> 
> Update the service interface `Services/ICourseService.cs` to return and accept them:
> ```csharp
> using Tms.Api.Dtos;
> 
> namespace Tms.Api.Services;
> 
> public interface ICourseService
> {
>     Task<CourseResponseDto?> GetByIdAsync(int id, CancellationToken ct);
>     Task<CourseResponseDto> CreateAsync(CreateCourseRequest request, CancellationToken ct);
> }
> ```
> 
> Open `Services/CourseService.cs`. Update its signature and replace its method bodies to map from/to these DTOs:
> ```csharp
> public Task<CourseResponseDto?> GetByIdAsync(int id, CancellationToken ct) =>
>     context.Courses
>         .AsNoTracking()
>         .Where(c => c.Id == id)
>         .Select(c => new CourseResponseDto(
>             c.Id, c.Code, c.Title, c.MaxCapacity, c.Enrollments.Count))
>         .FirstOrDefaultAsync(ct);
> ```
> *Production Optimization:* `AsNoTracking()` ensures read paths skip change tracking to save CPU and memory. The `Select(...)` projection translates `c.Enrollments.Count` into a SQL `COUNT(*)` subquery, preventing every enrollment row from loading into memory.
> 
> For the create path, insert the entity, save, then re-query through `GetByIdAsync` so the response uses the same projection:
> ```csharp
> public async Task<CourseResponseDto> CreateAsync(CreateCourseRequest request, CancellationToken ct)
> {
>     var course = new Course
>     {
>         Code = request.Code,
>         Title = request.Title,
>         MaxCapacity = request.MaxCapacity
>     };
>     
>     context.Courses.Add(course);
>     await context.SaveChangesAsync(ct);
>     logger.LogInformation("Created course {CourseId} ({Code})", course.Id, course.Code);
>     
>     return (await GetByIdAsync(course.Id, ct))!;
> }
> ```
> *Design Note: The null forgiveness operator (`!`) on the return value is safe here because we just inserted the row and saved it. The log line uses structured metrics to create a single info log per write.*

> [!NOTE]
> **Step 4: Refactor the Controller to Use DTOs**
> 
> Open `Controllers/CoursesController.cs` and refactor it to accept and return the DTOs instead of raw entities. Make sure to import `using Tms.Api.Dtos;`:
> ```csharp
> using Microsoft.AspNetCore.Mvc;
> using Tms.Api.Dtos;
> using Tms.Api.Services;
> 
> namespace Tms.Api.Controllers;
> 
> [ApiController]
> [Route("api/courses")]
> public class CoursesController(ICourseService courseService) : ControllerBase
> {
>     [HttpGet("{id:int}", Name = nameof(GetCourseById))]
>     public async Task<IActionResult> GetCourseById(int id, CancellationToken ct)
>     {
>         var course = await courseService.GetByIdAsync(id, ct);
>         return course is not null ? Ok(course) : NotFound();
>     }
> 
>     [HttpPost]
>     public async Task<IActionResult> CreateCourse(CreateCourseRequest request, CancellationToken ct)
>     {
>         var result = await courseService.CreateAsync(request, ct);
>         return CreatedAtAction(nameof(GetCourseById), new { id = result.Id }, result);
>     }
> }
> ```
> *Design Note: By binding to CreateCourseRequest, the `[ApiController]` attribute automatically triggers model validation against the Data Annotations you set in Step 2.*

#### Step 5: Verification and Testing Matrix

| Step | Action | Expected Status | Expected Body |
| :--- | :--- | :--- | :--- |
| **1** | **POST** `/api/courses` with body: `{}` | `400 Bad Request` | `ValidationProblemDetails` JSON with errors for `Code`, `Title`, and `MaxCapacity` field arrays. |
| **2** | **POST** `/api/courses` with body:<br>`{ "code": "abc", "title": "x", "maxCapacity": 9999 }` | `400 Bad Request` | Validation errors: `errors.Code` mentions the `XXX-000` pattern constraint; `errors.MaxCapacity` mentions the `1–200` range limit. |
| **3** | **POST** `/api/courses` with body:<br>`{ "code": "CSE-102", "title": "TypeScript Essentials", "maxCapacity": 25 }` | `201 Created` | `{ "id": 2, "code": "CSE-102", "title": "TypeScript Essentials", "maxCapacity": 25, "enrollmentCount": 0 }` |
| **4** | **GET** `/api/courses/{id}` from step 3 | `200 OK` | The same DTO shape returned in step 3—crucially with no enrollments array, no `isDeleted` flag, and no database navigation properties. |

* **Acceptance Criteria Check:** If your HTTP response payload includes any property that is not explicitly declared on `CourseResponseDto`, your service layer is still leaking a core entity somewhere. Trace the execution path and ensure you project using `.Select()` before returning values to the HTTP layer.
