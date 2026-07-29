### Exercise 1: Your First REST Controller (LO 6.1)

**Context:** The TMS needs `GET /api/courses/{id}` to fetch a single course and `POST /api/courses` to create one. Both endpoints must return the correct REST status codes, accept a `CancellationToken`, and live behind a thin controller that contains no business logic.

> [!NOTE]
> **Step 1: Define Your Read-Side Service Contract**
> 
> Real .NET teams do not let controllers reach into `DbContext` directly. They place a service layer between the controller and persistence so business rules can be tested in isolation, keeping the controller focused strictly on HTTP concerns.
> 
> **Service Interface (`Services/ICourseService.cs`):**
> ```csharp
> using Tms.Api.Entities;
> 
> namespace Tms.Api.Services;
> 
> public interface ICourseService
> {
>     Task<Course?> GetByIdAsync(int id, CancellationToken ct);
>     Task<Course> CreateAsync(Course course, CancellationToken ct);
> }
> ```
> 
> **Service Implementation (`Services/CourseService.cs`):**
> ```csharp
> using Microsoft.EntityFrameworkCore;
> using Tms.Api.Data;
> using Tms.Api.Entities;
> 
> namespace Tms.Api.Services;
> 
> public class CourseService(TmsDbContext context, ILogger<CourseService> logger) : ICourseService
> {
>     public async Task<Course?> GetByIdAsync(int id, CancellationToken ct)
>     {
>         // TODO 1: Use context.Courses.AsNoTracking()
>         // and return FirstOrDefaultAsync(c => c.Id == id, ct).
>         throw new NotImplementedException();
>     }
> 
>     public async Task<Course> CreateAsync(Course course, CancellationToken ct)
>     {
>         // TODO 2: Add course to context.Courses,
>         // SaveChangesAsync(ct), log info, and return the created course.
>         throw new NotImplementedException();
>     }
> }
> ```
> *Design Note: Primary-constructor DI for dependencies, `ILogger<CourseService>` for logging at the service boundary, and `CancellationToken` support are built in on every async method.*

> [!NOTE]
> **Step 2: Register the Service in Program.cs**
> 
> Above `var app = builder.Build();`, register the service as scoped (matching the lifetime of `TmsDbContext` to preserve the unit-of-work boundary per request):
> ```csharp
> builder.Services.AddScoped<ICourseService, CourseService>();
> ```
> *Why scoped? Registering it as a singleton would capture the DbContext instance forever and crash the application on subsequent requests. Registering it as transient would cause unnecessary allocations per request.*

> [!NOTE]
> **Step 3: Create the Controller**
> 
> Create `Controllers/CoursesController.cs` inside your API project:
> ```csharp
> using Microsoft.AspNetCore.Mvc;
> using Tms.Api.Entities;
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
>         // TODO 3: Call courseService.GetByIdAsync(id, ct).
>         // Return Ok(course) when the result is not null.
>         // Return NotFound() when the result is null.
>         throw new NotImplementedException();
>     }
> 
>     [HttpPost]
>     public async Task<IActionResult> CreateCourse(Course course, CancellationToken ct)
>     {
>         // TODO 4: Call courseService.CreateAsync(course, ct).
>         // Return CreatedAtAction(nameof(GetCourseById), new { id = result.Id }, result).
>         // CreatedAtAction sets the Location header automatically.
>         throw new NotImplementedException();
>     }
> }
> ```
> 
> **Production API Best Practices Implemented:**
> * `[Route("api/courses")]`: Plural noun with no action verbs.
> * `{id:int}`: Route constraints fail fast at the routing layer, returning an immediate `404` for invalid inputs (like `/api/courses/abc`).
> * `Name = nameof(GetCourseById)`: Names the route explicitly so future HATEOAS self-links remain refactor-safe.

#### Step 4: Verification and API Endpoint Evaluation

1. **Compile:** Run the API. The build must succeed with the `NotImplementedException` placeholders intact.
2. **Explore:** Navigate to `https://localhost:<port>/scalar/v1` to confirm that `GET /api/courses/{id}` and `POST /api/courses` appear inside the interactive Scalar dashboard documentation page.
3. **Execute:** Once you complete **TODO 3** and **TODO 4**, exercise your endpoints using the sequence below:

| Step | Action | Expected Status | Expected Body / Header |
| :--- | :--- | :--- | :--- |
| **1** | **POST** `/api/courses` with body:<br>`{ "code": "CSE-101", "title": "Web Development Fundamentals", "maxCapacity": 30 }` | `201 Created` | **Header:** `Location: /api/courses/{newId}`<br>**Body:** Contains the created course entity payload |
| **2** | **GET** `/api/courses/{newId}`<br>*(Use the unique ID returned from step 1)* | `200 OK` | `{ "id": 1, "code": "CSE-101", "title": "Web Development Fundamentals", "maxCapacity": 30, "enrollments": [] }` |
| **3** | **GET** `/api/courses/9999`<br>*(Assuming this ID does not exist)* | `404 Not Found` | Empty body or standard framework `ProblemDetails` JSON schema |

* **Common failure (POST returns 200 instead of 201):** You utilized `return Ok(...)` inside your controller action instead of the REST-compliant `return CreatedAtAction(...)` syntax pattern.
* **Common failure (POST returns 201 with no Location header):** The target reference inside your `nameof(...)` compiler statement is mistyped. Confirm it matches your action method name precisely.
