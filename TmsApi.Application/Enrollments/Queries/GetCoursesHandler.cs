using MediatR;
using TmsApi.Application.DTOs;
using TmsApi.Application.Interfaces;

namespace TmsApi.Application.Enrollments.Queries;

public record GetCoursesQuery() : IRequest<List<CourseResponseDto>>;

public class GetCoursesHandler(ICachedCourseService cachedService)
    : IRequestHandler<GetCoursesQuery, List<CourseResponseDto>>
{
    public async Task<List<CourseResponseDto>> Handle(GetCoursesQuery query, CancellationToken ct)
    {
        return await cachedService.GetAllCoursesAsync(ct);
    }
}
