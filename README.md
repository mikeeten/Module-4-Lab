### Exercise 1: Configure TmsDbContext and Apply the First Migration

Before you can query data using C#, you must model your database tables as C# classes (Entities) and group them into a context (`DbContext`) that manages connections, tracks state, and translates code to database calls.

#### Evolving Your Core Models for Persistence
In previous configurations, your domain models were defined as immutable shapes (using record types, `init`-only properties, and raw string business identifiers like `Code`). To handle database persistence properly, these entities have evolved with the following adjustments:
* **Mutable Properties:** Entity Framework Core (EF Core) must be able to track loaded database rows and write changes back to the server. The models below drop `record` immutability in favor of standard get/set properties.
* **Stable Surrogate Keys:** Relational tables perform best with a stable primary key rather than a volatile business value (like a course code that might change). We utilize an `int Id` (configured for PostgreSQL auto-incrementing) because it is compact, fast to index, and readable. 
* **Navigation Properties:** Relational links (such as `Enrollment → Student` or collections like `ICollection<Enrollment>`) are what allow EF Core to translate your custom LINQ syntax into highly optimized SQL statements.

> [!NOTE]
> **Step 1: Define Your Database Entities**
> 
> Create a folder named `Entities` in your `TmsApi` project root. Add the five C# classes for the TMS domain below. 
> 
> *Note: You will wire the first three into the database context during this exercise; Assessment and Certificate are defined here now so you can connect them yourself during the independent validation phase.*
> 
> **1. `Entities/Student.cs`**
> ```csharp
> namespace TmsApi.Entities;
> 
> public class Student
> {
>     public int Id { get; set; } // Surrogate primary key
>     public required string RegistrationNumber { get; set; } // Natural human-readable key
>     public required string Name { get; set; }
>     public decimal GPA { get; set; }
>     public bool IsActive { get; set; } = true;
> 
>     // Navigation property for many-to-many relationship
>     public ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();
> }
> ```
> 
> **2. `Entities/Course.cs`**
> ```csharp
> namespace TmsApi.Entities;
> 
> public class Course
> {
>     public int Id { get; set; } // Surrogate primary key
>     public required string Code { get; set; } // Natural human-readable key
>     public required string Title { get; set; }
>     public int Capacity { get; set; }
> 
>     // Navigation property for many-to-many relationship
>     public ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();
> }
> ```
> 
> **3. `Entities/Enrollment.cs`**
> ```csharp
> using System;
> 
> namespace TmsApi.Entities;
> 
> public class Enrollment
> {
>     public int Id { get; set; }
>     public int StudentId { get; set; }
>     public int CourseId { get; set; }
>     public decimal? Grade { get; set; } // Nullable if currently enrolled
>     public DateTime EnrolledAt { get; set; } = DateTime.UtcNow;
> 
>     // Navigation properties back to root entities
>     public Student Student { get; set; } = null!;
>     public Course Course { get; set; } = null!;
> }
> ```
> 
> **4. `Entities/Assessment.cs` (Belongs to one Course)**
> ```csharp
> namespace TmsApi.Entities;
> 
> public class Assessment
> {
>     public int Id { get; set; }
>     public required string Title { get; set; }
>     public decimal MaxScore { get; set; }
>     public decimal Weight { get; set; } // e.g., 0.30m for 30%
> 
>     // Foreign key + navigation to the owning course
>     public int CourseId { get; set; }
>     public Course Course { get; set; } = null!;
> }
> ```
> 
> **5. `Entities/Certificate.cs` (Issued to one Student for a Course)**
> ```csharp
> using System;
> 
> namespace TmsApi.Entities;
> 
> public class Certificate
> {
>     public int Id { get; set; } // Surrogate primary key
>     public required string SerialNumber { get; set; } // Natural human-readable key
>     public DateTime IssuedAt { get; set; } = DateTime.UtcNow;
> 
>     // Foreign keys + navigation to dependencies
>     public int StudentId { get; set; }
>     public int CourseId { get; set; }
>     public Student Student { get; set; } = null!;
>     public Course Course { get; set; } = null!;
> }
> ```

#### Core Schema Design Rules Applied
* **Dual-Key Strategy:** Every table maps an internal `int Id` surrogate key alongside a descriptive natural business key (`Course.Code`, `Student.RegistrationNumber`, `Certificate.SerialNumber`). This separation guarantees that relationships remain intact even if business strings are modified.
* **No Member Stuttering:** Natural keys are named directly (e.g., `Code` instead of `CourseCode`) following standard .NET design guidelines. Distinct property prefixes are reserved for structural foreign keys (e.g., `Enrollment.CourseId`).
* **Attributes Omission:** These models remain plain and free of database attribute clutter. Unique constraints are deferred to the Fluent API layer in later configuration iterations.

