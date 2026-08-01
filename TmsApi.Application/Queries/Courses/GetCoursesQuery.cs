using MediatR;
using TmsApi.Application.DTOs;

namespace TmsApi.Application.Queries.Courses;

public sealed record GetCoursesQuery(PagedRequest Paging)
    : IRequest<PagedResponse<CourseResponseDto>>;