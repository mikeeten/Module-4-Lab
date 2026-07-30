using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TmsApi.Infrastructure.Persistence;
using TmsApi.Domain.Entities;


namespace TmsApi.Api.Controllers;

[ApiController]
[Route("api/dashboard")]
public class DashboardController(TmsDbContext context) : ControllerBase
{
    // 1. Paged list of students (page size = 20, stable sort by Name)
    [HttpGet("students")]
    public async Task<IActionResult> GetPagedStudents(
        [FromQuery] int page = 1,
        CancellationToken cancellationToken = default)
    {
        const int pageSize = 20;

        var students = await context.Students
            .OrderBy(s => s.Name) // stable sort
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return Ok(students);
    }

    // 2. Top 5 courses by enrollment count
    [HttpGet("top-courses")]
    public async Task<IActionResult> GetTopCourses(CancellationToken cancellationToken = default)
    {
        var courses = await context.Courses
            .Select(c => new
            {
                c.Title,
                EnrollmentCount = c.Enrollments.Count
            })
            .OrderByDescending(x => x.EnrollmentCount)
            .Take(5)
            .ToListAsync(cancellationToken);

        return Ok(courses);
    }
}
