### Exercise 2: The LINQ Engine Logging, Deferred Execution, and Translation Limits

LINQ queries look like standard C# code, but when run against a `DbSet`, they act as instructions to compile SQL. In this exercise, you will configure logging, seed data, and run experiments to see exactly when and how C# translates to database commands.

> [!NOTE]
> **Step 1: Enable Console SQL Logging**
> 
> To see the exact SQL running behind the scenes, update your `AddDbContext` registration in `Program.cs` to print logs directly to the command window during development:
> ```csharp
> builder.Services.AddDbContext<TmsDbContext>(options =>
>     options.UseNpgsql(builder.Configuration.GetConnectionString("TmsDatabase"))
>         .LogTo(Console.WriteLine, LogLevel.Information) // Log SQL to output window
>         .EnableSensitiveDataLogging()); // Show parameters in query logs (dev only)
> ```

> [!NOTE]
> **Step 2: Write an Auto-Seeder**
> 
> To ensure your database contains records to query, add this temporary seeding block inside `Program.cs` just before `app.Run()`. It verifies if database tables are empty at application startup and populates them:
> ```csharp
> // Seed test data at startup
> using (var scope = app.Services.CreateScope())
> {
>     var context = scope.ServiceProvider.GetRequiredService<TmsDbContext>();
>     context.Database.Migrate(); // Applies any pending migrations; keeps migration history intact
> 
>     if (!context.Students.Any())
>     {
>         var students = new List<Student>
>         {
>             new() { RegistrationNumber = "TMS-2026-0001", Name = "Alice Smith", GPA = 3.8m, IsActive = true },
>             new() { RegistrationNumber = "TMS-2026-0002", Name = "Bob Jones", GPA = 2.9m, IsActive = true },
>             new() { RegistrationNumber = "TMS-2026-0003", Name = "Charlie Brown", GPA = 3.4m, IsActive = false },
>             new() { RegistrationNumber = "TMS-2026-0004", Name = "Diana Prince", GPA = 3.9m, IsActive = true },
>             new() { RegistrationNumber = "TMS-2026-0005", Name = "Evan Wright", GPA = 2.5m, IsActive = true }
>         };
>         context.Students.AddRange(students);
> 
>         var courses = new List<Course>
>         {
>             new() { Code = "CS-101", Title = "Introduction to Computer Science", Capacity = 30 },
>             new() { Code = "CS-201", Title = "Data Structures and Algorithms", Capacity = 25 },
>             new() { Code = "MAT-101", Title = "Calculus I", Capacity = 40 }
>         };
>         context.Courses.AddRange(courses);
>         context.SaveChanges();
> 
>         var enrollments = new List<Enrollment>
>         {
>             new() { StudentId = students[0].Id, CourseId = courses[0].Id, Grade = 4.0m },
>             new() { StudentId = students[0].Id, CourseId = courses[1].Id, Grade = 3.6m },
>             new() { StudentId = students[1].Id, CourseId = courses[0].Id, Grade = 2.8m },
>             new() { StudentId = students[3].Id, CourseId = courses[1].Id, Grade = 3.9m }
>         };
>         context.Enrollments.AddRange(enrollments);
>         context.SaveChanges();
>     }
> }
> ```
#### Architectural Decision: Why `Migrate()` and not `EnsureCreated()`?
You already created the schema using the command line with `dotnet ef database update`. Utilizing `Database.Migrate()` respects that established migration history and applies anything still pending. Conversely, `EnsureCreated()` is an incompatible path: it builds a bare database schema with no migration record. Running `dotnet ef database update` after using it would fail immediately with a `"table already exists"` database error. Stick with migrations end-to-end.

