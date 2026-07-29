using Microsoft.EntityFrameworkCore;
using TmsApi.Data;
using TmsApi.Entities;

namespace TmsApi.Services;

public class CourseService(TmsDbContext context, ILogger<CourseService> logger) : ICourseService
{
    public async Task<Course?> GetByIdAsync(int id, CancellationToken ct)
    {
        // ✅ Reason: AsNoTracking → read-only query, avoids EF change tracking overhead.
        return await context.Courses
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, ct);
    }

    public async Task<Course> CreateAsync(Course course, CancellationToken ct)
    {
        // ✅ Reason: Adds new course to DbSet, persists with SaveChangesAsync.
        context.Courses.Add(course);
        await context.SaveChangesAsync(ct);

        // ✅ Reason: Logging at service boundary → audit trail for course creation.
        logger.LogInformation("Course {Code} created with Id {Id}", course.Code, course.Id);

        return course;
    }
}
