### Exercise 2: CQRS, MediatR Pipelines, Result<T,E>, and IExceptionHandler

**Context:** The controller layer is the external application contract. Embedding business logic inside controllers tightly couples contract modifications to internal code updates, risking breaking changes. Command Query Responsibility Segregation (CQRS) addresses this by keeping the contract layer thin (`HTTP in`, `HTTP out`) and shifting validation, operations, and rule logic into highly testable, independent handler components.

#### Before You Code (Prerequisites)
Install the required application layers and packages within your application library project block:
```bash
dotnet add TmsApi.Application package MediatR
dotnet add TmsApi.Application package FluentValidation
dotnet add TmsApi.Application package FluentValidation.DependencyInjectionExtensions
```

#### Core Architectural Prerequisites
* **Endpoint Rationalization:** Disable, comment out, or remove any legacy nested enrollment endpoints (such as `POST /api/courses/{courseId}/enrollments`) from previous configurations. This ensures only a single write path handles enrollments, avoiding route collisions and contract ambiguity.
* **Service Implementations:** Ensure your `ICourseService` and `IEnrollmentService` feature the required underlying Entity Framework capabilities (`GetByCodeAsync`, `ExistsAsync`, `AddAsync`, and `GetByStudentIdAsync`) and are registered as `AddScoped` inside `Program.cs`. Ensure database queries properly pull related tables via `.Include()` for accurate capacity and schedule evaluation checks.

> [!NOTE]
> **Step 1: Define a Typed Result<T,E> and a Domain Error Value Type**
> 
> Returning arbitrary combinations of `bool`, `int?`, and `string?` from domain boundaries forces developers to handle multiple optional fields without compiler enforcement. High-integrity CQRS patterns leverage a typed `Result<T,E>` coupled with explicit error value objects.
> 
> **Domain Error Variant Contract (`Common/EnrollmentError.cs`):**
> ```csharp
> namespace TmsApi.Application.Common;
> 
> public sealed record EnrollmentError(string Code, string Message)
> {
>     public static EnrollmentError CourseNotFound(string code) =>
>         new("course_not_found", \$"Course '{code}' was not found.");
> 
>     public static EnrollmentError CourseFull(string title, int capacity) =>
>         new("course_full", \$"Course '{title}' is full (capacity {capacity}).");
> 
>     public static EnrollmentError AlreadyEnrolled(int studentId, string code) =>
>         new("already_enrolled", \$"Student {studentId} is already enrolled in {code}.");
> }
> ```
> *Design Note: Each error includes a machine-readable `Code` for front-end conditional loops and a human-readable `Message`. Clients evaluate the stable string token code instead of parsing string text.*
> 
> **Allocation-Free Result Wrapper Structure (`Common/Result.cs`):**
> ```csharp
> using System;
> 
> namespace TmsApi.Application.Common;
> 
> public readonly record struct Result<TValue, TError>
> {
>     private readonly TValue? _value;
>     private readonly TError? _error;
> 
>     public bool IsSuccess { get; }
> 
>     private Result(TValue value) { _value = value; _error = default; IsSuccess = true; }
>     private Result(TError error) { _value = default; _error = error; IsSuccess = false; }
> 
>     public static Result<TValue, TError> Success(TValue value) => new(value);
>     public static Result<TValue, TError> Failure(TError error) => new(error);
> 
>     public TValue Value => IsSuccess
>         ? _value!
>         : throw new InvalidOperationException("Result is failure; call Match instead of Value.");
> 
>     public TError Error => !IsSuccess
>         ? _error!
>         : throw new InvalidOperationException("Result is success; call Match instead of Error.");
> 
>     public TOut Match<TOut>(Func<TValue, TOut> onSuccess, Func<TError, TOut> onFailure) =>
>         IsSuccess ? onSuccess(_value!) : onFailure(_error!);
> }
> ```
> *Architectural Decision:*
> * **Exceptions vs. Results:** Exceptions are reserved for unexpected runtime anomalies (e.g., connection drops, null reference errors). Predictable domain rule violations use a typed `Result<T,E>` to prevent performance degradation and keep diagnostic traces clean.
> * **Why Record Struct?** Using a `readonly record struct` keeps the type on the stack, preventing heap allocations per call while providing value equality natively for simpler test assertions.