> [!NOTE]
> **Step 3: Run the Deferred Execution Experiment**
> 
> Create a temporary API controller file named `Controllers/TestController.cs` inside your project. This controller will host experiments illustrating query compilation timing.
> 
> ```csharp
> using Microsoft.AspNetCore.Mvc;
> using System;
> using System.Linq;
> TmsApi.Data;
> 
> namespace TmsApi.Controllers;
> 
> [ApiController]
> [Route("api/test")]
> public class TestController(TmsDbContext context) : ControllerBase
> {
>     [HttpGet("deferred")]
>     public IActionResult TestDeferred()
>     {
>         Console.WriteLine("\n>>> STEP 1: Building the query object (no database contact)...");
>         var query = context.Students.Where(s => s.GPA >= 3.0m);
> 
>         Console.WriteLine(">>> STEP 2: Appending a sorting clause...");
>         var orderedQuery = query.OrderBy(s => s.Name);
> 
>         Console.WriteLine(">>> STEP 3: Materializing query into a C# List...");
>         var results = orderedQuery.ToList(); // Execution is triggered here
> 
>         Console.WriteLine(">>> STEP 4: Materialization finished. List populated.\n");
>         return Ok(results);
>     }
> }
> ```
> 
> **Execution & Observation Loop:**
> 1. Start your application with `dotnet run`.
> 2. Invoke this endpoint using a browser or terminal. Use the port your app actually printed at startup (`Now listening on: http://localhost:...` lines):
>    ```bash
>    curl http://localhost:5000/api/test/deferred
>    ```
> 3. Look closely at your application console window. Notice the output order.
> 
> *Observer Challenge:* Verify that the database queries and connection logs occur exactly between Step 3 and Step 4. This demonstrates that LINQ queries acting on `IQueryable` are merely instruction sets (recipes) and do not execute until you request the final collection (materialization).

> [!NOTE]
> **Step 4: Run the SQL Translation Failure Experiment**
> 
> Add a helper C# method and a new testing endpoint to your `TestController` class to observe what happens when C# functions cannot be translated to SQL:
> 
> ```csharp
> // Non-translatable helper method
> private static bool IsHonorRoll(decimal gpa)
> {
>     return gpa >= 3.5m;
> }
> 
> [HttpGet("translation-fail")]
> public IActionResult TestTranslationFail()
> {
>     Console.WriteLine("\n>>> STEP 1: Running non-translatable query...");
>     try
>     {
>         var students = context.Students
>             .Where(s => IsHonorRoll(s.GPA)) // EF Core cannot map this method to SQL
>             .ToList();
>         return Ok(students);
>     }
>     catch (Exception ex)
>     {
>         Console.WriteLine(\$">>> EXCEPTION CAUGHT: {ex.Message}\n");
>         return BadRequest(new { Message = ex.Message });
>     }
> }
> ```
> 
> **Execution:**
> Run this command in your terminal client:
> ```bash
> curl http://localhost:5000/api/test/translation-fail
> ```
> The application catches an `InvalidOperationException` stating: *The LINQ expression '...' could not be translated. Either rewrite the query in a form that can be translated, or switch to client evaluation...*
> 
> **Why did this fail?**
> EF Core parses your LINQ code into an Abstract Syntax Tree (AST) to generate SQL. Because your custom method `IsHonorRoll` is compiled C# IL, Npgsql cannot translate it into a native PostgreSQL function.

#### How to Resolve This Error
You have two primary resolution patterns depending on performance and architecture requirements:

1. **Server-Side Evaluation (Preferred):** Replace the custom helper method with inline logic that EF Core can parse directly:
   ```csharp
   var students = context.Students.Where(s => s.GPA >= 3.5m).ToList();
   ```
   *Verify in log:* This sends a clean, filtered query: `SELECT ... FROM "Students" WHERE "GPA" >= 3.5`.

2. **Client-Side Evaluation:** Pull the dataset into memory using `.AsEnumerable()` before applying C# logic:
   ```csharp
   var students = context.Students
       .AsEnumerable() // Pulls all rows into application RAM
       .Where(s => IsHonorRoll(s.GPA))
       .ToList();
   ```
   > [!CAUTION]
   > While this approach works, look at the generated SQL in your console. It sends `SELECT ... FROM "Students"`, pulling the entire table across the network interface. If your database grows to millions of records, this pattern will severely degrade application performance.
