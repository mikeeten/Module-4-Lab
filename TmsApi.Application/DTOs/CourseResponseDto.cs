namespace TmsApi.Application.DTOs;

// ✅ Reason: Immutable record DTO → prevents circular reference crashes.
// ✅ Reason: EnrollmentCount is computed, no navigation property leaks.
public record CourseResponseDto(
    int Id,
    string Code,
    string Title,
    int MaxCapacity,
    int EnrollmentCount
);
