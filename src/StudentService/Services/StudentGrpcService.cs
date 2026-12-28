using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using StudentService.Data;
using StudentService.Entities;
using StudyPortal.Grpc.Student;
using StudyPortal.Shared;

namespace StudentService.Services;

public sealed class StudentGrpcService(
    StudentDbContext dbContext,
    ILogger<StudentGrpcService> logger) : StudentGrpc.StudentGrpcBase
{
    private static readonly HashSet<string> ValidAcademicStatuses =
        new(StringComparer.OrdinalIgnoreCase) { "Active", "OnLeave", "Graduated" };

    private static readonly HashSet<string> ValidEnrollmentStatuses =
        new(StringComparer.OrdinalIgnoreCase) { "Enrolled", "Completed", "Dropped", "Failed" };

    public override async Task<GetStudentsResponse> GetStudents(
        GetStudentsRequest request,
        ServerCallContext context)
    {
        IQueryable<StudentEntity> query = dbContext.Students.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Major))
        {
            var major = request.Major.Trim().ToLower();
            query = query.Where(s => s.Major.ToLower().Contains(major));
        }

        if (!string.IsNullOrWhiteSpace(request.AcademicStatus))
        {
            var status = request.AcademicStatus.Trim().ToLower();
            query = query.Where(s => s.AcademicStatus.ToLower() == status);
        }

        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var kw = request.Keyword.Trim().ToLower();
            query = query.Where(s =>
                s.StudentCode.ToLower().Contains(kw) ||
                s.FullName.ToLower().Contains(kw) ||
                s.Email.ToLower().Contains(kw) ||
                s.Major.ToLower().Contains(kw));
        }

        var students = await query
            .OrderBy(s => s.StudentCode)
            .ToListAsync(context.CancellationToken);

        var requestedFields = request.Fields.Count > 0
            ? new HashSet<string>(request.Fields, StringComparer.OrdinalIgnoreCase)
            : null;

        logger.LogInformation(
            "GetStudents returned {Count} records (ProjectedFields={Fields})",
            students.Count,
            requestedFields is null ? "ALL" : string.Join(",", requestedFields));

        var response = new GetStudentsResponse();
        response.Students.AddRange(students.Select(s => MapStudent(s, requestedFields)));
        return response;
    }

    public override async Task<StudentReply> GetStudentById(
        GetStudentByIdRequest request,
        ServerCallContext context)
    {
        var student = await dbContext.Students
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.Id, context.CancellationToken);

        if (student is null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Student with id {request.Id} was not found."));
        }

        return new StudentReply { Student = MapStudent(student, null) };
    }

    public override async Task<StudentReply> GetStudentByCode(
        GetStudentByCodeRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.StudentCode))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "student_code is required."));
        }

        var normalizedCode = request.StudentCode.Trim().ToUpperInvariant();
        var student = await dbContext.Students
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.StudentCode.ToUpper() == normalizedCode, context.CancellationToken);

        if (student is null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Student with code '{normalizedCode}' was not found."));
        }

        return new StudentReply { Student = MapStudent(student, null) };
    }

    public override async Task<GetStudentsResponse> GetStudentsByIds(
        GetStudentsByIdsRequest request,
        ServerCallContext context)
    {
        var ids = request.Ids.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new GetStudentsResponse();
        }

        var students = await dbContext.Students
            .AsNoTracking()
            .Where(s => ids.Contains(s.Id))
            .ToListAsync(context.CancellationToken);

        var response = new GetStudentsResponse();
        response.Students.AddRange(students.Select(s => MapStudent(s, null)));
        return response;
    }

    public override async Task<GetEnrollmentsResponse> GetEnrollments(
        GetEnrollmentsRequest request,
        ServerCallContext context)
    {
        IQueryable<EnrollmentEntity> query = dbContext.Enrollments
            .AsNoTracking()
            .Include(e => e.Student);

        if (!string.IsNullOrWhiteSpace(request.StudentCode))
        {
            var code = request.StudentCode.Trim().ToUpperInvariant();
            query = query.Where(e => e.Student != null && e.Student.StudentCode.ToUpper() == code);
        }

        if (!string.IsNullOrWhiteSpace(request.CourseCode))
        {
            var courseCode = request.CourseCode.Trim().ToUpperInvariant();
            query = query.Where(e => e.CourseCode.ToUpper() == courseCode);
        }

        if (!string.IsNullOrWhiteSpace(request.Semester))
        {
            var semester = request.Semester.Trim();
            query = query.Where(e => e.Semester == semester);
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            var status = request.Status.Trim().ToLower();
            query = query.Where(e => e.Status.ToLower() == status);
        }

        var enrollments = await query
            .OrderByDescending(e => e.Semester)
            .ThenBy(e => e.CourseCode)
            .ToListAsync(context.CancellationToken);

        var response = new GetEnrollmentsResponse();
        response.Enrollments.AddRange(enrollments.Select(MapEnrollment));
        return response;
    }

    public override async Task<GetEnrollmentsResponse> GetEnrollmentsByStudentIds(
        GetEnrollmentsByStudentIdsRequest request,
        ServerCallContext context)
    {
        var ids = request.StudentIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new GetEnrollmentsResponse();
        }

        IQueryable<EnrollmentEntity> query = dbContext.Enrollments
            .AsNoTracking()
            .Where(e => ids.Contains(e.StudentId));

        if (!string.IsNullOrWhiteSpace(request.Semester))
        {
            var semester = request.Semester.Trim();
            query = query.Where(e => e.Semester == semester);
        }

        if (!string.IsNullOrWhiteSpace(request.CourseCode))
        {
            var courseCode = request.CourseCode.Trim().ToUpperInvariant();
            query = query.Where(e => e.CourseCode.ToUpper() == courseCode);
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            var status = request.Status.Trim().ToLower();
            query = query.Where(e => e.Status.ToLower() == status);
        }

        var enrollments = await query
            .OrderByDescending(e => e.Semester)
            .ThenBy(e => e.CourseCode)
            .ToListAsync(context.CancellationToken);

        var response = new GetEnrollmentsResponse();
        response.Enrollments.AddRange(enrollments.Select(MapEnrollment));
        return response;
    }

    public override async Task<GetEnrollmentsResponse> GetEnrollmentsByCourseIds(
        GetEnrollmentsByCourseIdsRequest request,
        ServerCallContext context)
    {
        var ids = request.CourseIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new GetEnrollmentsResponse();
        }

        IQueryable<EnrollmentEntity> query = dbContext.Enrollments
            .AsNoTracking()
            .Where(e => ids.Contains(e.CourseId));

        if (!string.IsNullOrWhiteSpace(request.Semester))
        {
            var semester = request.Semester.Trim();
            query = query.Where(e => e.Semester == semester);
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            var status = request.Status.Trim().ToLower();
            query = query.Where(e => e.Status.ToLower() == status);
        }

        var enrollments = await query
            .OrderByDescending(e => e.Semester)
            .ThenBy(e => e.StudentId)
            .ToListAsync(context.CancellationToken);

        var response = new GetEnrollmentsResponse();
        response.Enrollments.AddRange(enrollments.Select(MapEnrollment));
        return response;
    }

    public override async Task<StudentReply> CreateStudent(
        CreateStudentRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.StudentCode) ||
            string.IsNullOrWhiteSpace(request.FullName) ||
            string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Major))
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "student_code, full_name, email, and major are required."));
        }

        var normalizedCode = request.StudentCode.Trim().ToUpperInvariant();
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var status = string.IsNullOrWhiteSpace(request.AcademicStatus) ? "Active" : request.AcademicStatus.Trim();

        if (!ValidAcademicStatuses.TryGetValue(status, out var canonicalStatus))
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                $"Invalid academic_status '{status}'. Allowed: Active, OnLeave, Graduated."));
        }

        var exists = await dbContext.Students.AnyAsync(
            s => s.StudentCode.ToUpper() == normalizedCode || s.Email.ToLower() == normalizedEmail,
            context.CancellationToken);

        if (exists)
        {
            throw new RpcException(new Status(
                StatusCode.AlreadyExists,
                $"Student with code '{normalizedCode}' or email '{normalizedEmail}' already exists."));
        }

        var entity = new StudentEntity
        {
            StudentCode = normalizedCode,
            FullName = request.FullName.Trim(),
            Email = normalizedEmail,
            Major = request.Major.Trim(),
            CohortYear = request.CohortYear > 2000 ? request.CohortYear : DateTime.UtcNow.Year,
            AcademicStatus = canonicalStatus
        };

        dbContext.Students.Add(entity);
        await dbContext.SaveChangesAsync(context.CancellationToken);

        logger.LogInformation("Created student {StudentCode} (Id={Id})", entity.StudentCode, entity.Id);
        return new StudentReply { Student = MapStudent(entity, null) };
    }

    public override async Task<EnrollmentReply> CreateEnrollment(
        CreateEnrollmentRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.StudentCode) ||
            request.CourseId <= 0 ||
            string.IsNullOrWhiteSpace(request.CourseCode) ||
            string.IsNullOrWhiteSpace(request.Semester))
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "student_code, course_id, course_code, and semester are required."));
        }

        var studentCode = request.StudentCode.Trim().ToUpperInvariant();
        var courseCode = request.CourseCode.Trim().ToUpperInvariant();
        var semester = request.Semester.Trim();

        var student = await dbContext.Students
            .FirstOrDefaultAsync(s => s.StudentCode.ToUpper() == studentCode, context.CancellationToken);

        if (student is null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Student '{studentCode}' was not found."));
        }

        if (string.Equals(student.AcademicStatus, "OnLeave", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(student.AcademicStatus, "Graduated", StringComparison.OrdinalIgnoreCase))
        {
            throw new RpcException(new Status(
                StatusCode.FailedPrecondition,
                $"Student '{studentCode}' has status '{student.AcademicStatus}' and cannot enroll in new courses."));
        }

        var duplicate = await dbContext.Enrollments.AnyAsync(
            e => e.StudentId == student.Id &&
                 e.CourseId == request.CourseId &&
                 e.Semester == semester &&
                 e.Status != "Dropped",
            context.CancellationToken);

        if (duplicate)
        {
            throw new RpcException(new Status(
                StatusCode.AlreadyExists,
                $"Student '{studentCode}' is already enrolled in '{courseCode}' for semester '{semester}'."));
        }

        var enrollment = new EnrollmentEntity
        {
            StudentId = student.Id,
            CourseId = request.CourseId,
            CourseCode = courseCode,
            Semester = semester,
            Status = "Enrolled",
            EnrolledAt = DateTime.UtcNow
        };

        dbContext.Enrollments.Add(enrollment);
        await dbContext.SaveChangesAsync(context.CancellationToken);

        logger.LogInformation(
            "Enrolled student {StudentCode} into {CourseCode} for semester {Semester} (EnrollmentId={EnrollmentId})",
            studentCode,
            courseCode,
            semester,
            enrollment.Id);

        return new EnrollmentReply { Enrollment = MapEnrollment(enrollment) };
    }

    public override async Task<EnrollmentReply> UpdateEnrollmentGrade(
        UpdateEnrollmentGradeRequest request,
        ServerCallContext context)
    {
        if (request.EnrollmentId <= 0)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "enrollment_id must be positive."));
        }

        if (request.MidtermScore is < 0 or > 10 || request.FinalScore is < 0 or > 10)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Scores must be between 0.0 and 10.0."));
        }

        var enrollment = await dbContext.Enrollments
            .FirstOrDefaultAsync(e => e.Id == request.EnrollmentId, context.CancellationToken);

        if (enrollment is null)
        {
            throw new RpcException(new Status(
                StatusCode.NotFound,
                $"Enrollment with id {request.EnrollmentId} was not found."));
        }

        if (string.Equals(enrollment.Status, "Dropped", StringComparison.OrdinalIgnoreCase))
        {
            throw new RpcException(new Status(
                StatusCode.FailedPrecondition,
                $"Cannot update grades for dropped enrollment {request.EnrollmentId}."));
        }

        var (total, gpa, letter, passed) = GradeCalculator.Compute(request.MidtermScore, request.FinalScore);

        enrollment.MidtermScore = Math.Round(request.MidtermScore, 2);
        enrollment.FinalScore = Math.Round(request.FinalScore, 2);
        enrollment.TotalScore = total;
        enrollment.GradePoint = gpa;
        enrollment.LetterGrade = letter;
        enrollment.Status = passed ? "Completed" : "Failed";

        await dbContext.SaveChangesAsync(context.CancellationToken);

        logger.LogInformation(
            "Updated grades for EnrollmentId={EnrollmentId}: Total={Total}, Letter={Letter}, Status={Status}",
            enrollment.Id,
            enrollment.TotalScore,
            enrollment.LetterGrade,
            enrollment.Status);

        return new EnrollmentReply { Enrollment = MapEnrollment(enrollment) };
    }

    public override async Task<EnrollmentReply> UpdateEnrollmentStatus(
        UpdateEnrollmentStatusRequest request,
        ServerCallContext context)
    {
        if (request.EnrollmentId <= 0)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "enrollment_id must be positive."));
        }

        if (string.IsNullOrWhiteSpace(request.Status) ||
            !ValidEnrollmentStatuses.TryGetValue(request.Status.Trim(), out var canonicalStatus))
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                $"Invalid enrollment status '{request.Status}'. Allowed: Enrolled, Completed, Dropped, Failed."));
        }

        var enrollment = await dbContext.Enrollments
            .FirstOrDefaultAsync(e => e.Id == request.EnrollmentId, context.CancellationToken);

        if (enrollment is null)
        {
            throw new RpcException(new Status(
                StatusCode.NotFound,
                $"Enrollment with id {request.EnrollmentId} was not found."));
        }

        enrollment.Status = canonicalStatus;
        await dbContext.SaveChangesAsync(context.CancellationToken);

        logger.LogInformation(
            "Updated EnrollmentId={EnrollmentId} status to {Status}",
            enrollment.Id,
            enrollment.Status);

        return new EnrollmentReply { Enrollment = MapEnrollment(enrollment) };
    }

    private static StudentMessage MapStudent(StudentEntity entity, HashSet<string>? requestedFields)
    {
        var includeAll = requestedFields is null || requestedFields.Count == 0;
        var msg = new StudentMessage { Id = entity.Id };

        if (includeAll || requestedFields!.Contains("studentCode"))
            msg.StudentCode = entity.StudentCode;

        if (includeAll || requestedFields!.Contains("fullName"))
            msg.FullName = entity.FullName;

        if (includeAll || requestedFields!.Contains("email"))
            msg.Email = entity.Email;

        if (includeAll || requestedFields!.Contains("major"))
            msg.Major = entity.Major;

        if (includeAll || requestedFields!.Contains("cohortYear"))
            msg.CohortYear = entity.CohortYear;

        if (includeAll || requestedFields!.Contains("academicStatus"))
            msg.AcademicStatus = entity.AcademicStatus;

        return msg;
    }

    private static EnrollmentMessage MapEnrollment(EnrollmentEntity entity)
    {
        var msg = new EnrollmentMessage
        {
            Id = entity.Id,
            StudentId = entity.StudentId,
            CourseId = entity.CourseId,
            CourseCode = entity.CourseCode,
            Semester = entity.Semester,
            Status = entity.Status,
            LetterGrade = entity.LetterGrade ?? string.Empty,
            // Luôn lưu theo UTC; SQLite đọc lên mất Kind nên phải gắn lại để không bị hiểu thành giờ địa phương.
            EnrolledAt = DateTime.SpecifyKind(entity.EnrolledAt, DateTimeKind.Utc).ToString("O")
        };

        if (entity.MidtermScore.HasValue)
            msg.MidtermScore = entity.MidtermScore.Value;
        if (entity.FinalScore.HasValue)
            msg.FinalScore = entity.FinalScore.Value;
        if (entity.TotalScore.HasValue)
            msg.TotalScore = entity.TotalScore.Value;
        if (entity.GradePoint.HasValue)
            msg.GradePoint = entity.GradePoint.Value;

        return msg;
    }
}
