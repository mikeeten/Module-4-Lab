using Microsoft.EntityFrameworkCore;
using TmsApi.Infrastructure.Persistence;
using TmsApi.Application.DTOs;
using TmsApi.Domain.Entities;
using TmsApi.Infrastructure.Persistence.Configurations;
using Microsoft.Extensions.Logging;
using TmsApi.Application.Interfaces;
using TmsApi.Application.Courses.Commands; // make sure this is at the top

namespace TmsApi.Infrastructure.Persistence;

public class CourseService(TmsDbContext context, ILogger<CourseService> logger) : ICourseService
{
    // ✅ Get a single course by Id
    public Task<CourseResponseDto?> GetByIdAsync(int id, CancellationToken ct) =>
        context.Courses
            .AsNoTracking() // read-only query, avoids EF tracking overhead
            .Where(c => c.Id == id)
            .Select(c => new CourseResponseDto(
                c.Id,
                c.Code,
                c.Title,
                c.MaxCapacity,
                c.Enrollments.Count // EF translates to SQL COUNT(*)
            ))
            .FirstOrDefaultAsync(ct);

    // ✅ Create a new course
    public async Task<CourseResponseDto> CreateAsync(CreateCourseRequest request, CancellationToken ct)
    {
        var course = new Course
        {
            Code = request.Code,
            Title = request.Title,
            MaxCapacity = request.MaxCapacity
        };

        context.Courses.Add(course);
        await context.SaveChangesAsync(ct);

        logger.LogInformation("Created course {CourseId} ({Code})", course.Id, course.Code);

        // Re-query with projection to return DTO
        return (await GetByIdAsync(course.Id, ct))!;
    }

    // ✅ Check if a course code already exists (duplicate prevention)
    public Task<bool> CodeExistsAsync(string code, CancellationToken ct) =>
        context.Courses
            .AsNoTracking()
            .AnyAsync(c => c.Code == code, ct);
    // EF translates to SELECT EXISTS → efficient check

    // ✅ Paginated, filtered, and sorted course list
    public async Task<PagedResponse<CourseResponseDto>> GetCoursesAsync(PagedRequest request, CancellationToken ct)
    {
        IQueryable<Course> query = context.Courses.AsNoTracking();

        // Filtering (search by Title or Code, case-insensitive)
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            query = query.Where(c =>
                EF.Functions.ILike(c.Title, $"%{request.Search}%") ||
                EF.Functions.ILike(c.Code, $"%{request.Search}%"));
        }

        // Count BEFORE paging
        var totalCount = await query.CountAsync(ct);

        // Sorting (whitelist allowed columns)
        query = request.OrderBy switch
        {
            "Code" => request.Descending ? query.OrderByDescending(c => c.Code) : query.OrderBy(c => c.Code),
            "MaxCapacity" => request.Descending ? query.OrderByDescending(c => c.MaxCapacity) : query.OrderBy(c => c.MaxCapacity),
            _ => request.Descending ? query.OrderByDescending(c => c.Title) : query.OrderBy(c => c.Title)
        };

        // Paging + projection
        var items = await query
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(c => new CourseResponseDto(
                c.Id,
                c.Code,
                c.Title,
                c.MaxCapacity,
                c.Enrollments.Count
            ))
            .ToListAsync(ct);

        return new PagedResponse<CourseResponseDto>
        {
            Items = items,
            TotalCount = totalCount,
            Page = request.Page,
            PageSize = request.PageSize
        };
    }
        public async Task<Course?> GetByCodeAsync(string code, CancellationToken ct) => await context.Courses
        .Include(c => c.Enrollments)
        .FirstOrDefaultAsync(c => c.Code == code, ct);
     public async Task UpdateAsync(UpdateCourseCommand command, CancellationToken ct)
    {
        var course = await context.Courses.FindAsync(new object?[] { command.Id }, ct);
        if (course is null) throw new Exception($"Course {command.Id} not found.");

        course.Title = command.Title;
        await context.SaveChangesAsync(ct);
    }

    public async Task<List<Course>> GetAllAsync(CancellationToken ct)
   {
    return await context.Courses
        .Include(c => c.Enrollments)
        .ToListAsync(ct);
   }
        
}
