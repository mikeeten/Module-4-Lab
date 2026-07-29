using Microsoft.AspNetCore.Mvc;
using TmsApi.Entities;
using TmsApi.Services;

namespace TmsApi.Controllers;

[ApiController]
[Route("api/courses")] // ✅ Reason: RESTful resource-named route (plural noun, no verbs).
public class CoursesController(ICourseService courseService) : ControllerBase
{
    [HttpGet("{id:int}", Name = nameof(GetCourseById))]
    public async Task<IActionResult> GetCourseById(int id, CancellationToken ct)
    {
        // ✅ Reason: Calls service layer instead of DbContext directly.
        var course = await courseService.GetByIdAsync(id, ct);

        if (course is null) return NotFound(); 
        // ✅ Reason: Returns 404 when course not found → proper REST status code.

        return Ok(course); 
        // ✅ Reason: Returns 200 OK with course data.
    }

    [HttpPost]
    public async Task<IActionResult> CreateCourse(Course course, CancellationToken ct)
    {
        // ✅ Reason: Calls service layer to create course.
        var result = await courseService.CreateAsync(course, ct);

        return CreatedAtAction(nameof(GetCourseById), new { id = result.Id }, result);
        // ✅ Reason: Returns 201 Created + Location header pointing to new resource.
        // REST best practice: client knows where to fetch the newly created course.
    }
}