> [!NOTE]
> **Step 2: Define the Command Using Result Contracts**
> 
> Create `TmsApi.Application/Enrollments/Commands/EnrollStudentCommand.cs` to capture the intent and parameters of the enrollment operation:
> 
> ```csharp
> using MediatR;
> using TmsApi.Application.Common;
> 
> namespace TmsApi.Application.Enrollments.Commands;
> 
> public record EnrollStudentCommand(int StudentId, string CourseCode) 
>     : IRequest<Result<EnrollmentCreated, EnrollmentError>>;
> 
> public record EnrollmentCreated(int EnrollmentId, int StudentId, string CourseCode);
> ```
> *Design Note: The command implements `IRequest<Result<T,E>>`, providing a strongly typed contract for MediatR to resolve and execute the appropriate handler.*

> [!NOTE]
> **Step 3: Create the MediatR Command Handler**
> 
> Create `TmsApi.Application/Enrollments/Commands/EnrollStudentHandler.cs`. The handler keeps execution short, linear, and completely predictable by leveraging early returns with typed `Result.Failure(...)` factories for domain states rather than throwing exceptions:
> 
> ```csharp
> using MediatR;
> using TmsApi.Application.Common;
> using TmsApi.Application.Interfaces;
> using TmsApi.Domain.Entities;
> 
> namespace TmsApi.Application.Enrollments.Commands;
> 
> public class EnrollStudentHandler(
>     IEnrollmentService enrollmentService,
>     ICourseService courseService)
>     : IRequestHandler<EnrollStudentCommand, Result<EnrollmentCreated, EnrollmentError>>
> {
>     public async Task<Result<EnrollmentCreated, EnrollmentError>> Handle(
>         EnrollStudentCommand command, CancellationToken ct)
>     {
>         var course = await courseService.GetByCodeAsync(command.CourseCode, ct);
>         if (course is null)
>             return Result<EnrollmentCreated, EnrollmentError>.Failure(EnrollmentError.CourseNotFound(command.CourseCode));
> 
>         if (course.Enrollments.Count >= course.MaxCapacity)
>             return Result<EnrollmentCreated, EnrollmentError>.Failure(EnrollmentError.CourseFull(course.Title, course.MaxCapacity));
> 
>         if (await enrollmentService.ExistsAsync(command.StudentId, command.CourseCode, ct))
>             return Result<EnrollmentCreated, EnrollmentError>.Failure(EnrollmentError.AlreadyEnrolled(command.StudentId, command.CourseCode));
> 
>         var enrollment = new Enrollment
>         {
>             StudentId = command.StudentId,
>             CourseId = course.Id,
>             EnrolledAt = DateTime.UtcNow
>         };
> 
>         await enrollmentService.AddAsync(enrollment, ct);
>         
>         return Result<EnrollmentCreated, EnrollmentError>.Success(
>             new EnrollmentCreated(enrollment.Id, enrollment.StudentId, course.Code));
>     }
> }
> ```

