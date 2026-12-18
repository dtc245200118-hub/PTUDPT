using CourseService.Data;
using CourseService.Entities;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using StudyPortal.Grpc.Course;

namespace CourseService.Services;

public sealed class CourseGrpcService(
    CourseDbContext dbContext,
    ILogger<CourseGrpcService> logger) : CourseGrpc.CourseGrpcBase
{
    public override async Task<GetCoursesResponse> GetCourses(
        GetCoursesRequest request,
        ServerCallContext context)
    {
        IQueryable<CourseEntity> query = dbContext.Courses.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Semester))
        {
            var semester = request.Semester.Trim();
            query = query.Where(c => c.SemesterOffered == semester);
        }

        if (!string.IsNullOrWhiteSpace(request.Department))
        {
            var dept = request.Department.Trim().ToLower();
            query = query.Where(c => c.Department.ToLower().Contains(dept));
        }

        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var kw = request.Keyword.Trim().ToLower();
            query = query.Where(c =>
                c.CourseCode.ToLower().Contains(kw) ||
                c.Title.ToLower().Contains(kw) ||
                c.Instructor.ToLower().Contains(kw) ||
                c.Department.ToLower().Contains(kw));
        }

        if (request.HasIsActive)
        {
            query = query.Where(c => c.IsActive == request.IsActive);
        }

        var courses = await query
            .OrderBy(c => c.CourseCode)
            .ToListAsync(context.CancellationToken);

        var requestedFields = request.Fields.Count > 0
            ? new HashSet<string>(request.Fields, StringComparer.OrdinalIgnoreCase)
            : null;

        logger.LogInformation(
            "GetCourses returned {Count} records (ProjectedFields={Fields})",
            courses.Count,
            requestedFields is null ? "ALL" : string.Join(",", requestedFields));

        var response = new GetCoursesResponse();
        response.Courses.AddRange(courses.Select(c => MapCourse(c, requestedFields)));
        return response;
    }

    public override async Task<CourseReply> GetCourseById(
        GetCourseByIdRequest request,
        ServerCallContext context)
    {
        var course = await dbContext.Courses
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.Id, context.CancellationToken);

        if (course is null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Course with id {request.Id} was not found."));
        }

        return new CourseReply { Course = MapCourse(course, null) };
    }

    public override async Task<CourseReply> GetCourseByCode(
        GetCourseByCodeRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.CourseCode))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "course_code is required."));
        }

        var code = request.CourseCode.Trim().ToUpperInvariant();
        var course = await dbContext.Courses
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.CourseCode.ToUpper() == code, context.CancellationToken);

        if (course is null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Course '{code}' was not found."));
        }

        return new CourseReply { Course = MapCourse(course, null) };
    }

    public override async Task<GetCoursesResponse> GetCoursesByIds(
        GetCoursesByIdsRequest request,
        ServerCallContext context)
    {
        var ids = request.Ids.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new GetCoursesResponse();
        }

        var courses = await dbContext.Courses
            .AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .ToListAsync(context.CancellationToken);

        var response = new GetCoursesResponse();
        response.Courses.AddRange(courses.Select(c => MapCourse(c, null)));
        return response;
    }

    public override async Task<CourseReply> CreateCourse(
        CreateCourseRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.CourseCode) ||
            string.IsNullOrWhiteSpace(request.Title) ||
            string.IsNullOrWhiteSpace(request.Department) ||
            string.IsNullOrWhiteSpace(request.Instructor) ||
            string.IsNullOrWhiteSpace(request.SemesterOffered))
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "course_code, title, department, instructor, and semester_offered are required."));
        }

        if (request.Credits is < 1 or > 12)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "credits must be between 1 and 12."));
        }

        if (request.MaxCapacity is < 1 or > 500)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "max_capacity must be between 1 and 500."));
        }

        var normalizedCode = request.CourseCode.Trim().ToUpperInvariant();
        var exists = await dbContext.Courses.AnyAsync(
            c => c.CourseCode.ToUpper() == normalizedCode,
            context.CancellationToken);

        if (exists)
        {
            throw new RpcException(new Status(
                StatusCode.AlreadyExists,
                $"Course '{normalizedCode}' already exists."));
        }

        var entity = new CourseEntity
        {
            CourseCode = normalizedCode,
            Title = request.Title.Trim(),
            Credits = request.Credits,
            Department = request.Department.Trim(),
            Instructor = request.Instructor.Trim(),
            SemesterOffered = request.SemesterOffered.Trim(),
            MaxCapacity = request.MaxCapacity,
            Description = request.Description?.Trim() ?? string.Empty,
            IsActive = request.IsActive
        };

        dbContext.Courses.Add(entity);
        await dbContext.SaveChangesAsync(context.CancellationToken);

        logger.LogInformation("Created course {CourseCode} (Id={Id})", entity.CourseCode, entity.Id);
        return new CourseReply { Course = MapCourse(entity, null) };
    }

    public override async Task<CourseReply> UpdateCourseCapacity(
        UpdateCourseCapacityRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.CourseCode))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "course_code is required."));
        }

        if (request.MaxCapacity is < 1 or > 500)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "max_capacity must be between 1 and 500."));
        }

        var code = request.CourseCode.Trim().ToUpperInvariant();
        var course = await dbContext.Courses
            .FirstOrDefaultAsync(c => c.CourseCode.ToUpper() == code, context.CancellationToken);

        if (course is null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Course '{code}' was not found."));
        }

        course.MaxCapacity = request.MaxCapacity;
        await dbContext.SaveChangesAsync(context.CancellationToken);

        logger.LogInformation("Updated course {CourseCode} max capacity to {MaxCapacity}", course.CourseCode, course.MaxCapacity);
        return new CourseReply { Course = MapCourse(course, null) };
    }

    private static CourseMessage MapCourse(CourseEntity entity, HashSet<string>? requestedFields)
    {
        var includeAll = requestedFields is null || requestedFields.Count == 0;
        var msg = new CourseMessage { Id = entity.Id };

        if (includeAll || requestedFields!.Contains("courseCode"))
            msg.CourseCode = entity.CourseCode;

        if (includeAll || requestedFields!.Contains("title"))
            msg.Title = entity.Title;

        if (includeAll || requestedFields!.Contains("credits"))
            msg.Credits = entity.Credits;

        if (includeAll || requestedFields!.Contains("department"))
            msg.Department = entity.Department;

        if (includeAll || requestedFields!.Contains("instructor"))
            msg.Instructor = entity.Instructor;

        if (includeAll || requestedFields!.Contains("semesterOffered"))
            msg.SemesterOffered = entity.SemesterOffered;

        if (includeAll || requestedFields!.Contains("maxCapacity"))
            msg.MaxCapacity = entity.MaxCapacity;

        if (includeAll || requestedFields!.Contains("description"))
            msg.Description = entity.Description;

        if (includeAll || requestedFields!.Contains("isActive"))
            msg.IsActive = entity.IsActive;

        return msg;
    }
}
