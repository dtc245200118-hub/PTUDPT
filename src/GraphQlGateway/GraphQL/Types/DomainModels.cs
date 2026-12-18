using GraphQlGateway.GraphQL.DataLoaders;
using GraphQlGateway.GraphQL.Types;
using GraphQlGateway.Services;
using HotChocolate;
using StudyPortal.Grpc.Course;
using StudyPortal.Grpc.Student;

namespace GraphQlGateway.GraphQL.Types;

public enum StudentAcademicStatus
{
    Active,
    OnLeave,
    Graduated
}

public enum EnrollmentStatus
{
    Enrolled,
    Completed,
    Dropped,
    Failed
}

[GraphQLDescription("Thông tin sinh viên từ Student Service")]
public sealed class Student
{
    public int Id { get; init; }
    public string StudentCode { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string Major { get; init; } = string.Empty;
    public int CohortYear { get; init; }
    public StudentAcademicStatus AcademicStatus { get; init; }

    [GraphQLDescription("Danh sách đăng ký học phần của sinh viên, hỗ trợ lọc theo học kỳ, mã học phần và trạng thái.")]
    public async Task<IReadOnlyList<Enrollment>?> GetEnrollmentsAsync(
        string? semester,
        string? courseCode,
        EnrollmentStatus? status,
        EnrollmentsByStudentIdDataLoader loader,
        CancellationToken cancellationToken)
    {
        var key = new StudentEnrollmentFilterKey(
            Id,
            NormalizeFilter(semester),
            NormalizeFilter(courseCode)?.ToUpperInvariant(),
            status?.ToString());

        var items = await loader.LoadAsync(key, cancellationToken);
        return items?.ToList() ?? [];
    }

    [GraphQLDescription("Tổng hợp kết quả học tập (tín chỉ, GPA hệ 4 & hệ 10, xếp loại) kết hợp từ Student Service và Course Service.")]
    public Task<StudentAcademicSummary?> GetAcademicSummaryAsync(
        string? semester,
        [Service] AcademicAggregatorService aggregator,
        CancellationToken cancellationToken) =>
        aggregator.GetStudentAcademicSummaryOptionalAsync(StudentCode, semester, cancellationToken);

    private static string? NormalizeFilter(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

[GraphQLDescription("Thông tin học phần từ Course Service")]
public sealed class Course
{
    public int Id { get; init; }
    public string CourseCode { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public int Credits { get; init; }
    public string Department { get; init; } = string.Empty;
    public string Instructor { get; init; } = string.Empty;
    public string SemesterOffered { get; init; } = string.Empty;
    public int MaxCapacity { get; init; }
    public string Description { get; init; } = string.Empty;
    public bool IsActive { get; init; }

    [GraphQLDescription("Danh sách lượt đăng ký học phần này từ Student Service, hỗ trợ lọc theo học kỳ và trạng thái.")]
    public async Task<IReadOnlyList<Enrollment>?> GetEnrollmentsAsync(
        string? semester,
        EnrollmentStatus? status,
        EnrollmentsByCourseIdDataLoader loader,
        CancellationToken cancellationToken)
    {
        var key = new CourseEnrollmentFilterKey(
            Id,
            string.IsNullOrWhiteSpace(semester) ? null : semester.Trim(),
            status?.ToString());

        var items = await loader.LoadAsync(key, cancellationToken);
        return items?.ToList() ?? [];
    }

    [GraphQLDescription("Thống kê sĩ số, điểm trung bình và tỷ lệ đạt của học phần (tổng hợp hai service).")]
    public Task<CourseEnrollmentStats?> GetEnrollmentStatsAsync(
        string? semester,
        [Service] AcademicAggregatorService aggregator,
        CancellationToken cancellationToken) =>
        aggregator.GetCourseEnrollmentStatsOptionalAsync(CourseCode, semester, cancellationToken);
}

[GraphQLDescription("Bản ghi đăng ký học phần và kết quả học tập của sinh viên")]
public sealed class Enrollment
{
    public int Id { get; init; }
    public int StudentId { get; init; }
    public int CourseId { get; init; }
    public string CourseCode { get; init; } = string.Empty;
    public string Semester { get; init; } = string.Empty;
    public EnrollmentStatus Status { get; init; }
    public double? MidtermScore { get; init; }
    public double? FinalScore { get; init; }
    public double? TotalScore { get; init; }
    public double? GradePoint { get; init; }
    public string? LetterGrade { get; init; }
    public DateTimeOffset EnrolledAt { get; init; }

    [GraphQLDescription("Thông tin sinh viên tương ứng từ Student Service.")]
    public Task<Student?> GetStudentAsync(
        StudentByIdDataLoader loader,
        CancellationToken cancellationToken) =>
        loader.LoadAsync(StudentId, cancellationToken)!;

    [GraphQLDescription("Thông tin học phần tương ứng từ Course Service.")]
    public Task<Course?> GetCourseAsync(
        CourseByIdDataLoader loader,
        CancellationToken cancellationToken) =>
        loader.LoadAsync(CourseId, cancellationToken)!;
}

public static class ProtoMappers
{
    public static Student ToStudent(this StudentMessage msg) => new()
    {
        Id = msg.Id,
        StudentCode = msg.StudentCode,
        FullName = msg.FullName,
        Email = msg.Email,
        Major = msg.Major,
        CohortYear = msg.CohortYear,
        AcademicStatus = Enum.TryParse<StudentAcademicStatus>(msg.AcademicStatus, true, out var parsed)
            ? parsed
            : StudentAcademicStatus.Active
    };

    public static Course ToCourse(this CourseMessage msg) => new()
    {
        Id = msg.Id,
        CourseCode = msg.CourseCode,
        Title = msg.Title,
        Credits = msg.Credits,
        Department = msg.Department,
        Instructor = msg.Instructor,
        SemesterOffered = msg.SemesterOffered,
        MaxCapacity = msg.MaxCapacity,
        Description = msg.Description,
        IsActive = msg.IsActive
    };

    public static Enrollment ToEnrollment(this EnrollmentMessage msg) => new()
    {
        Id = msg.Id,
        StudentId = msg.StudentId,
        CourseId = msg.CourseId,
        CourseCode = msg.CourseCode,
        Semester = msg.Semester,
        Status = Enum.TryParse<EnrollmentStatus>(msg.Status, true, out var parsed)
            ? parsed
            : EnrollmentStatus.Enrolled,
        MidtermScore = msg.HasMidtermScore ? msg.MidtermScore : null,
        FinalScore = msg.HasFinalScore ? msg.FinalScore : null,
        TotalScore = msg.HasTotalScore ? msg.TotalScore : null,
        GradePoint = msg.HasGradePoint ? msg.GradePoint : null,
        LetterGrade = string.IsNullOrWhiteSpace(msg.LetterGrade) ? null : msg.LetterGrade,
        EnrolledAt = DateTimeOffset.TryParse(msg.EnrolledAt, out var dt) ? dt : DateTimeOffset.MinValue
    };
}
