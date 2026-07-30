### Exercise 6: Scalar Documentation and Endpoint Metadata (LO 6.6)

**Context:** A potential integration partner opens your OpenAPI documentation page and finds endpoints listed with no descriptions, no response types, and no logical grouping. They email you asking what `POST /api/courses` returns on validation failure. The right answer is not to write a manual document—it is to decorate your API so Scalar automatically turns into a self-service integration guide.

> [!NOTE]
> **Step 1: Decorate CoursesController Actions**
> 
> Open `Controllers/CoursesController.cs`. Add metadata attributes to your existing actions. The `[Tags("Courses")]` attribute belongs on the controller class level so that all course endpoints group together in Scalar:
> 
> ```csharp
> [ApiController]
> [Route("api/courses")]
> [Tags("Courses")]
> [Produces("application/json")]
> [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
> public class CoursesController(
>     ICourseService courseService,
>     LinkGenerator linkGenerator) : ControllerBase
> {
>     [HttpGet]
>     [ProducesResponseType(typeof(PagedResponse<CourseResponseDto>), StatusCodes.Status200OK)]
>     [EndpointSummary("List courses with pagination")]
>     [EndpointDescription("Returns a paginated, optionally filtered list of TMS courses. PageSize is capped at 50.")]
>     public async Task<IActionResult> GetCourses(
>         [FromQuery] PagedRequest request, CancellationToken ct) { /* unchanged */ }
> 
>     [HttpGet("{id:int}", Name = nameof(GetCourseById))]
>     [ProducesResponseType(typeof(CourseDetailDto), StatusCodes.Status200OK)]
>     [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
>     [EndpointSummary("Get a course by ID")]
>     [EndpointDescription("Returns course details with HATEOAS links. Returns 404 if the course does not exist.")]
>     public async Task<IActionResult> GetCourseById(int id, CancellationToken ct) { /* unchanged */ }
> 
>     [HttpPost]
>     [ProducesResponseType(typeof(CourseResponseDto), StatusCodes.Status201Created)]
>     [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
>     [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
>     [EndpointSummary("Create a new course")]
>     [EndpointDescription("Creates a course with a unique code. Returns 409 if the course code already exists.")]
>     public async Task<IActionResult> CreateCourse(
>         CreateCourseRequest request, CancellationToken ct) { /* unchanged */ }
> }
> ```
> *Production API Habits Implemented:*
> * `[Produces("application/json")]`: Explicitly declares the response content type so Scalar populates correct `Accept` and `Content-Type` headers in its interactive testing panels.
> * Class-Level `ProducesResponseType`: Declares the catch-all `500 Internal Server Error` mapping once so every action inherits it automatically.
> * Class-Level `[Tags]`: Organizes operations inside collapsible dashboard nodes cleanly without individual endpoint drift.

> [!NOTE]
> **Step 2: Decorate EnrollmentsController Actions**
> 
> Open `Controllers/EnrollmentsController.cs` and apply matching documentation metadata decorators:
> 
> ```csharp
> [ApiController]
> [Route("api/courses/{courseId:int}/enrollments")]
> [Tags("Enrollments")]
> [Produces("application/json")]
> [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
> public class EnrollmentsController(
>     ICourseService courseService,
>     IEnrollmentService enrollmentService) : ControllerBase
> {
>     [HttpGet(Name = "ListCourseEnrollments")]
>     [ProducesResponseType(typeof(IReadOnlyList<EnrollmentResponseDto>), StatusCodes.Status200OK)]
>     [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
>     [EndpointSummary("List enrolments for a course")]
>     public async Task<IActionResult> GetEnrollments(int courseId, CancellationToken ct) { /* unchanged */ }
> 
>     [HttpGet("{id:int}", Name = nameof(GetEnrollment))]
>     [ProducesResponseType(typeof(EnrollmentResponseDto), StatusCodes.Status200OK)]
>     [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
>     [EndpointSummary("Get one enrolment for a course")]
>     public async Task<IActionResult> GetEnrollment(int courseId, int id, CancellationToken ct) { /* unchanged */ }
> 
>     [HttpPost]
>     [ProducesResponseType(typeof(EnrollmentResponseDto), StatusCodes.Status201Created)]
>     [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
>     [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
>     [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
>     [EndpointSummary("Enrol a student in a course")]
>     [EndpointDescription("Returns 404 if the course does not exist, 409 if the course has reached MaxCapacity.")]
>     public async Task<IActionResult> EnrollStudent(
>         int courseId, EnrollStudentRequest request, CancellationToken ct) { /* unchanged */ }
> }
> ```

#### Step 3: Visual Verification Checklist
Navigate to `https://localhost:<port>/scalar/v1` and ensure the following interactive dashboard criteria match:
1. **Collapsible Navigation Groups:** The left-hand panel distinctly breaks operations down into **Courses** and **Enrollments** tags.
2. **Creation Schema Contract (`POST /api/courses`):** The summary displays *"Create a new course"*, exposing complete model formats for `201 Created` (`CourseResponseDto`), `400 Bad Request` (`ValidationProblemDetails`), and `409 Conflict` (`ProblemDetails`).
3. **Detail Schema Contract (`GET /api/courses/{id}`):** The summary displays *"Get a course by ID"*, explicitly revealing the nested `links` array metadata inside the `CourseDetailDto` engine schema.
4. **Live Execution Test:** Clicking **"Try It"** with an `id = 1` yields a valid json output containing valid, non-null hypermedia link references.
5. **Complex Mapping Visibility:** The student enrollment request action successfully catalogs all 4 potential HTTP response codes (`201`, `400`, `404`, and `409`) to remove external integration ambiguity.
