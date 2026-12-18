using GraphQlGateway.GraphQL.Errors;
using GraphQlGateway.GraphQL.Types;
using GraphQlGateway.Services;
using HotChocolate;
using StudyPortal.Grpc.Course;
using StudyPortal.Grpc.Student;

namespace GraphQlGateway.GraphQL.Mutations;

[GraphQLDescription("GraphQL Mutations điều phối cập nhật dữ liệu xuống Student Service và Course Service qua gRPC")]
public sealed class StudyMutation
{
    [GraphQLDescription("Đăng ký học phần cho sinh viên: kiểm tra học phần & sĩ số tại Course Service và Student Service trước khi ghi nhận đăng ký.")]
    public async Task<EnrollStudentPayload> EnrollStudentAsync(
        EnrollStudentInput input,
        [Service] CourseGrpc.CourseGrpcClient courseClient,
        [Service] StudentGrpc.StudentGrpcClient studentClient,
        [Service] GrpcExecutor executor,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.StudentCode) ||
            string.IsNullOrWhiteSpace(input.CourseCode) ||
            string.IsNullOrWhiteSpace(input.Semester))
        {
            throw new GatewayException(
                "VALIDATION_ERROR",
                "GraphQlGateway",
                "InvalidArgument",
                "studentCode, courseCode, and semester are required.");
        }

        var normalizedStudentCode = input.StudentCode.Trim().ToUpperInvariant();
        var normalizedCourseCode = input.CourseCode.Trim().ToUpperInvariant();
        var semester = input.Semester.Trim();

        // 1. Validate course in CourseService
        var courseReply = await executor.ExecuteReadAsync(
            "CourseService",
            nameof(CourseGrpc.CourseGrpcClient.GetCourseByCodeAsync),
            opts => courseClient.GetCourseByCodeAsync(
                new GetCourseByCodeRequest { CourseCode = normalizedCourseCode },
                opts).ResponseAsync,
            cancellationToken);
        var course = courseReply.Course.ToCourse();

        if (!course.IsActive)
        {
            throw new GatewayException(
                "BUSINESS_RULE_VIOLATION",
                "CourseService",
                "FailedPrecondition",
                $"Course '{course.CourseCode}' is currently inactive and cannot accept enrollments.");
        }

        // 2. Validate student exists in StudentService & check remaining capacity
        var studentTask = executor.ExecuteReadAsync(
            "StudentService",
            nameof(StudentGrpc.StudentGrpcClient.GetStudentByCodeAsync),
            opts => studentClient.GetStudentByCodeAsync(
                new GetStudentByCodeRequest { StudentCode = normalizedStudentCode },
                opts).ResponseAsync,
            cancellationToken);

        var enrollmentsTask = executor.ExecuteReadAsync(
            "StudentService",
            nameof(StudentGrpc.StudentGrpcClient.GetEnrollmentsByCourseIdsAsync),
            opts => studentClient.GetEnrollmentsByCourseIdsAsync(
                new GetEnrollmentsByCourseIdsRequest
                {
                    CourseIds = { course.Id },
                    Semester = semester
                },
                opts).ResponseAsync,
            cancellationToken);

        await Task.WhenAll(studentTask, enrollmentsTask);
        var student = studentTask.Result.Student.ToStudent();

        var occupiedCount = enrollmentsTask.Result.Enrollments.Count(e =>
            !string.Equals(e.Status, "Dropped", StringComparison.OrdinalIgnoreCase));

        if (occupiedCount >= course.MaxCapacity)
        {
            throw new GatewayException(
                "BUSINESS_RULE_VIOLATION",
                "GraphQlGateway",
                "FailedPrecondition",
                $"Course '{course.CourseCode}' in semester '{semester}' has reached max capacity ({course.MaxCapacity}).");
        }

        // 3. Persist enrollment in StudentService
        var createdReply = await executor.ExecuteWriteAsync(
            "StudentService",
            nameof(StudentGrpc.StudentGrpcClient.CreateEnrollmentAsync),
            opts => studentClient.CreateEnrollmentAsync(
                new CreateEnrollmentRequest
                {
                    StudentCode = normalizedStudentCode,
                    CourseId = course.Id,
                    CourseCode = course.CourseCode,
                    Semester = semester
                },
                opts).ResponseAsync,
            cancellationToken);

        return new EnrollStudentPayload(
            createdReply.Enrollment.ToEnrollment(),
            student,
            course,
            $"Đã đăng ký học phần {course.CourseCode} cho sinh viên {student.StudentCode} kỳ {semester}.");
    }

    [GraphQLDescription("Cập nhật điểm giữa kỳ & cuối kỳ cho lượt đăng ký, tự động tính điểm tổng kết, GPA hệ 4 và điểm chữ.")]
    public async Task<UpdateEnrollmentPayload> UpdateEnrollmentGradeAsync(
        UpdateEnrollmentGradeInput input,
        [Service] StudentGrpc.StudentGrpcClient studentClient,
        [Service] GrpcExecutor executor,
        CancellationToken cancellationToken)
    {
        var reply = await executor.ExecuteWriteAsync(
            "StudentService",
            nameof(StudentGrpc.StudentGrpcClient.UpdateEnrollmentGradeAsync),
            opts => studentClient.UpdateEnrollmentGradeAsync(
                new UpdateEnrollmentGradeRequest
                {
                    EnrollmentId = input.EnrollmentId,
                    MidtermScore = input.MidtermScore,
                    FinalScore = input.FinalScore
                },
                opts).ResponseAsync,
            cancellationToken);

        var enrollment = reply.Enrollment.ToEnrollment();
        return new UpdateEnrollmentPayload(
            enrollment,
            $"Đã cập nhật điểm cho mã đăng ký #{enrollment.Id}: Tổng kết {enrollment.TotalScore} ({enrollment.LetterGrade}).");
    }

    [GraphQLDescription("Cập nhật trạng thái đăng ký học phần (Enrolled, Completed, Dropped, Failed).")]
    public async Task<UpdateEnrollmentPayload> UpdateEnrollmentStatusAsync(
        UpdateEnrollmentStatusInput input,
        [Service] StudentGrpc.StudentGrpcClient studentClient,
        [Service] GrpcExecutor executor,
        CancellationToken cancellationToken)
    {
        var reply = await executor.ExecuteWriteAsync(
            "StudentService",
            nameof(StudentGrpc.StudentGrpcClient.UpdateEnrollmentStatusAsync),
            opts => studentClient.UpdateEnrollmentStatusAsync(
                new UpdateEnrollmentStatusRequest
                {
                    EnrollmentId = input.EnrollmentId,
                    Status = input.Status.ToString()
                },
                opts).ResponseAsync,
            cancellationToken);

        var enrollment = reply.Enrollment.ToEnrollment();
        return new UpdateEnrollmentPayload(
            enrollment,
            $"Đã cập nhật trạng thái mã đăng ký #{enrollment.Id} thành {enrollment.Status}.");
    }

    [GraphQLDescription("Tạo mới hồ sơ sinh viên trong Student Service.")]
    public async Task<StudentPayload> CreateStudentAsync(
        CreateStudentInput input,
        [Service] StudentGrpc.StudentGrpcClient studentClient,
        [Service] GrpcExecutor executor,
        CancellationToken cancellationToken)
    {
        var reply = await executor.ExecuteWriteAsync(
            "StudentService",
            nameof(StudentGrpc.StudentGrpcClient.CreateStudentAsync),
            opts => studentClient.CreateStudentAsync(
                new CreateStudentRequest
                {
                    StudentCode = input.StudentCode,
                    FullName = input.FullName,
                    Email = input.Email,
                    Major = input.Major,
                    CohortYear = input.CohortYear,
                    AcademicStatus = input.AcademicStatus.ToString()
                },
                opts).ResponseAsync,
            cancellationToken);

        var student = reply.Student.ToStudent();
        return new StudentPayload(student, $"Đã tạo sinh viên {student.StudentCode} - {student.FullName}.");
    }

    [GraphQLDescription("Tạo mới học phần trong Course Service.")]
    public async Task<CoursePayload> CreateCourseAsync(
        CreateCourseInput input,
        [Service] CourseGrpc.CourseGrpcClient courseClient,
        [Service] GrpcExecutor executor,
        CancellationToken cancellationToken)
    {
        var reply = await executor.ExecuteWriteAsync(
            "CourseService",
            nameof(CourseGrpc.CourseGrpcClient.CreateCourseAsync),
            opts => courseClient.CreateCourseAsync(
                new CreateCourseRequest
                {
                    CourseCode = input.CourseCode,
                    Title = input.Title,
                    Credits = input.Credits,
                    Department = input.Department,
                    Instructor = input.Instructor,
                    SemesterOffered = input.SemesterOffered,
                    MaxCapacity = input.MaxCapacity,
                    Description = input.Description,
                    IsActive = input.IsActive
                },
                opts).ResponseAsync,
            cancellationToken);

        var course = reply.Course.ToCourse();
        return new CoursePayload(course, $"Đã tạo học phần {course.CourseCode} - {course.Title}.");
    }

    [GraphQLDescription("Cập nhật sĩ số tối đa của học phần trong Course Service.")]
    public async Task<CoursePayload> UpdateCourseCapacityAsync(
        UpdateCourseCapacityInput input,
        [Service] CourseGrpc.CourseGrpcClient courseClient,
        [Service] GrpcExecutor executor,
        CancellationToken cancellationToken)
    {
        var reply = await executor.ExecuteWriteAsync(
            "CourseService",
            nameof(CourseGrpc.CourseGrpcClient.UpdateCourseCapacityAsync),
            opts => courseClient.UpdateCourseCapacityAsync(
                new UpdateCourseCapacityRequest
                {
                    CourseCode = input.CourseCode,
                    MaxCapacity = input.MaxCapacity
                },
                opts).ResponseAsync,
            cancellationToken);

        var course = reply.Course.ToCourse();
        return new CoursePayload(course, $"Đã cập nhật sĩ số tối đa học phần {course.CourseCode} thành {course.MaxCapacity}.");
    }
}
