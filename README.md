### Exercise 3: Status Codes and Business Rule Errors (LO 6.3)

**Context:** The Exercise 1 + 2 path handles input validation cleanly but breaks on two business rule failures. First, posting a duplicate course code returns a `500 Internal Server Error` because the unique-index `INSERT` constraint crashes inside `SaveChangesAsync`. Second, when enrolling a student into a full course, the application should return an HTTP `409 Conflict` instead of a system crash. You will fix both issues by checking the rule conditions before the database triggers an exception.

> [!NOTE]
> **Step 1: Add the Duplicate-Code Check to the Service**
> 
> Extend the interface contract `Services/ICourseService.cs`:
> ```csharp
> public interface ICourseService
> {
>     Task<CourseResponseDto?> GetByIdAsync(int id, CancellationToken ct);
>     Task<CourseResponseDto> CreateAsync(CreateCourseRequest request, CancellationToken ct);
>     Task<bool> CodeExistsAsync(string code, CancellationToken ct);
> }
> ```
> 
> Implement the check in `Services/CourseService.cs`:
> ```csharp
> public Task<bool> CodeExistsAsync(string code, CancellationToken ct) =>
>     context.Courses.AsNoTracking().AnyAsync(c => c.Code == code, ct);
> ```
> *Design Note: `AnyAsync` translates directly to `SELECT EXISTS (SELECT 1 ... LIMIT 1)`, which stops execution at the very first matching row on the database engine.*

> [!NOTE]
> **Step 2: Have the Controller Return 409 Conflict**
> 
> In `Controllers/CoursesController.cs`, update your creation action with the business rule pre-check pattern:
> ```csharp
> [HttpPost]
> public async Task<IActionResult> CreateCourse(CreateCourseRequest request, CancellationToken ct)
> {
>     // TODO 1: Call courseService.CodeExistsAsync(request.Code, ct).
>     // If it returns true, return Conflict(new ProblemDetails { ... }) with:
>     // Title = "Course code already exists"
>     // Detail = \$"A course with code '{request.Code}' is already registered."
>     // Status = StatusCodes.Status409Conflict
>     // Note: You do not need a try/catch block here; the framework's ProblemDetails middleware handles exceptions.
>     
>     var result = await courseService.CreateAsync(request, ct);
>     return CreatedAtAction(nameof(GetCourseById), new { id = result.Id }, result);
> }
> ```
> *Anti-Pattern Warning: Avoid returning `200 OK` for error conditions (Status Smokescreen) or returning a `409` status code without a valid `ProblemDetails` body object contractual schema (Missing Contract).*

> [!NOTE]
> **Step 3: Add the Enrollment Architecture Layer**
> 
> Create the input validation model at `Dtos/EnrollStudentRequest.cs`:
> ```csharp
> using System.ComponentModel.DataAnnotations;
> 
> namespace Tms.Api.Dtos;
> 
> public record EnrollStudentRequest
> {
>     [Range(1, int.MaxValue, ErrorMessage = "StudentId must be a positive integer.")]
>     public required int StudentId { get; init; }
> }
> ```
> 
> Create the data output contract at `Dtos/EnrollmentResponseDto.cs`:
> ```csharp
> namespace Tms.Api.Dtos;
> 
> public record EnrollmentResponseDto(
>     int Id,
>     int CourseId,
>     int StudentId,
>     DateTime EnrolledAt);
> ```
> 
> Define the service contract at `Services/IEnrollmentService.cs`:
> ```csharp
> namespace Tms.Api.Services;
> 
> public interface IEnrollmentService
> {
>     Task<EnrollmentResponseDto?> GetByIdAsync(int courseId, int id, CancellationToken ct);
>     Task<EnrollmentResponseDto> CreateAsync(int courseId, EnrollStudentRequest request, CancellationToken ct);
> }
> ```
> 
> Implement the base context mappings within `Services/EnrollmentService.cs`:
> ```csharp
> public class EnrollmentService(TmsDbContext context, ILogger<EnrollmentService> logger) : IEnrollmentService
> {
>     public Task<EnrollmentResponseDto?> GetByIdAsync(int courseId, int id, CancellationToken ct) =>
>         context.Enrollments
>             .AsNoTracking()
>             .Where(e => e.Id == id && e.CourseId == courseId)
>             .Select(e => new EnrollmentResponseDto(e.Id, e.CourseId, e.StudentId, e.EnrolledAt))
>             .FirstOrDefaultAsync(ct);
> 
>     public async Task<EnrollmentResponseDto> CreateAsync(int courseId, EnrollStudentRequest request, CancellationToken ct)
>     {
>         // TODO 2: Insert a new Enrollment with CourseId = courseId, StudentId = request.StudentId,
>         // and EnrolledAt = DateTime.UtcNow. SaveChangesAsync(ct), log info, then re-read
>         // through GetByIdAsync(courseId, enrollment.Id, ct).
>         throw new NotImplementedException();
>     }
> }
> ```
> 
> Register your service inside `Program.cs` alongside the existing configurations:
> ```csharp
> builder.Services.AddScoped<IEnrollmentService, EnrollmentService>();
> ```

