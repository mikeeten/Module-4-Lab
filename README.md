### Exercise 7: Many Round-Trips vs Shaped Query

**Context:** The N+1 pattern means one query loads parents and then extra queries load related data per parent. With lazy-loading proxies enabled, touching `student.Enrollments` inside a loop can do that automatically. With default EF Core, you still get N+1 if you write a query inside the loop so the database still pays the same price.

> [!NOTE]
> **Part A: Intentional N+1 (For Learning)**
> 
> ```csharp
> var students = await db.Students.AsNoTracking().ToListAsync(cancellationToken);
> foreach (var s in students)
> {
>     // TODO: Query enrollment count for this student inside the loop (use StudentId).
>     // This should produce 1 + N SQL statements. Count them in the log.
>     var count = await db.Enrollments
>         .AsNoTracking()
>         .CountAsync(e => e.StudentId == s.Id, cancellationToken);
>         
>     Console.WriteLine(\$"{s.Name}: {count} enrollments");
> }
> ```

> [!NOTE]
> **Part B: Fix with Shaping**
> 
> Rewrite the query so the database does the counting in a single round trip. Use a projection that asks SQL to join students and count their enrollments:
> 
> ```csharp
> // Fix: Single query with projection
> var report = await db.Students
>     .AsNoTracking()
>     .Select(s => new
>     {
>         s.Name,
>         EnrollmentCount = s.Enrollments.Count
>     })
>     .ToListAsync(cancellationToken);
>     
> foreach (var r in report)
>     Console.WriteLine(\$"{r.Name}: {r.EnrollmentCount} enrollments");
> ```
> 
> **Why this works:** EF translates `s.Enrollments.Count` into a SQL subquery (`SELECT COUNT(*) FROM "Enrollments" WHERE ...`), so the entire result comes back in one SQL statement instead of 1 + N.
> 
> **Alternative approach using Include** (loads full enrollment objects—heavier but sometimes useful):
> ```csharp
> var students = await db.Students
>     .AsNoTracking()
>     .Include(s => s.Enrollments)
>     .ToListAsync(cancellationToken);
>     
> foreach (var s in students)
>     Console.WriteLine(\$"{s.Name}: {s.Enrollments.Count} enrollments");
> ```
> 
> *Checkpoint:* SQL log shows one query (or one query + one subquery), not 1 + N separate queries. Write one sentence in your notes explaining what changed.

#### Troubleshooting:
* **Still seeing N+1 queries:** You are still calling `CountAsync` inside the loop. The projection must happen inside `Select` so EF can translate it to SQL.
* **Include does not load enrollments:** The navigation property `Enrollments` must be declared as `public ICollection<Enrollment> Enrollments { get; set; }` on the `Student` entity and configured in Fluent API.
* **“Client evaluation” warning on .Count:** You may have a method call EF cannot translate. Use the property `.Count` on the navigation collection (not `Count()` with a predicate EF cannot handle).
