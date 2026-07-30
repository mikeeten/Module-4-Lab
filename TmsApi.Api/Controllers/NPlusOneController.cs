using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TmsApi.Infrastructure.Persistence;

namespace TmsApi.Api.Controllers;

[ApiController]
[Route("api/nplusone")]
public class NPlusOneController(TmsDbContext db) : ControllerBase
{
    // Part A: Intentional N+1 pattern
    [HttpGet("intentional")]
    public async Task<IActionResult> IntentionalNPlusOne(CancellationToken cancellationToken)
    {
        Console.WriteLine("\n>>> Running Intentional N+1 demo...");

        var students = await db.Students
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        foreach (var s in students)
        {
            // Each loop iteration triggers a separate SQL query
            var count = await db.Enrollments
                .AsNoTracking()
                .CountAsync(e => e.StudentId == s.Id, cancellationToken);

            Console.WriteLine($"{s.Name}: {count} enrollments");
        }

        return Ok("Check console/logs for N+1 queries.");
    }

    // Part B: Fix with shaped query (projection)
    [HttpGet("shaped")]
    public async Task<IActionResult> ShapedQuery(CancellationToken cancellationToken)
    {
        Console.WriteLine("\n>>> Running Shaped Query demo...");

        var report = await db.Students
            .AsNoTracking()
            .Select(s => new
            {
                s.Name,
                EnrollmentCount = s.Enrollments.Count
            })
            .ToListAsync(cancellationToken);

        foreach (var r in report)
        {
            Console.WriteLine($"{r.Name}: {r.EnrollmentCount} enrollments");
        }

        return Ok(report);
    }

    // Alternative: Fix with Include (loads full enrollment objects)
    [HttpGet("include")]
    public async Task<IActionResult> IncludeQuery(CancellationToken cancellationToken)
    {
        Console.WriteLine("\n>>> Running Include demo...");

        var students = await db.Students
            .AsNoTracking()
            .Include(s => s.Enrollments)
            .ToListAsync(cancellationToken);

        foreach (var s in students)
        {
            Console.WriteLine($"{s.Name}: {s.Enrollments.Count} enrollments");
        }

        return Ok("Check console/logs for single query with JOIN.");
    }
}
