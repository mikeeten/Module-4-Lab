using System.ComponentModel.DataAnnotations;

namespace TmsApi.Application.DTOs;

public record CreateCourseRequest
{
    [Required, RegularExpression(@"^[A-Z]{3}-\d{3}$",
        ErrorMessage = "Code must follow the pattern XXX-000 (e.g., CSE-101).")]
    public required string Code { get; init; }
    // ✅ Reason: Required + regex → ensures course codes follow strict format.

    [Required, MaxLength(200)]
    public required string Title { get; init; }
    // ✅ Reason: Required + max length → prevents empty or overly long titles.

    [Range(1, 200)]
    public int MaxCapacity { get; init; }
    // ✅ Reason: Range → ensures sensible course sizes (1–200).
}
