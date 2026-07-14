### Exercise 4: IEntityTypeConfiguration for Each Entity

**Context:** `OnModelCreating` should stay short. Each entity gets its own configuration class.

> [!NOTE]
> **Steps**
> 
> 1. Create `StudentConfiguration`, `CourseConfiguration`, and `EnrollmentConfiguration` implementing `IEntityTypeConfiguration<T>`.
> 2. Move key lengths, required fields, and relationship setup from attributes (if any) into Fluent API as your team prefers.
> 3. Ensure `TmsDbContext` uses:
>    ```csharp
>    modelBuilder.ApplyConfigurationsFromAssembly(typeof(TmsDbContext).Assembly);
>    ```
> 4. Add a migration that reflects your refinements (for example `dotnet ef migrations add RefineTmsModel`) and inspect before database update.
> 
> **Implementation Checklist:**
> * // TODO: In `EnrollmentConfiguration`, configure FKs and required properties.
> * // Example shape (adjust names to your model):
> * // `builder.HasOne(e => e.Student).WithMany(s => s.Enrollments).HasForeignKey(e => e.StudentId);`
> * // `builder.HasOne(e => e.Course).WithMany(c => c.Enrollments).HasForeignKey(e => e.CourseId);`
> 
> *Checkpoint:* Three configuration classes, no giant `OnModelCreating` method.

#### Troubleshooting:
* **“The entity type requires a primary key”:** Your configuration is missing `builder.HasKey(e => e.Id)` or EF cannot infer the key by convention. Name the property `Id` or `EnrollmentId`, or configure it explicitly.
* **Migration shows unexpected table drops:** You renamed a `DbSet` property or an entity class. EF interprets this as “drop old table, create new one.” Rename in a separate migration with `migrationBuilder.RenameTable()` instead.
* **ApplyConfigurationsFromAssembly finds nothing:** The configuration classes must be public and in the same assembly as `TmsDbContext`. Check the assembly reference.
