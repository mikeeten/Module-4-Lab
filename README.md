### Exercise 9: Bulk Archive and Soft-Delete Filter

**Context:** Old enrollments must be archived in bulk. Soft-deleted students should disappear from normal queries but remain recoverable for admins.

> [!NOTE]
> **Tasks**
> 
> 1. Add `HasQueryFilter` on `Student` for `!IsDeleted` (if not already). Show normal query vs `IgnoreQueryFilters()` for an “admin restore” scenario.
> 2. Use `ExecuteUpdateAsync` to set `IsArchived = true` for enrollments older than a cutoff without loading all rows.
> 
> **Implementation Steps:**
> * // TODO: `ExecuteUpdateAsync` with `SetProperty` match your property names (Year, EnrolledAt, etc.)
> * // `await db.Enrollments`
> * // `.Where(/* your predicate */)`
> * // `.ExecuteUpdateAsync(s => s.SetProperty(e => e.IsArchived, true), cancellationToken);`
> 
> **What You Should See:**
> * **SQL Log Output:** Shows a single `UPDATE "Enrollments" SET "IsArchived" = true WHERE ...` statement, not one `UPDATE` per row.
> * **Verify in pgAdmin:** Run the following validation snippet to check your table state:
>   ```sql
>   SELECT COUNT(*) FROM "Enrollments" WHERE "IsArchived" = true;
>   ```
>   *Expected Behavior:* The return count should match the number of enrollments older than your cutoff date.
> 
> *Checkpoint:* SQL log shows a single `UPDATE` (or provider-equivalent), not thousands of individual updates.

#### Troubleshooting:
* **`ExecuteUpdateAsync` not found:** This requires EF Core 7+. Confirm your `Microsoft.EntityFrameworkCore` package version is 10.x (it should be if you followed M4 setup).
* **`IsArchived` column does not exist:** Add an `IsArchived` property to your `Enrollment` entity, run a migration, and apply it before using `ExecuteUpdateAsync`.
* **Query filter hides archived rows:** If you added `HasQueryFilter(e => !e.IsArchived)`, normal queries will exclude archived enrollments. Use `IgnoreQueryFilters()` in an admin endpoint to see them.
* **`IsDeleted` soft-delete filter not working:** Confirm the filter is applied in `StudentConfiguration` and that you are **NOT** calling `IgnoreQueryFilters()` in your normal queries.
