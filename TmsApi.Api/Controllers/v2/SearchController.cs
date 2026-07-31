using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace TmsApi.Api.Controllers.V2;

[ApiController]
[Route("api/v{version:apiVersion}/courses")]
public class CoursesController2 : ControllerBase
{
    [HttpGet("search")]
    [EnableRateLimiting("search")]
    public async Task<IActionResult> SearchCourses([FromQuery] string? term, CancellationToken ct)
    {
        // Replace with mediator call in your project
        await Task.Delay(100, ct); // simulate search
        return Ok(new[] { $"Result for {term}" });
    }
}