> [!NOTE]
> **Step 4: Create a Query Layer (Queries Read, Commands Write)**
> 
> The Query side of CQRS targets read operations. Queries do not feature business constraint validations (such as "course full") and safely project data structures directly into raw data transfer objects (DTOs).
> 
> **Query Definition and DTO Schema (`Queries/GetStudentScheduleQuery.cs`):**
> ```csharp
> using MediatR;
> 
> namespace TmsApi.Application.Enrollments.Queries;
> 
> public record GetStudentScheduleQuery(int StudentId) : IRequest<ScheduleDto>;
> 
> public record ScheduleDto(int StudentId, List<ScheduleItemDto> Courses);
> 
> public record ScheduleItemDto(string CourseCode, string Title, string Schedule);
> ```
> 
> **Query Handler Implementation (`Queries/GetStudentScheduleHandler.cs`):**
> ```csharp
> using MediatR;
> using TmsApi.Application.Interfaces;
> 
> namespace TmsApi.Application.Enrollments.Queries;
> 
> public class GetStudentScheduleHandler(IEnrollmentService repo)
>     : IRequestHandler<GetStudentScheduleQuery, ScheduleDto>
> {
>     public async Task<ScheduleDto> Handle(
>         GetStudentScheduleQuery query, CancellationToken ct)
>     {
>         var enrollments = await repo.GetByStudentIdAsync(query.StudentId, ct);
>         var items = enrollments.Select(e => new ScheduleItemDto(
>             e.Course.Code,
>             e.Course.Title,
>             "TBD")).ToList();
> 
>         return new ScheduleDto(query.StudentId, items);
>     }
> }
> ```
> *Note: The third item field ("TBD") acts as a structural placeholder until a property like `Course.MeetingSummary` is expanded inside your underlying database schema layout.*

> [!NOTE]
> **Step 5: Create a ValidationBehavior Pipeline**
> 
> Pipeline behaviors intercept execution blocks before they arrive at their destination handlers. They consolidate cross-cutting concerns (validation, logging, telemetry, security) into reusable components, keeping business handlers focused on core rules.
> 
> **Global Validation Middleware (`Behaviors/ValidationBehavior.cs`):**
> ```csharp
> using FluentValidation;
> using MediatR;
> 
> namespace TmsApi.Application.Behaviors;
> 
> public class ValidationBehavior<TRequest, TResponse>(
>     IEnumerable<IValidator<TRequest>> validators)
>     : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
> {
>     public async Task<TResponse> Handle(
>         TRequest request,
>         RequestHandlerDelegate<TResponse> next,
>         CancellationToken ct)
>     {
>         if (!validators.Any())
>             return await next();
> 
>         var context = new ValidationContext<TRequest>(request);
>         var failures = validators
>             .Select(v => v.Validate(context))
>             .SelectMany(result => result.Errors)
>             .Where(f => f is not null)
>             .ToList();
> 
>         if (failures.Count > 0)
>             throw new ValidationException(failures);
> 
>         return await next();
>     }
> }
> ```
> 
> **Target Command Validator (`Enrollments/Commands/EnrollStudentValidator.cs`):**
> ```csharp
> using FluentValidation;
> 
> namespace TmsApi.Application.Enrollments.Commands;
> 
> public class EnrollStudentValidator : AbstractValidator<EnrollStudentCommand>
> {
>     public EnrollStudentValidator()
>     {
>         RuleFor(x => x.StudentId).GreaterThan(0)
>             .WithMessage("Student ID must be a positive number.");
> 
>         RuleFor(x => x.CourseCode).NotEmpty()
>             .WithMessage("Course code is required.");
> 
>         RuleFor(x => x.CourseCode).Matches(@"^[A-Z]{3}-\d{3}\$")
>             .WithMessage("Course code must follow the format XXX-000 (e.g., CSE-101).");
>     }
> }
> ```
> *Architectural Decision — Why throw a ValidationException here?*
> Input structural validation failures are programming or transport errors, not normal business deviations. Because the incoming request payload is explicitly malformed, throwing a centralized exception allows a single downstream `IExceptionHandler` block to map the response to an HTTP `400 Bad Request`. Returning a `Result.Failure(...)` from this point would force you to replicate error translation logic inside every controller.

