using TmsApi.Dtos;

namespace TmsApi.Services;

public interface ICourseService
{
    Task<CourseResponseDto?> GetByIdAsync(int id, CancellationToken ct);
    // ✅ Reason: Returns DTO → no EF entity leaks.

    Task<CourseResponseDto> CreateAsync(CreateCourseRequest request, CancellationToken ct);
    // ✅ Reason: Accepts DTO → enforces validation and prevents entity binding issues.
}
