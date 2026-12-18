using GraphQlGateway.GraphQL.Errors;
using GraphQlGateway.GraphQL.Types;
using GraphQlGateway.Services;
using HotChocolate;
using HotChocolate.Resolvers;
using StudyPortal.Grpc.Course;
using StudyPortal.Grpc.Student;

namespace GraphQlGateway.GraphQL.Queries;

[GraphQLDescription("GraphQL Query Gateway tổng hợp dữ liệu học tập từ Student Service và Course Service qua gRPC")]
public sealed class StudyQuery
{
    [GraphQLDescription("Tra cứu danh sách sinh viên (từ Student Service), hỗ trợ lọc theo ngành, trạng thái học vụ hoặc từ khóa.")]
    public async Task<IReadOnlyList<Student>> GetStudentsAsync(
        string? major,
        StudentAcademicStatus? academicStatus,
        string? keyword,
        IResolverContext resolverContext,
        [Service] StudentGrpc.StudentGrpcClient studentClient,
        [Service] GrpcExecutor executor,
        CancellationToken cancellationToken)
    {
        var selectedFields = FieldSelectionHelper.ExtractSelectedScalarFields(
            resolverContext,
            "id",
            "studentCode");

        var request = new GetStudentsRequest
        {
            Major = major?.Trim() ?? string.Empty,
            AcademicStatus = academicStatus?.ToString() ?? string.Empty,
            Keyword = keyword?.Trim() ?? string.Empty
        };
        request.Fields.AddRange(selectedFields);

        var reply = await executor.ExecuteReadAsync(
            "StudentService",
            nameof(StudentGrpc.StudentGrpcClient.GetStudentsAsync),
            opts => studentClient.GetStudentsAsync(request, opts).ResponseAsync,
            cancellationToken);

        return reply.Students.Select(s => s.ToStudent()).ToList();
    }

    [GraphQLDescription("Tra cứu một sinh viên theo mã sinh viên (studentCode) hoặc id.")]
    public async Task<Student> GetStudentAsync(
        string? studentCode,
        int? id,
        [Service] StudentGrpc.StudentGrpcClient studentClient,
        [Service] GrpcExecutor executor,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(studentCode))
        {
            var reply = await executor.ExecuteReadAsync(
                "StudentService",
                nameof(StudentGrpc.StudentGrpcClient.GetStudentByCodeAsync),
                opts => studentClient.GetStudentByCodeAsync(
                    new GetStudentByCodeRequest { StudentCode = studentCode.Trim() },
                    opts).ResponseAsync,
                cancellationToken);
            return reply.Student.ToStudent();
        }

        if (id.HasValue && id.Value > 0)
        {
            var reply = await executor.ExecuteReadAsync(
                "StudentService",
                nameof(StudentGrpc.StudentGrpcClient.GetStudentByIdAsync),
                opts => studentClient.GetStudentByIdAsync(
                    new GetStudentByIdRequest { Id = id.Value },
                    opts).ResponseAsync,
                cancellationToken);
            return reply.Student.ToStudent();
        }

