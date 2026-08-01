using MediatR;
using TmsApi.Application.DTOs;

namespace TmsApi.Application.Queries.Courses;

public sealed record GetCourseQuery(string Code) 
    : IRequest<CourseResponseDto?>;