> [!NOTE]
> **Step 6: Add a LoggingBehavior with Correlation IDs**
> 
> Real-world enterprise pipelines layer multiple processing behaviors sequentially. Tracking diagnostic state transitions requires an active structured logger bundled with distinct correlation identifiers.
> 
> **Structured Telemetry Component (`Behaviors/LoggingBehavior.cs`):**
> ```csharp
> using System.Diagnostics;
> using MediatR;
> using Microsoft.Extensions.Logging;
> 
> namespace TmsApi.Application.Behaviors;
> 
> public class LoggingBehavior<TRequest, TResponse>(
>     ILogger<LoggingBehavior<TRequest, TResponse>> logger)
>     : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
> {
>     public async Task<TResponse> Handle(
>         TRequest request,
>         RequestHandlerDelegate<TResponse> next,
>         CancellationToken ct)
>     {
>         var requestName = typeof(TRequest).Name;
>         var correlationId = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");
>         var stopwatch = Stopwatch.StartNew();
> 
>         using var scope = logger.BeginScope(new Dictionary<string, object>
>         {
>             ["RequestName"] = requestName,
>             ["CorrelationId"] = correlationId
>         });
> 
>         logger.LogInformation("Handling {RequestName} (cid={CorrelationId})", requestName, correlationId);
> 
>         try
>         {
>             var response = await next();
>             stopwatch.Stop();
>             
>             logger.LogInformation(
>                 "Handled {RequestName} in {ElapsedMs}ms (cid={CorrelationId})",
>                 requestName, stopwatch.ElapsedMilliseconds, correlationId);
>                 
>             return response;
>         }
>         catch (Exception ex)
>         {
>             stopwatch.Stop();
>             
>             logger.LogError(ex,
>                 "Failed {RequestName} after {ElapsedMs}ms (cid={CorrelationId})",
>                 requestName, stopwatch.ElapsedMilliseconds, correlationId);
>                 
>             throw;
>         }
>     }
> }
> ```
> *Critical Dependency Order Principle:*
> MediatR evaluates pipeline behaviors in their exact registration order. You must register `LoggingBehavior` **first** so it completely wraps the subsequent `ValidationBehavior`. This ensures the structured trace logging scopes open before a validation rule failure drops an exception, resulting in clear `Failed EnrollStudentCommand after 3ms` telemetry logs. Reversing this configuration hides validation rejections behind dead air in your diagnostic logs.

> [!NOTE]
> **Step 7: Wire up IExceptionHandler for Global ProblemDetails**
> 
> `ValidationBehavior` throws a `ValidationException`, while unexpected anomalies (such as `NullReferenceException` or Entity Framework `DbUpdateException`) can throw at any point in the pipeline. None of these exceptions should reach the client raw or unhandled. .NET ships `IExceptionHandler` to handle exactly this scenario, transforming runtime errors into standard, RFC 7807-compliant `ProblemDetails` payloads.
> 
> **Central Exception Interceptor (`ExceptionHandlers/GlobalExceptionHandler.cs`):**
> ```csharp
> using FluentValidation;
> using Microsoft.AspNetCore.Diagnostics;
> using Microsoft.AspNetCore.Mvc;
> 
> namespace TmsApi.Api.ExceptionHandlers;
> 
> public class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
> {
>     public async ValueTask<bool> TryHandleAsync(
>         HttpContext httpContext, Exception exception, CancellationToken ct)
>     {
>         var (status, title, detail, errors) = exception switch
>         {
>             ValidationException ve => (
>                 StatusCodes.Status400BadRequest,
>                 "Validation failed",
>                 "One or more fields are invalid. See errors for details.",
>                 (IDictionary<string, string[]>?)ve.Errors
>                     .GroupBy(e => e.PropertyName)
>                     .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray())),
>             _ => (
>                 StatusCodes.Status500InternalServerError,
>                 "Server error",
>                 \$"An unexpected error occurred. Trace ID: {httpContext.TraceIdentifier}",
>                 null)
>         };
> 
>         if (status == StatusCodes.Status500InternalServerError)
>             logger.LogError(exception, "Unhandled exception (trace={TraceId})", httpContext.TraceIdentifier);
> 
>         var problem = new ProblemDetails
>         {
>             Status = status,
>             Title = title,
>             Detail = detail,
>             Instance = httpContext.Request.Path
>         };
> 
>         if (errors is not null) problem.Extensions["errors"] = errors;
> 
>         httpContext.Response.StatusCode = status;
>         httpContext.Response.ContentType = "application/problem+json";
>         
>         await httpContext.Response.WriteAsJsonAsync(problem, ct);
>         return true;
>     }
> }
> ```
> 
> **Core Architecture Pillars Implemented:**
> 1. **Unified Error Contract:** Maps `FluentValidation.ValidationException` to an HTTP `400 Bad Request` with a structured `errors` dictionary keyed by field. This shares the same shape as framework model state failures, ensuring the frontend team handles exactly one validation error format.
> 2. **Trace ID Correlation:** Logs all unhandled exceptions alongside the active request trace identifier, making it simple to map user complaints directly to server diagnostics.
> 3. **Data Protection Firewall:** Strips out internal system messages, stack traces, and database connection strings, ensuring infrastructure vulnerabilities are never exposed to the client.