> [!NOTE]
> **Step 2: Implement TmsDbContext**
> 
> Create a folder named `Data` in your `TmsApi` project root. Add a class file named `Data/TmsDbContext.cs`:
> 
> ```csharp
> using Microsoft.EntityFrameworkCore;
> using TmsApi.Entities;
> 
> namespace TmsApi.Data;
> 
> public class TmsDbContext(DbContextOptions<TmsDbContext> options) : DbContext(options)
> {
>     public DbSet<Student> Students => Set<Student>();
>     public DbSet<Course> Courses => Set<Course>();
>     public DbSet<Enrollment> Enrollments => Set<Enrollment>();
> }
> ```

> [!NOTE]
> **Step 3: Register the DbContext in Program.cs**
> 
> Open your `Program.cs` file. Locate the section where your core container elements are mapped, and add the scoped `DbContext` dependency definition running on Npgsql:
> 
> ```csharp
> using Microsoft.EntityFrameworkCore;
> using TmsApi.Data;
> 
> // Register TmsDbContext scoped for incoming HTTP requests
> builder.Services.AddDbContext<TmsDbContext>(options =>
>     options.UseNpgsql(builder.Configuration.GetConnectionString("TmsDatabase")));
> ```

> [!NOTE]
> **Step 4: Configure Connection String**
> 
> Open your local configuration file `appsettings.Development.json` and insert the `ConnectionStrings` configuration block at the root object level. Replace `your_postgres_password` with your actual server password credential:
> 
> ```json
> {
>   "Logging": {
>     "LogLevel": {
>       "Default": "Information",
>       "Microsoft.AspNetCore": "Warning"
>     }
>   },
>   "ConnectionStrings": {
>     "TmsDatabase": "Host=localhost;Database=TmsDb;Username=postgres;Password=your_postgres_password"
>   }
> }
> ```

> [!NOTE]
> **Step 5: Generate the First Migration**
> 
> Open your terminal inside the project directory where your `.csproj` file sits and execute the following command:
> ```bash
> dotnet ef migrations add InitialCreate
> ```
> *Note: This command analyzes your entity properties and builds a C# migration script detailing the initial database SQL layout changes.*

> [!NOTE]
> **Step 6: Inspect the Generated Migration File**
> 
> Before pushing changes directly to the database engine, open the newly created migration file located inside your local `Migrations/` directory. Open the migration class and review its two primary lifecycle methods:
> * **`Up(MigrationBuilder migrationBuilder)`:** This method executes when applying the migration. Locate the `CreateTable` calls. Identify the primary keys and the foreign keys configured for the `Enrollments` schema. Note that your natural-key columns (`Courses.Code` and `Students.RegistrationNumber`) are initialized as `NOT NULL` but are not unique yet; that unique index is added in Session 2 via the Fluent API.
> * **`Down(MigrationBuilder migrationBuilder)`:** This method executes if you choose to roll back your migration history. Verify that it safely drops the tables in reverse dependency order (`Enrollments` first, followed by `Students` and `Courses`).
> 
> **Architectural Note — Why don't Assessment and Certificate show up?**
> A C# class only becomes an active database table once it is integrated into the EF Core model. This happens either by explicitly registering it as a `DbSet` or by making it reachable through an active navigation property from an already-tracked entity. Because you only registered `Student`, `Course`, and `Enrollment` in Step 2, EF Core never discovers the other two classes. Your first migration will create exactly three tables, not five. Wiring the remaining two tables in is your upcoming Extended Exercise.

> [!NOTE]
> **Step 7: Apply the Migration**
> 
> Apply the generated migration schema changes directly to your active PostgreSQL container or server instance:
> ```bash
> dotnet ef database update
> ```

* **Step 8: Verify the Schema in PostgreSQL**
  * **Run:** Open your command terminal and log into your local PostgreSQL instance to verify that the database and its tables were successfully provisioned:
    ```bash
    psql -U postgres -d TmsDb -c "\dt"
    ```
  * **Expected Output:** You should see output indicating that the three initial tables exist under your relational schema:
    ```text
    List of relations
     Schema |    Name     | Type  |  Owner   
    --------+-------------+-------+----------
     public | Courses     | table | postgres
     public | Enrollments | table | postgres
     public | Students    | table | postgres
    (3 rows)
    ```
