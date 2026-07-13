### Exercise 3: GroupBy, Aggregates, and Pagination

**Context:** The dashboard must show paged roster data and summary tiles. The database should do the math.

> [!NOTE]
> **Tasks**
> 
> 1. Implement a paged list of students: page size 20, page number as a parameter, stable sort by name (always `OrderBy` before `Skip`/`Take`).
> 2. Implement a summary query: top 5 courses by enrollment count with course title and count (same idea as quiz-style reporting).
> 
> **Implementation Steps:**
> * // TODO 1: Pagination `OrderBy`, `Skip((page - 1) * pageSize)`, `Take(pageSize)`, `ToListAsync` with `CancellationToken`.
> * // TODO 2: Top 5 courses by enrollment `GroupBy`, order by count, `Take(5)`.
> 
> *Checkpoint:* SQL log shows `LIMIT` / `OFFSET` and `GROUP BY` where appropriate.

#### Troubleshooting:
* **Client evaluation warning (“could not be translated”):** Your `GroupBy` projection uses a method EF cannot translate to SQL. Simplify the lambda to use only property access and aggregates (`Count()`, `Average()`) inside `Select`.
* **Pagination returns wrong rows:** You must `OrderBy` before `Skip`/`Take`. Without a stable sort, PostgreSQL may return rows in any order between pages.
* **Empty results:** Confirm you seeded enough enrollment rows in Exercise 2. Run the following verification query in pgAdmin to check your table state:
  ```sql
  SELECT COUNT(*) FROM "Enrollments";
  ```