> [!NOTE]
> **Step 8: Register MediatR, Pipeline Behaviors, and the Global Handler**
> 
> Open `TmsApi.Api/Program.cs`. Add the registrations at the top of your `builder.Services` block:
> 
> ```csharp
> builder.Services.AddMediatR(cfg =>
>     cfg.RegisterServicesFromAssembly(typeof(EnrollStudentHandler).Assembly));
> 
> builder.Services.AddValidatorsFromAssembly(typeof(EnrollStudentValidator).Assembly));
> 
> // LoggingBehavior MUST be registered FIRST so it wraps ValidationBehavior
> builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>));
> builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
> 
> builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
> builder.Services.AddProblemDetails();
> ```
> 
> Locate your middleware section down in `Program.cs`. Add the error handling middleware immediately after `var app = builder.Build();` and prior to your routing or endpoint mapping logic:
> ```csharp
> app.UseExceptionHandler();
> ```
> 
> *Critical Dependency Order Principle:*
> The registration sequence determines execution hierarchy. Registering `LoggingBehavior` before `ValidationBehavior` allows the logging mechanism to create a diagnostic scope before validation drops an exception. If you invert this order, input rule rejections bypass your telemetry layer completely.

> [!NOTE]
> **Step 9: Refactor the Controller Layer**
> 
> Replace direct repository or service dependencies inside your controller with MediatR dispatch architecture. Use the typed `Result` match logic to translate domain errors into explicit, REST-compliant HTTP status codes.
> 
> **Refactored Controller Implementation (`Controllers/V2/EnrollmentsController.cs`):**
> ```csharp
> using Asp.Versioning;
> using MediatR;
> using Microsoft.AspNetCore.Mvc;
> using TmsApi.Application.Enrollments.Commands;
> using TmsApi.Application.Enrollments.Queries;
> 
> namespace TmsApi.Api.Controllers.V2;
> 
> [ApiController]
> [Route("api/v{version:apiVersion}/enrollments")]
> [ApiVersion("2.0")]
> public class EnrollmentsController(IMediator mediator) : ControllerBase
> {
>     [HttpPost]
>     public async Task<IActionResult> Enroll(
>         EnrollStudentCommand command, CancellationToken ct)
>     {
>         var result = await mediator.Send(command, ct);
>         
>         return result.Match<IActionResult>(
>             onSuccess: created => CreatedAtAction(
>                 nameof(GetSchedule),
>                 new { studentId = created.StudentId },
>                 created),
>             onFailure: error =>
>             {
>                 var status = error.Code switch
>                 {
>                     "course_not_found" => StatusCodes.Status404NotFound,
>                     "course_full" or "already_enrolled" => StatusCodes.Status409Conflict,
>                     _ => StatusCodes.Status400BadRequest
>                 };
>                 
>                 return Problem(
>                     statusCode: status,
>                     title: "Enrollment rejected",
>                     detail: error.Message,
>                     type: \$"https://tms.local/errors/{error.Code}");
>             });
>     }
> 
>     [HttpGet("{studentId}/schedule")]
>     public async Task<IActionResult> GetSchedule(
>         int studentId, CancellationToken ct)
>     {
>         var schedule = await mediator.Send(
>             new GetStudentScheduleQuery(studentId), ct);
>             
>         return Ok(schedule);
>     }
> }
> ```
> *Core Architectural Rule:* 
> * **HTTP 400 Bad Request:** Indicates a structural formatting issue or malformed request payload (handled uniformly by `IExceptionHandler`).
> * **HTTP 404 Not Found:** Indicates a well-formed request pointing to an entity identifier that does not exist.
> * **HTTP 409 Conflict:** Indicates a well-formed request for an existing resource where the current system or business rules forbid the execution state. Avoid flattening all anomalies into a generic 400 response.

