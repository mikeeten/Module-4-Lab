### Exercise 5: HATEOAS Links with LinkGenerator (LO 6.5)

**Context:** Hard-coding sub-resource paths inside client applications creates tight coupling; renaming a routing endpoint breaks front-end components instantly. Hypermedia As The Engine Of Application State (HATEOAS) transitions that boundary to the API: responses include the explicit links client applications should execute next. 

Furthermore, hard-coding strings like `"/api/courses/" + id` inside backend logic duplicates routing layouts and breaks silently during updates. Modern .NET microservices leverage the system `LinkGenerator` engine so resource URLs derive safely from existing pipeline annotations.

> [!NOTE]
> **Step 1: Define the Hypermedia Link Contract**
> 
> Create `Dtos/LinkDto.cs` to model hypermedia metadata:
> ```csharp
> namespace Tms.Api.Dtos;
> 
> public record LinkDto(string Href, string Rel, string Method);
> ```

> [!NOTE]
> **Step 2: Define the Rich Resource Detail Object**
> 
> Create `Dtos/CourseDetailDto.cs`. This complex representation aggregates properties from `CourseResponseDto` while injecting an active hyperlinks array.
> 
> *Note: Collection endpoints continue to serve plain response shapes—injecting rich web graphs into large paged index tables creates unnecessary data payload overhead.*
> ```csharp
> namespace Tms.Api.Dtos;
> 
> public record CourseDetailDto
> {
>     public required int Id { get; init; }
>     public required string Code { get; init; }
>     public required string Title { get; init; }
>     public required int MaxCapacity { get; init; }
>     public required int EnrollmentCount { get; init; }
>     public required IReadOnlyList<LinkDto> Links { get; init; }
> }
> ```

> [!NOTE]
> **Step 3: Inject LinkGenerator into the Controller Infrastructure**
> 
> Update the constructor requirements inside `Controllers/CoursesController.cs` to request the built-in system mapping dependencies:
> ```csharp
> using Microsoft.AspNetCore.Mvc;
> using Microsoft.AspNetCore.Routing;
> using Tms.Api.Dtos;
> using Tms.Api.Services;
> 
> namespace Tms.Api.Controllers;
> 
> [ApiController]
> [Route("api/courses")]
> public class CoursesController(
>     ICourseService courseService,
>     LinkGenerator linkGenerator) : ControllerBase
> {
>     // ... existing actions ...
> }
> ```

> [!NOTE]
> **Step 4: Refactor GetCourseById to Output Hypermedia Contracts**
> 
> Refactor your lookup logic block. Hand-rolling literal path text inside your resource loops triggers validation errors during architecture evaluations:
> ```csharp
> [HttpGet("{id:int}", Name = nameof(GetCourseById))]
> public async Task<IActionResult> GetCourseById(int id, CancellationToken ct)
> {
>     var course = await courseService.GetByIdAsync(id, ct);
>     if (course is null) return NotFound();
> 
>     // TODO 1: Use linkGenerator.GetPathByName(HttpContext, routeName, values) to build each href.
>     // Reference the explicit system action markers:
>     // - nameof(GetCourseById) mapping toward /api/courses/{id}
>     // - nameof(GetEnrollment) mapping toward /api/courses/{courseId}/enrollments/{id}
>     // Note: For collection-level enrollment operations, append Name = "ListCourseEnrollments" 
>     // on the EnrollmentsController GET route or leverage linkGenerator.GetPathByAction.
> 
>     // TODO 2: Build a List<LinkDto> collection containing these exact states:
>     // - { rel: "self", method: "GET", href: GetCourseById with value { id } }
>     // - { rel: "update", method: "PUT", href: GetCourseById with value { id } }
>     // - { rel: "delete", method: "DELETE", href: GetCourseById with value { id } }
>     // - { rel: "enrollments", method: "GET", href: target enrollment collection path }
>     // Conditional state rule execution:
>     // If course.EnrollmentCount < course.MaxCapacity, dynamically include:
>     // - { rel: "enroll", method: "POST", href: target enrollment collection path }
>     
>     // TODO 3: Construct a new CourseDetailDto wrapping your course data plus the links list, then return Ok(detailDto).
>     throw new NotImplementedException();
> }
> ```
> *Production Null-Handling Rule:* `GetPathByName` outputs nullable paths if targeted parameters mismatch structural constraints. Always guarantee and test that your output definitions align to prevent leaking `null` properties across the wire.

#### Step 5: Verification and Hypermedia State Validation

| Step | Action | Expected Status | Expected Body / Observation |
| :--- | :--- | :--- | :--- |
| **1** | **GET** `/api/courses/1`<br>*(Using an available course below capacity)* | `200 OK` | Body fields are populated, alongside a links array containing 5 clean entries (`self`, `update`, `delete`, `enrollments`, `enroll`). |
| **2** | Follow the `enrollments` hyperlink path fetched in step 1 via a secondary **GET** request | `200 OK` | Safely evaluates and loads the underlying enrollment registry collection for that distinct course object. |
| **3** | Append enrollments via **POST** to that course until `EnrollmentCount == MaxCapacity` | `201 Created` | Each individual operation successfully updates the system state counters. |
| **4** | **GET** `/api/courses/{id}` again now that capacity boundaries match | `200 OK` | The links collection drops to exactly `4` entries—the conditional `enroll` relationship link is removed automatically. |
| **5** | Inspect any generated hypermedia string property across your outputs | *Telemetry Check* | The routes must evaluate as a proper application path starting with `/api/courses/...`—never a literal token or `null`. |
