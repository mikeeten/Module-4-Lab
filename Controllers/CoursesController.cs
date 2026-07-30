using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using TmsApi.Dtos;
using TmsApi.Services;

namespace TmsApi.Controllers;

[ApiController]
[Route("api/courses")]
public class CoursesController(
    ICourseService courseService,
    LinkGenerator linkGenerator) : ControllerBase
{
    [HttpGet("{id:int}", Name = nameof(GetCourseById))]
    public async Task<IActionResult> GetCourseById(int id, CancellationToken ct)
    {
        var course = await courseService.GetByIdAsync(id, ct);
        if (course is null) return NotFound();

        // ✅ Build links using LinkGenerator
        var links = new List<LinkDto>
        {
            new(
                Href: linkGenerator.GetPathByName(HttpContext, nameof(GetCourseById), new { id })!,
                Rel: "self",
                Method: "GET"
            ),
            new(
                Href: linkGenerator.GetPathByName(HttpContext, nameof(GetCourseById), new { id })!,
                Rel: "update",
                Method: "PUT"
            ),
            new(
                Href: linkGenerator.GetPathByName(HttpContext, nameof(GetCourseById), new { id })!,
                Rel: "delete",
                Method: "DELETE"
            ),
            new(
                Href: linkGenerator.GetPathByName(HttpContext, "ListCourseEnrollments", new { courseId = id })!,
                Rel: "enrollments",
                Method: "GET"
            )
        };

        // ✅ Conditional enroll link if course not full
        if (course.EnrollmentCount < course.MaxCapacity)
        {
            links.Add(new LinkDto(
                Href: linkGenerator.GetPathByName(HttpContext, "ListCourseEnrollments", new { courseId = id })!,
                Rel: "enroll",
                Method: "POST"
            ));
        }

        var detailDto = new CourseDetailDto
        {
            Id = course.Id,
            Code = course.Code,
            Title = course.Title,
            MaxCapacity = course.MaxCapacity,
            EnrollmentCount = course.EnrollmentCount,
            Links = links
        };

        return Ok(detailDto);
    }
}
