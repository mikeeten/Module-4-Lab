namespace TmsApi.Application.DTOs;

// ✅ Reason: Detail shape includes links array for discoverability.
public record UpdateCourseDto
{
    public required string Title { get; init; }
}
