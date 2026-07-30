using TmsApi.Application.DTOs;
using TmsApi.Domain.Entities;
using TmsApi.Application.Courses.Commands;
namespace TmsApi.Application.Interfaces;

public interface ICourseService
{
    Task<CourseResponseDto?> GetByIdAsync(int id, CancellationToken ct);
    Task<CourseResponseDto> CreateAsync(CreateCourseRequest request, CancellationToken ct);

    Task<bool> CodeExistsAsync(string code, CancellationToken ct);
    // ✅ Reason: Pre-check for duplicate course codes → prevents DB crash on unique index violation.
    Task<PagedResponse<CourseResponseDto>> GetCoursesAsync(PagedRequest request, CancellationToken ct);

    Task<Course?> GetByCodeAsync(string code, CancellationToken ct);
    Task<List<Course>> GetAllAsync(CancellationToken ct);
    Task UpdateAsync(UpdateCourseCommand command, CancellationToken ct);
     
}