        throw new GatewayException(
            "VALIDATION_ERROR",
            "GraphQlGateway",
            "InvalidArgument",
            "Provide either studentCode or a positive id.");
    }

    [GraphQLDescription("Tra cứu danh sách học phần (từ Course Service), hỗ trợ lọc theo học kỳ, khoa/bộ môn, từ khóa hoặc trạng thái mở lớp.")]
    public async Task<IReadOnlyList<Course>> GetCoursesAsync(
        string? semester,
        string? department,
        string? keyword,
        bool? isActive,
        IResolverContext resolverContext,
        [Service] CourseGrpc.CourseGrpcClient courseClient,
        [Service] GrpcExecutor executor,
        CancellationToken cancellationToken)
    {
        var selectedFields = FieldSelectionHelper.ExtractSelectedScalarFields(
            resolverContext,
            "id",
            "courseCode");

        var request = new GetCoursesRequest
        {
            Semester = semester?.Trim() ?? string.Empty,
            Department = department?.Trim() ?? string.Empty,
            Keyword = keyword?.Trim() ?? string.Empty
        };
        if (isActive.HasValue)
        {
            request.IsActive = isActive.Value;
        }
        request.Fields.AddRange(selectedFields);

        var reply = await executor.ExecuteReadAsync(
            "CourseService",
            nameof(CourseGrpc.CourseGrpcClient.GetCoursesAsync),
            opts => courseClient.GetCoursesAsync(request, opts).ResponseAsync,
            cancellationToken);

        return reply.Courses.Select(c => c.ToCourse()).ToList();
    }

    [GraphQLDescription("Tra cứu thông tin một học phần theo mã học phần (courseCode) hoặc id.")]
    public async Task<Course> GetCourseAsync(
        string? courseCode,
        int? id,
        [Service] CourseGrpc.CourseGrpcClient courseClient,
        [Service] GrpcExecutor executor,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(courseCode))
        {
            var reply = await executor.ExecuteReadAsync(
                "CourseService",
                nameof(CourseGrpc.CourseGrpcClient.GetCourseByCodeAsync),
                opts => courseClient.GetCourseByCodeAsync(
                    new GetCourseByCodeRequest { CourseCode = courseCode.Trim() },
                    opts).ResponseAsync,
                cancellationToken);
            return reply.Course.ToCourse();
        }

        if (id.HasValue && id.Value > 0)
        {
            var reply = await executor.ExecuteReadAsync(
                "CourseService",
                nameof(CourseGrpc.CourseGrpcClient.GetCourseByIdAsync),
                opts => courseClient.GetCourseByIdAsync(
                    new GetCourseByIdRequest { Id = id.Value },
                    opts).ResponseAsync,
                cancellationToken);
            return reply.Course.ToCourse();
        }

        throw new GatewayException(
            "VALIDATION_ERROR",
            "GraphQlGateway",
            "InvalidArgument",
            "Provide either courseCode or a positive id.");
    }

    [GraphQLDescription("Tra cứu danh sách đăng ký học phần, lọc theo mã sinh viên, mã học phần, học kỳ hoặc trạng thái.")]
    public async Task<IReadOnlyList<Enrollment>> GetEnrollmentsAsync(
        string? studentCode,
        string? courseCode,
        string? semester,
        EnrollmentStatus? status,
        [Service] StudentGrpc.StudentGrpcClient studentClient,
        [Service] GrpcExecutor executor,
        CancellationToken cancellationToken)
    {
        var request = new GetEnrollmentsRequest
        {
            StudentCode = studentCode?.Trim() ?? string.Empty,
            CourseCode = courseCode?.Trim() ?? string.Empty,
            Semester = semester?.Trim() ?? string.Empty,
            Status = status?.ToString() ?? string.Empty
        };

        var reply = await executor.ExecuteReadAsync(
            "StudentService",
            nameof(StudentGrpc.StudentGrpcClient.GetEnrollmentsAsync),
            opts => studentClient.GetEnrollmentsAsync(request, opts).ResponseAsync,
            cancellationToken);

        return reply.Enrollments.Select(e => e.ToEnrollment()).ToList();
    }

    [GraphQLDescription("Truy vấn tổng hợp liên service: kết hợp thông tin sinh viên + kết quả đăng ký (Student Service) và số tín chỉ học phần (Course Service) để tính GPA và bảng điểm.")]
    public Task<StudentAcademicSummary> GetStudentAcademicSummaryAsync(
        string studentCode,
        string? semester,
        [Service] AcademicAggregatorService aggregator,
        CancellationToken cancellationToken) =>
        aggregator.GetStudentAcademicSummaryAsync(studentCode, semester, cancellationToken);

    [GraphQLDescription("Truy vấn tổng hợp toàn học kỳ: kết hợp thống kê lượt đăng ký từ Student Service với danh mục học phần từ Course Service.")]
    public Task<SemesterOverview> GetSemesterOverviewAsync(
        string semester,
        [Service] AcademicAggregatorService aggregator,
        CancellationToken cancellationToken) =>
        aggregator.GetSemesterOverviewAsync(semester, cancellationToken);
}
