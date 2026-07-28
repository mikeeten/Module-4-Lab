using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TmsApi.Data;

namespace TmsApi.Controllers;

[ApiController]
[Route("api/archive")]
public class ArchiveController(TmsDbContext db) : ControllerBase
{
    // Normal query (soft-delete filter applied)
    [HttpGet("students")]
    public async Task<IActionResult> GetActiveStudents(CancellationToken cancellationToken)
    {
        var students = await db.Students.AsNoTracking().ToListAsync(cancellationToken);
        return Ok(students);
    }

    // Admin restore query (ignores filter)
    [HttpGet("students-admin")]
    public async Task<IActionResult> GetAllStudents(CancellationToken cancellationToken)
    {
        var students = await db.Students
            .IgnoreQueryFilters()
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return Ok(students);
    }

    // Bulk archive enrollments older than cutoff
    [HttpPost("archive-enrollments")]
    public async Task<IActionResult> ArchiveOldEnrollments([FromQuery] DateTime cutoff, CancellationToken cancellationToken)
    {
        var affected = await db.Enrollments
            .Where(e => e.EnrolledAt < cutoff)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.IsArchived, true), cancellationToken);

        return Ok(new { ArchivedCount = affected });
    }
}
// 
