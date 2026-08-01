using MediatR;
using TmsApi.Application.DTOs;
using TmsApi.Application.Interfaces;
using TmsApi.Application.Queries.Courses;

namespace TmsApi.Application.Queries.Courses;

public class GetCoursesQueryHandler : IRequestHandler<GetCoursesQuery, PagedResponse<CourseResponseDto>>
{
    private readonly ICourseService _courses;

    public GetCoursesQueryHandler(ICourseService courses)
    {
        _courses = courses;
    }

    public async Task<PagedResponse<CourseResponseDto>> Handle(GetCoursesQuery request, CancellationToken ct)
    {
        return await _courses.GetCoursesAsync(request.Paging, ct);
    }
}