> [!NOTE]
> **Step 5: Solve the Registrar’s Business Queries**
> 
> Implement endpoints using fully translated database queries to solve the four registrar requests. Ensure processing is completely executed by the database. Write your queries using the syntax patterns below and verify your console logs to confirm that filters, sorting, and aggregations are present in the SQL output.
> 
> **1. Active students count with GPA >= 3.0**
> * **C# Linq Syntax:**
>   ```csharp
>   var count = await context.Students
>       .Where(s => s.IsActive && s.GPA >= 3.0m)
>       .CountAsync();
>   ```
> * **SQL Engine Expectation:** Ensure you see `SELECT COUNT(*)::int4 FROM "Students" AS s WHERE s."IsActive" AND s."GPA" >= 3.0`.
> 
> **2. Most popular courses, sorted descending**
> * **C# Linq Syntax:**
>   ```csharp
>   var list = await context.Courses
>       .Select(c => new
>       {
>           c.Title,
>           EnrollmentCount = c.Enrollments.Count
>       })
>       .OrderByDescending(x => x.EnrollmentCount)
>       .ToListAsync();
>   ```
> * **SQL Engine Expectation:** Look for `ORDER BY` and calculation counts happening inside the SQL output instead of C# memory.
> 
> **3. Average GPA per course selection**
> * **C# Linq Syntax:**
>   ```csharp
>   var list = await context.Enrollments
>       .GroupBy(e => e.Course.Title)
>       .Select(g => new
>       {
>           Course = g.Key,
>           AverageGPA = g.Average(e => e.Student.GPA)
>       })
>       .ToListAsync();
>   ```
> * **SQL Engine Expectation:** Confirm `GROUP BY` and the `AVG` aggregation functions execute within the log telemetry.
> 
> **4. Students with zero active enrollments (Dual Identification Patterns)**
> * **Approach A (Using Subquery):**
>   ```csharp
>   var list = await context.Students
>       .Where(s => !s.Enrollments.Any())
>       .Select(s => s.Name)
>       .ToListAsync();
>   ```
> * **Approach B (Using EF Core 10 LeftJoin):**
>   ```csharp
>   var list = await context.Students
>       .LeftJoin(context.Enrollments,
>           s => s.Id,
>           e => e.StudentId,
>           (s, e) => new { s, e })
>       .Where(x => x.e == null)
>       .Select(x => x.s.Name)
>       .ToListAsync();
>   ```
> * **SQL Engine Expectation:** Approach A uses `NOT EXISTS (SELECT 1 FROM "Enrollments" ...)`, while Approach B outputs a structural `LEFT JOIN ... WHERE ... IS NULL`.

### Extended Exercise: Wire Assessment and Certificate into the Database

Defining an entity class is completely distinct from creating a database table. Membership in the EF Core model is what dictates execution. Follow these tasks to wire and migrate the final database segments:

1. **Register Entities:** Add both entities as `DbSet` properties inside `TmsDbContext.cs` following your existing schema configuration rules:
   ```csharp
   public DbSet<Assessment> Assessments => Set<Assessment>();
   public DbSet<Certificate> Certificates => Set<Certificate>();
   ```
   *(Optional Relationship Optimization: You can add an `ICollection<Assessment>` property to your `Course` entity, and `ICollection<Certificate>` to your `Student` and `Course` entities so the structural links map smoothly from both sides).*
2. **Generate a New Migration script:** Do **NOT** replace your initial setup block. Execute a new deployment marker:
   ```bash
   dotnet ef migrations add AddAssessmentsAndCertificates
   ```
3. **Inspect the Output File:** Review your generated C# classes before updating your engine. Verify that only the two new schemas populate your `Up()` collection and that your `Down()` commands drop configurations in reverse order.
4. **Apply and Validate Framework Changes:**
   ```bash
   dotnet ef database update
   psql -U postgres -d TmsDb -c "\dt"
   ```

#### Troubleshooting Hints
* A `DbSet<T>` is the single line that pulls a class into the engine model definition layers. If your migration script returns completely blank, confirm your configurations were saved. If it attempts to regenerate old tables, you ran the `InitialCreate` command identifier again by accident.
* If a migration tracking block introduces unintended modifications, safely strip it back using your CLI before updating your production database instance:
  ```bash
  dotnet ef migrations remove
  ```

### Session Milestone Review
You have officially completed the foundation of your data persistence layer:
1. **Active Database Integration:** Your TMS layer persists state entries smoothly across API restarts.
2. **Comprehensive SQL Evaluation:** You can inspect runtime query generations inside the console to catch sub-optimal structures before deployment.
3. **LINQ Engine Logic Control:** You understand that `IQueryable` operations execute lazily at the database tier, preventing client-side RAM traps.
