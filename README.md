### Exercise 5: Model the TMS Graph

**Context:** A student enrolls in many courses; a course has many students; enrollment stores grade and dates.

> [!NOTE]
> **Tasks**
> 
> 1. Ensure one-to-many from `Course` to `Enrollment` and from `Student` to `Enrollment`.
> 2. Decide delete behavior (for example `Restrict` on course delete when enrollments exist) and document why in a one-sentence comment.
> 3. Add or adjust navigation properties so `Include` can load related data in Session 3.
> 
> **Implementation Steps:**
> * // TODO: Choose OnDelete behavior and express it in Fluent API.
> * // `builder.HasMany(...).WithOne(...).OnDelete(DeleteBehavior.Restrict);`
> 
> *Checkpoint:* Model builds; migration would create correct FK constraints (you will generate it in Session 3, Exercise 6).

#### Troubleshooting:
* **Cascade cycle detected:** PostgreSQL rejects multiple cascade paths to the same table. Use `DeleteBehavior.Restrict` on at least one side and handle deletion in your application code.
* **Navigation property is always null:** You declared the property but forgot `Include()` when querying. Without eager loading, navigation properties remain null by default (EF Core does not use lazy loading unless explicitly configured).

