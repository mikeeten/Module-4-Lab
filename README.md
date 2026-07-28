### Exercise 6: Two Migrations, Inspected

**Context:** Schema changes are code. You review them like any other pull request.

> [!NOTE]
> **Tasks**
> 
> 1. Create a first migration if Exercise 1 did not already cover the full graph; otherwise add a second migration for a deliberate change (for example add `Year` or `IsArchived` on `Enrollment`, or a `RowVersion` on `Student` for Exercise 8).
> 2. Record in your notes: what `Up()` does in plain language.
> 3. Practice rollback to the previous migration on a throwaway database only:
>    ```bash
>    dotnet ef database update PreviousMigrationName --project ... --startup-project ...
>    ```
> 
> *Checkpoint:* At least two migration files in the project; you can explain `Down()` for the latest one.

#### Troubleshooting:
* **Model snapshot conflicts:** One person adds a migration at a time; merge carefully.
* **Production:** Never run unchecked migrations; this lab stays on local or shared dev databases.