> [!NOTE]
> **Step 10: Test the End-to-End CQRS Processing Pipeline**
> 
> Compile your solution and execute your runtime engine from your terminal window:
> ```bash
> dotnet build
> dotnet run --project TmsApi.Api
> ```
> Open a secondary terminal client and test all four target validation scenarios sequentially while observing your telemetry console logs.
> 
> **Test 1: Valid Enrollment Verification Flow**
> ```bash
> curl -i -X POST https://localhost:5001/api/v2/enrollments \
>   -H "Content-Type: application/json" \
>   -d '{"studentId": 1, "courseCode": "CSE-101"}'
> ```
> * **Expected Response:** `HTTP/1.1 201 Created` with a `Location` header pointing directly to `/api/v2/enrollments/1/schedule`.
> * **Expected Console Telemetry Outputs (In Order):**
>   ```text
>   info: Handling EnrollStudentCommand (cid=...)
>   info: Handled EnrollStudentCommand in 47ms (cid=...)
>   ```
> 
> **Test 2: Invalid Course-Code Layout Boundary**
> ```bash
> curl -i -X POST https://localhost:5001/api/v2/enrollments \
>   -H "Content-Type: application/json" \
>   -d '{"studentId": 1, "courseCode": "invalid"}'
> ```
> * **Expected Response:** `HTTP/1.1 400 Bad Request` holding an `application/problem+json` validation error array.
> * **Expected Console Telemetry Outputs:**
>   ```text
>   info: Handling EnrollStudentCommand (cid=abc123xyz...)
>   fail: Failed EnrollStudentCommand after 3ms (cid=abc123xyz...)
>   FluentValidation.ValidationException: Validation failed...
>   ```
> * *Structured Trace Rule:* Notice how the tracking token (`cid=abc123xyz...`) correlates across execution limits. Filtering diagnostics on that token maps the request lifecycle seamlessly.
> 
> **Test 3: Missing Resource Identifier Rule Check**
> ```bash
> curl -i -X POST https://localhost:5001/api/v2/enrollments \
>   -H "Content-Type: application/json" \
>   -d '{"studentId": 1, "courseCode": "ZZZ-999"}'
> ```
> * **Expected Response:** `HTTP/1.1 404 Not Found` payload exposing error type text linking to `https://tms.local/errors/course_not_found`.
> * *Architectural Check:* The engine avoids throwing an exception. It evaluates a `Result.Failure`, loops matching criteria within the controller, and formats a clean hypermedia response block.
> 
> **Test 4: Duplicate Registry Constraint Block**
> Run the Test 1 initialization script a second time using identical properties:
> ```bash
> curl -i -X POST https://localhost:5001/api/v2/enrollments \
>   -H "Content-Type: application/json" \
>   -d '{"studentId": 1, "courseCode": "CSE-101"}'
> ```
> * **Expected Response:** `HTTP/1.1 409 Conflict` containing type payload pointing directly to `https://tms.local/errors/already_enrolled`.
