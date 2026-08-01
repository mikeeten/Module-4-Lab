using MediatR;
using TmsApi.Application.DTOs;
using TmsApi.Application.Interfaces;
using TmsApi.Application.Queries.Courses;

namespace TmsApi.Application.Queries.Courses;

public class GetCourseQueryHandler : IRequestHandler<GetCourseQuery, CourseResponseDto?>
{
    private readonly ICourseService _courses;

    public GetCourseQueryHandler(ICourseService courses)
    {
        _courses = courses;
    }

    public async Task<CourseResponseDto?> Handle(GetCourseQuery request, CancellationToken ct)
    {
        var course = await _courses.GetByCodeAsync(request.Code, ct);
        if (course is null) return null;

        return new CourseResponseDto(
            course.Id,
            course.Code,
            course.Title,
            course.MaxCapacity,
            course.Enrollments.Count
        );
    }
}