> [!NOTE]
> **Step 4: Build the Nested REST Controller**
> 
> Create `Controllers/EnrollmentsController.cs` to manage the sub-resource endpoint paths:
> ```csharp
> using Microsoft.AspNetCore.Mvc;
> using Tms.Api.Dtos;
> using Tms.Api.Services;
> 
> namespace Tms.Api.Controllers;
> 
> [ApiController]
> [Route("api/courses/{courseId:int}/enrollments")]
> public class EnrollmentsController(
>     ICourseService courseService,
>     IEnrollmentService enrollmentService) : ControllerBase
> {
>     [HttpGet("{id:int}", Name = nameof(GetEnrollment))]
>     public async Task<IActionResult> GetEnrollment(int courseId, int id, CancellationToken ct)
>     {
>         var enrollment = await enrollmentService.GetByIdAsync(courseId, id, ct);
>         return enrollment is not null ? Ok(enrollment) : NotFound();
>     }
> 
>     [HttpPost]
>     public async Task<IActionResult> EnrollStudent(int courseId, EnrollStudentRequest request, CancellationToken ct)
>     {
>         // TODO 3: Look up the parent course (courseService.GetByIdAsync). If null, return NotFound().
>         // Then check capacity (course.EnrollmentCount >= course.MaxCapacity).
>         // If full, return Conflict(new ProblemDetails { ... }) with:
>         // Title = "Course is full"
>         // Detail = \$"Course '{course.Title}' has reached its maximum capacity of {course.MaxCapacity}."
>         // Status = StatusCodes.Status409Conflict
>         // Otherwise, call enrollmentService.CreateAsync and return CreatedAtAction(nameof(GetEnrollment),
>         // new { courseId, id = enrollment.Id }, enrollment).
>         throw new NotImplementedException();
>     }
> }
> ```
> *The order matters: 404 before 409. A client posting into a course that does not exist deserves the 404, not a 409 about a course that was never there.*

#### Step 5: Verification and Testing Matrix

| Step | Action | Expected Status | Expected Body / Header |
| :--- | :--- | :--- | :--- |
| **1** | **POST** `/api/courses` with a code from earlier (e.g., `CSE-101`) | `409 Conflict` | `{ "title": "Course code already exists", "status": 409, "detail": "A course with code 'CSE-101' …" }` |
| **2** | Create a fresh course `CSE-103` with `maxCapacity: 1`. Then **POST** `/api/courses/{id}/enrollments` with body: `{ "studentId": 1 }` | `201 Created` | `Location` header points at `GetEnrollment`; response body contains the new `EnrollmentResponseDto`. |
| **3** | Repeat step 2’s **POST** (so course `CSE-103` is now full at 1/1 capacity) | `409 Conflict` | `{ "title": "Course is full", "status": 409, "detail": "Course '…' has reached its maximum capacity of 1." }` |
| **4** | **POST** `/api/courses/9999/enrollments` with body: `{ "studentId": 1 }` | `404 Not Found` | Empty body or standard framework `ProblemDetails` JSON schema payload. |

*Note: Step 2 assumes a Student with `Id = 1` exists from your template seed data. If it does not, create one manually or pick an existing alternative `StudentId` from your logs.*
