using TmsApi.Entities;

namespace TmsApi.Services;

public interface ICourseService
{
    Task<Course?> GetByIdAsync(int id, CancellationToken ct);
    // ✅ Reason: Abstract contract for fetching a single course.
    // Keeps controllers thin and testable by isolating persistence logic.

    Task<Course> CreateAsync(Course course, CancellationToken ct);
    // ✅ Reason: Abstract contract for creating a course.
    // Allows business rules and logging to live in the service layer.
}
