### Exercise 8: Shadow Property Audit Stamp and Concurrency Token

**Context:** Scholarship adjustments need a `LastUpdated` audit column without cluttering every DTO. Concurrent edits should not silently overwrite each other.

> [!NOTE]
> **Shadow Property (Audit Setup)**
> 
> Configure the shadow property inside `StudentConfiguration` (or `OnModelCreating`):
> ```csharp
> builder.Property<DateTime>("LastUpdated");
> ```
> * // TODO: Set default SQL or update logic e.g. set shadow property before `SaveChanges` in your service layer:
> * // `db.Entry(student).Property("LastUpdated").CurrentValue = DateTime.UtcNow;`
> 
> **Migration Commands:**
> Run a migration adding the column:
> ```bash
> dotnet ef migrations add AddStudentLastUpdated --project path\(\to\infra-project.csproj --startup-project path\to\api-project.csproj > dotnet ef database update --project path\to\infra-project.csproj --startup-project path\to\api-\)project.csproj
> ```

* **Verify the column exists in pgAdmin 4:**
  1. Open pgAdmin $\rightarrow$ expand your server $\rightarrow$ Databases $\rightarrow$ TmsDb $\rightarrow$ Schemas $\rightarrow$ public $\rightarrow$ Tables $\rightarrow$ Students $\rightarrow$ Columns.
  2. You should see a `LastUpdated` column with type `timestamp without time zone`.
  3. Alternative: run this SQL in pgAdmin’s Query Tool:
     ```sql
     SELECT column_name, data_type 
     FROM information_schema.columns 
     WHERE table_name = 'Students' AND column_name = 'LastUpdated';
     ```
  * **Expected Output:** One row showing `LastUpdated | timestamp without time zone`.

> [!NOTE]
> **Concurrency Control**
> 
> Add a `uint Version` on `Student` and configure it in the Fluent API:
> ```csharp
> builder.Property(s => s.Version).IsRowVersion();
> ```
> Run your database migrations to apply this token.
> 
> **Testing Concurrency Steps:**
> 1. Open two browser tabs (or two terminal windows) pointing at the same student record.
> 2. In Tab A, load the student. In Tab B, load the same student.
> 3. In Tab A, update the name and save.
> 4. In Tab B, update the GPA and save.
> 
> *Expected Behavior:* Tab B’s save throws a `DbUpdateConcurrencyException` because the row version changed when Tab A saved.

#### Troubleshooting:
* **No `DbUpdateConcurrencyException`:** The `Version` property is not configured as a concurrency token. Confirm `IsRowVersion()` is in your Fluent API config and that the migration successfully added the column.
* **Column type mismatch:** PostgreSQL uses `xmin` as a system column for row versioning. The Npgsql provider maps `IsRowVersion()` to `xmin` automatically—you do not need to create a separate column. Check the Npgsql concurrency documentation if your provider version differs.
* **Shadow property `LastUpdated` not appearing:** The migration was not applied to the engine. Run `dotnet ef database update` and check your pgAdmin tables again.
